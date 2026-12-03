import tempfile,unittest
from pathlib import Path
from unittest.mock import patch
from PIL import Image
from core.imaging.local_ai import upscale
from model_validation import probe

class ModelValidationTests(unittest.TestCase):
    def test_private_report(self):
        im=Image.new("RGBA",(16,16),(1,2,3,100))
        with patch("model_validation.upscale",return_value=im.resize((32,32))):
            report=probe("upscale",im,"secret-model.onnx")
        self.assertTrue(report["source_unchanged"])
        self.assertFalse(report["quality_certified"])
        self.assertNotIn("secret",str(report))
        with patch("model_validation.upscale",return_value=Image.new("RGBA",(32,32),(1,2,3,255))):
            with self.assertRaises(ValueError):probe("upscale",im,"secret-model.onnx")
        with patch("model_validation.upscale",return_value=im):
            with self.assertRaises(ValueError):probe("upscale",im,"secret-model.onnx")

    def test_actual_onnx_runtime(self):
        try:
            import onnx,onnxruntime,numpy
            from onnx import helper,TensorProto
        except ImportError:self.skipTest("Optional ONNX validation dependencies")
        with tempfile.TemporaryDirectory() as temp:
            path=Path(temp)/"synthetic.onnx"
            # Real runtime execution, synthetic nearest-neighbor graph, not trained weights.
            inputs=[helper.make_tensor_value_info("input",TensorProto.FLOAT,[1,3,"h","w"])]
            outputs=[helper.make_tensor_value_info("output",TensorProto.FLOAT,[1,3,"oh","ow"])]
            scales=helper.make_tensor("scales",TensorProto.FLOAT,[4],[1,1,2,2])
            roi=helper.make_tensor("roi",TensorProto.FLOAT,[0],[])
            node=helper.make_node("Resize",["input","roi","scales"],["output"],mode="nearest",coordinate_transformation_mode="asymmetric",nearest_mode="floor")
            graph=helper.make_graph([node],"synthetic-test",inputs,outputs,[roi,scales])
            model=helper.make_model(graph,opset_imports=[helper.make_opsetid("",13)],ir_version=8)
            onnx.checker.check_model(model);onnx.save(model,str(path))
            source=Image.new("RGBA",(53,43),(25,75,125,128))
            out=upscale(source,path,2,tile=32)
            self.assertEqual(out.size,(106,86))
            self.assertEqual(out.getpixel((80,60)),(25,75,125,128))
            self.assertEqual(probe("upscale",source,path)["status"],"pass")
