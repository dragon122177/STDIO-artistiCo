"""Independent, nondestructive subject masking utilities."""
from pathlib import Path

def masked(subject,mask):
    from PIL import ImageChops
    if subject is None:
        if mask is not None:raise ValueError("Mask without a subject.")
        return None
    if mask is None:return subject
    if mask.size!=subject.size:raise ValueError("Mask dimensions must match the subject.")
    image=subject.convert("RGBA")
    image.putalpha(ImageChops.multiply(image.getchannel("A"),mask.convert("L")))
    return image

def load_mask(path,size):
    from PIL import Image
    path=Path(path)
    if path.stat().st_size>80*1024**2:raise ValueError("Mask exceeds 80 MiB.")
    with Image.open(path) as im:
        if im.format!="PNG" or im.size!=size:raise ValueError("Use a PNG matching the subject dimensions.")
        return im.convert("L")

def color_mask(subject,color,tolerance=30,softness=12):
    from PIL import Image,ImageChops
    if len(color)!=3 or any(not 0<=v<=255 for v in color) or not 0<=tolerance<=255 or not 0<=softness<=255:
        raise ValueError("Invalid chroma settings.")
    # Maximum channel distance from key color. No RGB changes.
    channels=subject.convert("RGB").split()
    distance=Image.new("L",subject.size)
    for channel,key in zip(channels,color):
        delta=channel.point([abs(i-key) for i in range(256)])
        distance=ImageChops.lighter(distance,delta)
    return distance.point([0 if i<=tolerance else 255 if softness==0 else min(255,round((i-tolerance)*255/softness)) for i in range(256)])

def refine(mask,mode,amount):
    from PIL import ImageFilter,ImageOps
    if mode=="invert":return ImageOps.invert(mask)
    if type(amount) is not int or not 0<=amount<=24:raise ValueError("Invalid refinement radius.")
    if amount==0:return mask.copy()
    if mode=="feather":return mask.filter(ImageFilter.GaussianBlur(amount))
    if mode=="shrink":return mask.filter(ImageFilter.MinFilter(2*amount+1))
    if mode=="grow":return mask.filter(ImageFilter.MaxFilter(2*amount+1))
    raise ValueError("Unknown refinement.")

def stroke(mask,previous,current,radius,keep):
    from PIL import ImageDraw
    if not 1<=radius<=512:raise ValueError("Invalid brush radius.")
    ink=255 if keep else 0
    draw=ImageDraw.Draw(mask)
    draw.line([previous,current],fill=ink,width=2*radius)
    for x,y in (previous,current):draw.ellipse((x-radius,y-radius,x+radius,y+radius),fill=ink)

def predict_u2net(subject,model,session_factory=None):
    """Run a user-provided trusted U2-Net 320x320 ONNX model on CPU; no downloads."""
    import numpy as np
    from PIL import Image
    path=Path(model)
    if not path.is_file() or path.suffix.lower()!=".onnx" or not 1<=path.stat().st_size<=512*1024**2:
        raise ValueError("Select a compatible local U2-Net ONNX model.")
    if session_factory is None:
        import onnxruntime as ort
        options=ort.SessionOptions()
        options.intra_op_num_threads=4
        session_factory=lambda p:ort.InferenceSession(str(p),sess_options=options,providers=["CPUExecutionProvider"])
    session=session_factory(path)
    inputs=session.get_inputs()
    if len(inputs)!=1 or inputs[0].type!="tensor(float)" or len(inputs[0].shape)!=4:
        raise ValueError("Unsupported U2-Net input.")
    for actual,expected in zip(inputs[0].shape,(1,3,320,320)):
        if isinstance(actual,int) and actual!=expected:raise ValueError("Expected NCHW 320x320 model.")
    values=np.asarray(subject.convert("RGB").resize((320,320),Image.Resampling.LANCZOS),dtype=np.float32)/255
    values/=max(float(values.max()),1e-8)
    values=(values-np.asarray([.485,.456,.406],dtype=np.float32))/np.asarray([.229,.224,.225],dtype=np.float32)
    batch=np.ascontiguousarray(values.transpose(2,0,1)[None])
    outputs=session.run(None,{inputs[0].name:batch})
    if not outputs:raise ValueError("Model returned no masks.")
    mask=np.asarray(outputs[0]).squeeze()
    if mask.shape!=(320,320) or not np.isfinite(mask).all():raise ValueError("Unsupported mask output.")
    lo,hi=float(mask.min()),float(mask.max())
    if hi-lo<1e-6:raise ValueError("Model produced a constant mask; no changes applied.")
    result=Image.fromarray(np.rint((mask-lo)*255/(hi-lo)).astype("uint8"))
    return result.resize(subject.size,Image.Resampling.LANCZOS)
