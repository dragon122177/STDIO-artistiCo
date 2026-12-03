"""Opt-in local model checks. Never touches the game, catalog or image files."""
import argparse,json,time
from pathlib import Path
from core.imaging.compositor import load_image
from core.imaging.local_ai import upscale,segment_point
from core.imaging.text_cutout import text_cutout

def probe(mode,image,model,scale=2,variant="tiny",point=None,concepts="character",accessories=""):
    start=time.perf_counter()
    original=image.tobytes()
    if mode=="upscale":
        result=upscale(image,model,scale)
        expected=(image.width*scale,image.height*scale)
        if result.size!=expected or result.mode!="RGBA":raise ValueError("Unexpected upscale result.")
        from PIL import Image
        expected_alpha=image.convert("RGBA").getchannel("A").resize(expected,Image.Resampling.LANCZOS)
        if result.getchannel("A").tobytes()!=expected_alpha.tobytes():raise ValueError("Unexpected alpha output.")
        extra={"output_size":list(result.size),"alpha_preserved":True}
    elif mode in ("sam2","sam3"):
        if mode=="sam3":result=text_cutout(image,model,concepts,accessories)
        else:
            if point is None:point=(image.width//2,image.height//2)
            result=segment_point(image,point,model,variant)
        if result.size!=image.size or result.mode!="L" or not result.getbbox():raise ValueError("Invalid segmentation.")
        hist=result.histogram()
        extra={"output_size":list(result.size),"foreground_fraction":round(sum(hist[1:])/(image.width*image.height),6)}
    else:raise ValueError("Unknown mode.")
    if image.tobytes()!=original:raise ValueError("Input image changed.")
    return {"schema":1,"mode":mode,"status":"pass","input_size":list(image.size),
            "duration_seconds":round(time.perf_counter()-start,3),"source_unchanged":True,
            "quality_certified":False,"game_validated":False,**extra}

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mode",choices=("upscale","sam2","sam3"))
    parser.add_argument("--image",required=True,type=Path)
    parser.add_argument("--model",required=True,type=Path,help="Trusted local model/checkpoint")
    parser.add_argument("--scale",type=int,choices=(2,4),default=2)
    parser.add_argument("--variant",choices=("tiny","small","base_plus","large"),default="tiny")
    parser.add_argument("--point",type=int,nargs=2,metavar=("X","Y"))
    parser.add_argument("--concepts",default="character")
    parser.add_argument("--accessories",default="")
    parser.add_argument("--trust-local-model",action="store_true",required=True)
    args=parser.parse_args()
    try:
        report=probe(args.mode,load_image(args.image),args.model,args.scale,args.variant,args.point,args.concepts,args.accessories)
    except Exception as exc:
        # Keep paths, checkpoint names and tracebacks out of shareable reports.
        print(json.dumps({"schema":1,"mode":args.mode,"status":"fail","error_type":type(exc).__name__,"quality_certified":False,"game_validated":False},indent=2))
        return 1
    print(json.dumps(report,indent=2))
    return 0

if __name__=="__main__":raise SystemExit(main())
