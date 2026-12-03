import tempfile,unittest
from pathlib import Path
from types import SimpleNamespace as N
from PIL import Image
from core.imaging.local_ai import segment_point,merge_mask,upscale,near_512

class LocalAITests(unittest.TestCase):
    def test_point_and_merge(self):
        try:import numpy as np
        except ImportError:self.skipTest("Optional numpy")
        with tempfile.TemporaryDirectory() as d:
            path=Path(d)/"model.pt";path.write_bytes(b"fixture")
            class Fake:
                def set_image(self,im):self.shape=im.shape
                def predict(self,**kw):
                    masks=np.zeros((2,8,8),dtype=bool);masks[0,2:5,2:5]=True;masks[1,0,0]=True
                    return masks,np.array([.5,.9]),None
            out=segment_point(Image.new("RGB",(8,8)),(3,3),path,predictor_factory=lambda *_:Fake())
            self.assertEqual(out.getpixel((3,3)),255);self.assertEqual(out.getpixel((0,0)),0)
            self.assertEqual(merge_mask(Image.new("L",(8,8),255),out,"subtract").getpixel((3,3)),0)
    def test_tiled_upscale_and_cancel(self):
        try:import numpy as np
        except ImportError:self.skipTest("Optional numpy")
        with tempfile.TemporaryDirectory() as d:
            path=Path(d)/"model.onnx";path.write_bytes(b"fixture")
            class Fake:
                def get_inputs(self):return [N(name="input",type="tensor(float)",shape=[1,3,"h","w"])]
                def run(self,_,feed):return [np.repeat(np.repeat(feed["input"],2,axis=2),2,axis=3)]
            source=Image.new("RGBA",(77,69),(10,20,30,128));progress=[]
            out=upscale(source,path,2,lambda _:Fake(),lambda n,t:progress.append((n,t)),tile=32)
            self.assertEqual(out.size,(154,138));self.assertEqual(out.getpixel((100,100)),(10,20,30,128))
            self.assertEqual(progress[-1],(9,9));self.assertEqual(source.size,(77,69))
            with self.assertRaises(RuntimeError):upscale(source,path,2,lambda _:Fake(),cancel=lambda:True)
            with self.assertRaises(ValueError):upscale(source,path,4,lambda _:Fake())
        self.assertTrue(near_512(Image.new("RGB",(512,512))))
        self.assertFalse(near_512(Image.new("RGB",(704,1024))))
