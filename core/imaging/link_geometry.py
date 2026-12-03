"""Template-fitted Link markers, rendered with signed distances in Python/Pillow."""
from functools import lru_cache
from itertools import combinations
from math import hypot
from pathlib import Path
from core.imaging.compositor import SIZE

CROPS=((42,142,120,125),(282,132,140,72),(537,141,125,125),
       (30,382,72,145),(598,382,74,145),
       (26,642,135,132),(282,700,140,74),(536,642,135,132))
TEMPLATE=Path(__file__).resolve().parents[2]/"frames"/"Link.png"
ART_CENTER=(352.5,455.0)
AA=.85
BLACK=2.0
RIM=8.0
HALO=13.0

def cross(a,b,c):
    return (b[0]-a[0])*(c[1]-a[1])-(b[1]-a[1])*(c[0]-a[0])

def hull(points):
    ordered=sorted(set(points))
    def half(sequence):
        out=[]
        for point in sequence:
            while len(out)>1 and cross(out[-2],out[-1],point)<=0:out.pop()
            out.append(point)
        return out
    return half(ordered)[:-1]+half(reversed(ordered))[:-1]

def largest_glyph(image):
    w,h=image.size
    pixels=image.convert("RGBA").getdata()
    remaining=bytearray(a>=20 and r+g+b<=96 for r,g,b,a in pixels)
    best=[]
    for index in range(w*h):
        if not remaining[index]:continue
        remaining[index]=0;stack=[index];component=[]
        while stack:
            k=stack.pop();x,y=k%w,k//w
            component.append((x,y))
            for j in ((k-1 if x else -1),(k+1 if x+1<w else -1),
                      (k-w if y else -1),(k+w if y+1<h else -1)):
                if j>=0 and remaining[j]:
                    remaining[j]=0;stack.append(j)
        if len(component)>len(best):best=component
    return best

def fit_glyph(image,crop):
    x,y,w,h=crop
    glyph=largest_glyph(image.crop((x,y,x+w,y+h)))
    if len(glyph)<3:raise ValueError("Link template glyph missing.")
    boundary=hull(glyph)
    if len(boundary)<3:raise ValueError("Link template glyph is degenerate.")
    tip=max(boundary,key=lambda p:(p[0]+x-ART_CENTER[0])**2+(p[1]+y-ART_CENTER[1])**2)
    area,a,b=max((abs(cross(tip,a,b)),a,b) for a,b in combinations(boundary,2))
    if area<4:raise ValueError("Link template glyph area too small.")
    center=(sum(p[0] for p in glyph)/len(glyph)+.5,sum(p[1] for p in glyph)/len(glyph)+.5)
    vertices=[]
    for px,py in (tip,a,b):
        dx,dy=px+.5-center[0],py+.5-center[1]
        distance=hypot(dx,dy)
        scale=1+1.15/distance if distance else 1
        vertices.append((center[0]+dx*scale,center[1]+dy*scale))
    return tuple(vertices),center

def edge_distance(px,py,a,b):
    dx,dy=b[0]-a[0],b[1]-a[1]
    length=dx*dx+dy*dy
    t=max(0,min(1,((px-a[0])*dx+(py-a[1])*dy)/length)) if length else 0
    return hypot(px-a[0]-t*dx,py-a[1]-t*dy)

def signed_distance(px,py,vertices):
    edges=((vertices[0],vertices[1]),(vertices[1],vertices[2]),(vertices[2],vertices[0]))
    sides=[cross(a,b,(px,py)) for a,b in edges]
    distance=min(edge_distance(px,py,a,b) for a,b in edges)
    return -distance if min(sides)>=0 or max(sides)<=0 else distance

def clamp(x):
    return max(0.,min(1.,x))

def coverage(distance,edge):
    t=clamp((edge+AA-distance)/(2*AA))
    return t*t*(3-2*t)

def mix(a,b,t):
    return round(a+(b-a)*clamp(t))

def paint_tile(image,crop):
    from PIL import Image
    vertices,center=fit_glyph(image,crop)
    _,_,w,h=crop
    radius=max(1.,*(hypot(x-center[0],y-center[1]) for x,y in vertices))
    # Separate coverage layers; Pillow composites in premultiplied-alpha math.
    shadow=[];rim=[];black=[];fill=[]
    for y in range(h):
        for x in range(w):
            d=signed_distance(x+.5,y+.5,vertices)
            c0,c2,c8,c13=(coverage(d,k) for k in (0,BLACK,RIM,HALO))
            t=clamp((d-RIM)/(HALO-RIM))
            shadow.append((0,0,0,round(180*(1-t)*(1-.35*t)*max(0,c13-c8))))
            t=clamp((d-BLACK)/(RIM-BLACK))
            rim.append((mix(198,255,t),mix(204,255,t),mix(214,255,t),round(255*max(0,c8-c2))))
            black.append((6,6,10,round(255*max(0,c2-c0))))
            t=clamp(.85*hypot(x+.5-center[0],y+.5-center[1])/radius+.15*(26/3)/32)
            fill.append((255,mix(210,55,t),mix(40,12,t),round(255*c0)))
    tile=Image.new("RGBA",(w,h))
    for pixels in (shadow,rim,black,fill):
        layer=Image.new("RGBA",(w,h));layer.putdata(pixels)
        tile=Image.alpha_composite(tile,layer)
    return tile

@lru_cache(maxsize=8)
def _tile(index,template_bytes):
    from PIL import Image
    import io
    with Image.open(io.BytesIO(template_bytes)) as src:
        if src.size!=SIZE:raise ValueError("Link template must be 704 × 1024.")
        return paint_tile(src,CROPS[index])

@lru_cache(maxsize=2)
def _template_bytes(path,size,mtime):
    return Path(path).read_bytes()

def template_stamp():
    stat=TEMPLATE.stat()
    return (str(TEMPLATE),stat.st_size,stat.st_mtime_ns)

def render_markers(mask):
    from PIL import Image
    template=_template_bytes(*template_stamp())
    layer=Image.new("RGBA",SIZE)
    for index,(x,y,_,_) in enumerate(CROPS):
        if mask&(1<<index):
            layer.alpha_composite(_tile(index,template),(x,y))
    return layer
