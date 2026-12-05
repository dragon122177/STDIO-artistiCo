# Neural illustration restoration (0.5.31.5)
Open Tools → Image restoration and select Local AI — anime enhancement.
Choose an optional maximum output side (aspect ratio maintained; no enlargement) and intensity.
The existing verified Real-ESRGAN anime ONNX model is downloaded on explicit first use, and inference runs locally.
DirectML is attempted on Windows; CPU is reported if GPU session initialization fails.
The model is reused while the dialog is open; processing uses bounded tiles with context.
The prepared canvas is the comparison baseline. All alpha values, semi-transparent pixels and nearby opaque edge pixels are preserved from that canvas.
This is visual enhancement, not a provenance detector or provenance-removal tool.
The output is a new PNG. Original files and existing editor import behavior are unchanged.
The shared core is available for future integration into individual resource editors. Windows GPU and actual illustration quality require manual acceptance.
