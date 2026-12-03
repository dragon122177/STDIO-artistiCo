import tempfile,unittest
from pathlib import Path
from types import SimpleNamespace as N
from PIL import Image
from core.imaging.subject_mask import masked,color_mask,refine,stroke,predict_u2net
from core.imaging.art_stage import save_project,read_project

class MaskTests(unittest.TestCase):
    def test_nondestructive(self):
        im=Image.new("RGBA",(32,32),(12,35,90,128))
        m=Image.new("L",im.size,255)
        stroke(m,(5,5),(20,5),2,False)
        self.assertEqual(masked(im,m).getpixel((10,5)),(12,35,90,0))
        stroke(m,(5,5),(20,5),2,True)
        self.assertEqual(masked(im,m).getpixel((10,5)),im.getpixel((10,5)))
        self.assertEqual(im.getpixel((10,5))[3],128)
    def test_chroma(self):
        im=Image.new("RGBA",(3,1),"white")
        im.putpixel((1,0),(245,255,255,255));im.putpixel((2,0),(10,0,0,255))
        m=color_mask(im,(255,255,255),5,10)
        self.assertEqual(list(m.getdata()),[0,128,255])
        self.assertEqual(refine(m,"invert",0).getpixel((0,0)),255)
    def test_project_mask(self):
        with tempfile.TemporaryDirectory() as d:
            path=Path(d)/"mask.vhproject";im=Image.new("RGBA",(10,10),"red");m=Image.new("L",im.size,123)
            save_project(path,{},{"subject":im,"subject_mask":m})
            _,layers=read_project(path)
            self.assertEqual(layers["subject_mask"].tobytes(),m.tobytes())
            self.assertEqual(masked(layers["subject"],layers["subject_mask"]).getpixel((0,0))[3],123)
    def test_ai_adapter(self):
        try:import numpy as np
        except ImportError:self.skipTest("Optional numpy")
        with tempfile.TemporaryDirectory() as d:
            path=Path(d)/"u2net.onnx";path.write_bytes(b"fixture")
            class Fake:
                def get_inputs(self):return [N(name="input",type="tensor(float)",shape=[1,3,320,320])]
                def run(self,_,feed):
                    assert feed["input"].shape==(1,3,320,320)
                    return [np.linspace(0,1,320*320,dtype=np.float32).reshape(1,1,320,320)]
            m=predict_u2net(Image.new("RGB",(100,80),"red"),path,lambda _:Fake())
            self.assertEqual(m.size,(100,80))
            self.assertLess(m.getpixel((0,0)),m.getpixel((99,79)))
