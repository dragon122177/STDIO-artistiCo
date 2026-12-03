"""Optional local model adapters; no model download, no game or source writes."""
from pathlib import Path

SAM_CONFIGS={"tiny":"configs/sam2.1/sam2.1_hiera_t.yaml",
             "small":"configs/sam2.1/sam2.1_hiera_s.yaml",
             "base_plus":"configs/sam2.1/sam2.1_hiera_b+.yaml",
             "large":"configs/sam2.1/sam2.1_hiera_l.yaml"}

def model_file(path,suffix,limit):
    path=Path(path)
    if not path.is_file() or path.suffix.lower()!=suffix or not 1<=path.stat().st_size<=limit:
        raise ValueError("Select a compatible trusted local model.")
    return path

def segment_point(image,point,checkpoint,variant="tiny",predictor_factory=None):
    import numpy as np
    from PIL import Image
    if variant not in SAM_CONFIGS:raise ValueError("Unsupported SAM 2.1 variant.")
    x,y=point
    if not 0<=x<image.width or not 0<=y<image.height:raise ValueError("Point outside source.")
    if image.width*image.height>16_777_216:raise ValueError("Source too large.")
    path=model_file(checkpoint,".pt",2*1024**3)
    if predictor_factory is None:
        import torch
        from sam2.build_sam import build_sam2
        from sam2.sam2_image_predictor import SAM2ImagePredictor
        device="cuda" if torch.cuda.is_available() else "cpu"
        predictor=SAM2ImagePredictor(build_sam2(SAM_CONFIGS[variant],str(path),device=device))
        with torch.inference_mode():
            predictor.set_image(np.asarray(image.convert("RGB")))
            masks,scores,_=predictor.predict(point_coords=np.array([[x,y]],dtype=np.float32),point_labels=np.array([1],dtype=np.int32),multimask_output=True)
    else:
        predictor=predictor_factory(path,variant)
        predictor.set_image(np.asarray(image.convert("RGB")))
        masks,scores,_=predictor.predict(point_coords=np.array([[x,y]],dtype=np.float32),point_labels=np.array([1],dtype=np.int32),multimask_output=True)
    masks=np.asarray(masks);scores=np.asarray(scores)
    if masks.ndim!=3 or masks.shape[1:]!=(image.height,image.width) or scores.shape!=(len(masks),) or not len(masks) or not np.isfinite(scores).all() or not np.isfinite(masks).all():
        raise ValueError("Unexpected SAM mask output.")
    # Accept only a nonempty candidate containing the indicated point.
    valid=[j for j,m in enumerate(masks) if m[int(y),int(x)]>0 and np.any(m>0)]
    if not valid:raise ValueError("No mask contains the selected point.")
    best=max(valid,key=lambda j:float(scores[j]))
    return Image.fromarray((masks[best]>0).astype("uint8")*255)

def merge_mask(current,prediction,mode):
    from PIL import ImageChops
    if current.size!=prediction.size:raise ValueError("Mask size mismatch.")
    current=current.convert("L");prediction=prediction.convert("L")
    if mode=="replace":return prediction.copy()
    if mode=="add":return ImageChops.lighter(current,prediction)
    if mode=="subtract":return ImageChops.multiply(current,ImageChops.invert(prediction))
    raise ValueError("Unknown mask operation.")

def near_512(image):
    return 480<=image.width<=544 and 480<=image.height<=544

def upscale(image,model,scale,session_factory=None,progress=None,cancel=None,tile=96,pad=16):
    """Dynamic float32 RGB NCHW Real-ESRGAN-compatible ONNX; tiled with overlap."""
    import numpy as np
    from PIL import Image
    if scale not in (2,4) or not 32<=tile<=256 or not 0<=pad<=32:raise ValueError("Invalid upscale parameters.")
    w,h=image.size
    if max(w,h)*scale>4096 or w*h*scale*scale>16_777_216:raise ValueError("Upscaled image exceeds 4096px limit.")
    path=model_file(model,".onnx",512*1024**2)
    if session_factory is None:
        import onnxruntime as ort
        options=ort.SessionOptions();options.intra_op_num_threads=4
        session_factory=lambda p:ort.InferenceSession(str(p),sess_options=options,providers=["CPUExecutionProvider"])
    if cancel and cancel():raise RuntimeError("Upscale cancelled.")
    session=session_factory(path);inputs=session.get_inputs()
    if len(inputs)!=1 or inputs[0].type!="tensor(float)" or len(inputs[0].shape)!=4:
        raise ValueError("Expected a float32 NCHW RGB ONNX model.")
    shape=inputs[0].shape
    if any(isinstance(a,int) and a!=b for a,b in zip(shape[:2],(1,3))) or any(isinstance(a,int) for a in shape[2:]):
        raise ValueError("Model must support dynamic image height and width.")
    rgba=image.convert("RGBA");rgb=np.asarray(rgba.convert("RGB"))
    out=Image.new("RGB",(w*scale,h*scale))
    total=((w+tile-1)//tile)*((h+tile-1)//tile);done=0
    for y in range(0,h,tile):
        for x in range(0,w,tile):
            if cancel and cancel():raise RuntimeError("Upscale cancelled.")
            right=min(w,x+tile);bottom=min(h,y+tile)
            l=max(0,x-pad);t=max(0,y-pad);r=min(w,right+pad);b=min(h,bottom+pad)
            patch=rgb[t:b,l:r]
            # Multiples of four accommodate common pixel-unshuffle model variants.
            ph=(-patch.shape[0])%4;pw=(-patch.shape[1])%4
            patch=np.pad(patch,((0,ph),(0,pw),(0,0)),mode="edge")
            tensor=np.ascontiguousarray(patch.transpose(2,0,1)[None],dtype=np.float32)/255
            result=session.run(None,{inputs[0].name:tensor})
            if cancel and cancel():raise RuntimeError("Upscale cancelled.")
            if len(result)!=1:raise ValueError("Expected one image output.")
            values=np.asarray(result[0])
            expected=(1,3,patch.shape[0]*scale,patch.shape[1]*scale)
            if values.shape!=expected or not np.isfinite(values).all():raise ValueError("Model output does not match selected scale.")
            pixels=np.rint(np.clip(values[0].transpose(1,2,0),0,1)*255).astype("uint8")
            piece=Image.fromarray(pixels).crop(((x-l)*scale,(y-t)*scale,(right-l)*scale,(bottom-t)*scale))
            out.paste(piece,(x*scale,y*scale))
            done+=1
            if progress:progress(done,total)
    if cancel and cancel():raise RuntimeError("Upscale cancelled.")
    result=out.convert("RGBA")
    result.putalpha(rgba.getchannel("A").resize(result.size,Image.Resampling.LANCZOS))
    return result
