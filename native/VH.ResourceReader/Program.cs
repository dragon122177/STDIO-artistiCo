using AssetsTools.NET;
using AssetsTools.NET.Extra;
using AssetsTools.NET.Texture;
using System.Globalization;
using System.Text.Json;

// VH read-only CLI. No bundle mutation, registration, or game process access.
if (args.Length != 4) {
    Console.Error.WriteLine("Expected: classdata bundle art-id-or-any output");
    return 2;
}
var manager = new AssetsManager();
try {
    var file = new FileInfo(args[1]);
    if (!file.Exists || file.Length < 8 || file.Length > 256L * 1024 * 1024)
        throw new InvalidDataException("Invalid bundle length.");
    int? expected = args[2] == "any" ? null : int.Parse(args[2], CultureInfo.InvariantCulture);
    if (expected is <= 0 or > 65535) throw new InvalidDataException("Invalid art ID.");
    manager.LoadClassPackage(args[0]);
    var bundle = manager.LoadBundleFile(file.FullName, unpackIfPacked: true);
    var assets = manager.LoadAssetsFileFromBundle(bundle, 0, false);
    manager.LoadClassDatabaseFromPackage(assets.file.Metadata.UnityVersion);
    var candidates = new List<TextureFile>();
    foreach (var info in assets.file.GetAssetsOfType(AssetClassID.Texture2D)) {
        if (candidates.Count >= 128) throw new InvalidDataException("Too many candidate textures.");
        var texture = TextureFile.ReadTextureFile(manager.GetBaseField(assets, info));
        if (expected.HasValue && (!int.TryParse(texture.m_Name, NumberStyles.None, CultureInfo.InvariantCulture, out int id) || id != expected.Value)) continue;
        candidates.Add(texture);
    }
    if (candidates.Count != 1) throw new InvalidDataException($"Expected one matching texture, found {candidates.Count}.");
    var selected = candidates[0];
    int w = selected.m_Width, h = selected.m_Height;
    if (w <= 0 || h <= 0 || w > 8192 || h > 8192 || (long)w*h > 32_000_000)
        throw new InvalidDataException("Unsupported dimensions.");
    selected.FillPictureData(assets);
    var pixels = selected.DecodeTextureRaw(selected.pictureData);
    if (pixels is null || pixels.Length != (long)w*h*4)
        throw new InvalidDataException("Texture decoder returned invalid pixel data.");
    using (var output = new FileStream(args[3], FileMode.CreateNew, FileAccess.Write, FileShare.None))
        output.Write(pixels);
    Console.WriteLine(JsonSerializer.Serialize(new { name=selected.m_Name, width=w, height=h, format=(int)selected.m_TextureFormat }));
    return 0;
} catch (Exception ex) {
    Console.Error.WriteLine(ex.GetType().Name + ": " + ex.Message);
    return 1;
} finally {
    manager.UnloadAll();
}
