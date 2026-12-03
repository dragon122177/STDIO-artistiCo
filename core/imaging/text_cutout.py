"""Local text segmentation and boundary matting, using public model APIs."""
from pathlib import Path
from PIL import Image,ImageChops,ImageFilter

def prompts(text):
    parts=list(dict.fromkeys(p.strip() for p in text.split(",") if p.strip()))
    if not 1<=len(parts)<=8 or any(len(p)>80 for p in parts):
        raise ValueError("Enter one to eight short comma-separated concepts.")
    return parts

def trusted_folder(folder):
    p=Path(folder).resolve(strict=True)
    if not p.is_dir() or not (p/"config.json").is_file():
        raise ValueError("Select a local model directory containing config.json.")
    return p

def union_masks(masks,size):
    import numpy as np
    merged=np.zeros((size[1],size[0]),dtype=bool)
    for mask in masks:
        array=np.asarray(mask)
        if array.shape!=merged.shape or not np.isfinite(array).all():
            raise ValueError("Unexpected segmentation mask.")
        merged|=array>0.5
    return Image.fromarray(merged.astype("uint8")*255)

def add_connected(subject,item,radius=5):
    if subject.size!=item.size or not 1<=radius<=20:raise ValueError("Invalid accessory mask.")
    nearby=subject.filter(ImageFilter.MaxFilter(radius*2+1))
    overlap=ImageChops.multiply(nearby,item)
    area=sum(item.histogram()[1:]);touch=sum(overlap.histogram()[1:])
    if area and touch>=max(1,round(area*.03)):
        return ImageChops.lighter(subject,item)
    return subject.copy()

def text_cutout(image,folder,concepts,accessories="",predictor_factory=None):
    path=trusted_folder(folder)
    subjects=prompts(concepts);items=prompts(accessories) if accessories.strip() else []
    if max(image.size)>4096 or image.width*image.height>8_388_608:raise ValueError("Source too large.")
    if predictor_factory is None:
        import torch
        from transformers import Sam3Model,Sam3Processor
        device="cuda" if torch.cuda.is_available() else "cpu"
        processor=Sam3Processor.from_pretrained(str(path),local_files_only=True)
        model=Sam3Model.from_pretrained(str(path),local_files_only=True,use_safetensors=True).to(device).eval()
        rgb=image.convert("RGB")
        def predict(word):
            data=processor(images=rgb,text=word,return_tensors="pt").to(device)
            with torch.inference_mode():out=model(**data)
            result=processor.post_process_instance_segmentation(out,threshold=.5,mask_threshold=.5,target_sizes=[(rgb.height,rgb.width)])[0]
            return result["masks"].detach().cpu().numpy()
    else:
        predict=predictor_factory(path,image)
    result=Image.new("L",image.size)
    for word in subjects:
        result=ImageChops.lighter(result,union_masks(predict(word),image.size))
    if not result.getbbox():raise ValueError("No subject detected; existing mask retained.")
    # Judge all accessories against the original subject, not an expanding chain.
    initial=result.copy()
    for word in items:
        for candidate in predict(word):
            item=union_masks([candidate],image.size)
            allowed=add_connected(initial,item)
            result=ImageChops.lighter(result,allowed)
    return result

def trimap(mask,band=8):
    if not 1<=band<=24:raise ValueError("Boundary width must be 1–24 pixels.")
    hard=mask.convert("L").point([0]*128+[255]*128)
    if not hard.getbbox() or hard.getextrema()==(255,255):
        raise ValueError("Create a foreground/background mask first.")
    inner=hard.filter(ImageFilter.MinFilter(2*band+1))
    outer=hard.filter(ImageFilter.MaxFilter(2*band+1))
    result=outer.point([0]*128+[128]*128)
    result.paste(255,mask=inner)
    return result

def apply_boundary(original,guide,alpha):
    if original.size!=guide.size or alpha.size!=guide.size:raise ValueError("Mask dimensions differ.")
    # Preserve the existing mask exactly outside the uncertain boundary.
    unknown=guide.point([255 if v==128 else 0 for v in range(256)])
    return Image.composite(alpha.convert("L"),original.convert("L"),unknown)

def refine_boundary(image,mask,folder,band=8,predictor_factory=None):
    import numpy as np
    path=trusted_folder(folder)
    if image.size!=mask.size:raise ValueError("Mask dimensions differ.")
    if max(image.size)>1536:raise ValueError("Matting supports source sides up to 1536 pixels.")
    guide=trimap(mask,band)
    if predictor_factory is None:
        import torch
        from transformers import VitMatteImageProcessor,VitMatteForImageMatting
        device="cuda" if torch.cuda.is_available() else "cpu"
        processor=VitMatteImageProcessor.from_pretrained(str(path),local_files_only=True)
        model=VitMatteForImageMatting.from_pretrained(str(path),local_files_only=True,use_safetensors=True).to(device).eval()
        data=processor(images=image.convert("RGB"),trimaps=guide,return_tensors="pt").to(device)
        with torch.inference_mode():out=model(**data).alphas.detach().float().cpu().numpy()
        if out.ndim!=4 or out.shape[:2]!=(1,1) or out.shape[2]<image.height or out.shape[3]<image.width:
            raise ValueError("Unexpected matte output.")
        values=out[0,0,:image.height,:image.width]
    else:values=np.asarray(predictor_factory(path,image,guide))
    if values.shape!=(image.height,image.width) or not np.isfinite(values).all():
        raise ValueError("Unexpected matte output.")
    alpha=Image.fromarray(np.rint(np.clip(values,0,1)*255).astype("uint8"))
    return apply_boundary(mask,guide,alpha)
