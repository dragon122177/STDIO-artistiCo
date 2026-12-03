# Optional local image models

Run `Start-VH-Studio-Art.bat --ai` for the existing ONNX runtime dependencies. For Real-ESRGAN use a trusted dynamic NCHW float32 RGB ONNX export whose output is RGB in [0,1] and whose native scale matches x2 or x4. The subject menu supports manual upscale and opt-in automatic processing of 480–544 pixel square-like imported subjects (x2, session only). Tiled inference has overlap, progress and cancellation between tiles. Alpha and existing masks are resized separately; the source file is never overwritten. A preview confirmation is required before changing the composition. This is a CPU ONNX adapter; speed and output quality depend on the model.

For SAM 2.1, install the official package and compatible PyTorch into the app's Python environment using the upstream installation instructions (https://github.com/facebookresearch/sam2). Obtain a trusted checkpoint matching tiny, small, base_plus or large. In Mask editor choose SAM 2 point, checkpoint, variant and replace/add/subtract, then click the subject. The mask remains editable and undoable. CUDA is used when available, otherwise CPU. The app does not download models or execute installation scripts automatically. Checkpoint files are code-adjacent trusted inputs; never select an untrusted file.

No weights are bundled. Unit tests use injected synthetic predictors and sessions, not actual model weights; real-model installation, output quality and live-game rendering remain to be validated.

## Local smoke test (v0.1.47)

The upscale preview shows before/after center crops at a common display size. The original composition is not changed until you accept. CI runs a real ONNX Runtime inference using a generated synthetic resize graph; this verifies execution, not Real-ESRGAN quality.

From the activated app environment, use a trusted checkpoint and a non-private sample image:

```
python model_validation.py upscale --image sample.png --model model-x2.onnx --scale 2 --trust-local-model
python model_validation.py sam2 --image sample.png --model sam2.1_hiera_tiny.pt --variant tiny --trust-local-model
````

Reports print JSON to the terminal without input paths, images or model names. A pass checks basic inference shape and source preservation, not segmentation accuracy, enhancement quality or game compatibility. Actual pretrained models must be checked locally.

## Text-guided cutout and edge matting (v0.1.50)

Install compatible PyTorch for your platform and Transformers with SAM 3 support (for example the documented 5.14 release) into the application environment. Obtain the model directories yourself, using trusted safetensors weights and applicable model terms. The app only opens local folders and requests local-only loading. It does not include model weights or precomputed text embeddings.

- Mask editor > SAM 3 text: select a local model directory, enter subject concepts in English, and optionally accessory concepts. Accessories are accepted individually only when near the original subject. Results remain editable and undoable.
- Mask editor > Refine edges (ViTMatte): select a local ViTMatte model directory, choose a boundary width. Only pixels within the uncertain band are replaced. Works with masks from SAM 2, SAM 3 or manual editing; limit 1536px per side.
- CUDA when available, otherwise CPU. Inference may take significant time; model quality and GPU memory requirements have not been tested on real weights.

```
python model_validation.py sam3 --image sample.png --model /path/to/model --concepts "character, creature" --accessories "sword, wings" --trust-local-model
```

API documentation: https://huggingface.co/docs/transformers/en/model_doc/sam3 and https://huggingface.co/docs/transformers/en/model_doc/vitmatte .
