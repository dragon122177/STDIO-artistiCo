using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace VCVH.Core.Imaging;

/// <summary>Optional custom layers; defaults leave existing native compositions unchanged.</summary>
public sealed record CustomCompositionOptions(
    bool StretchBackground,
    bool CustomLore,
    Rgba32 LoreColor,
    float LoreOpacity,
    Image<Rgba32>? LoreImage = null,
    FrameAppearanceSettings? FrameAppearance = null,
    Image<Rgba32>? FrameTexture = null,
    SubjectFit SubjectFit = SubjectFit.ArtWindowCover);
