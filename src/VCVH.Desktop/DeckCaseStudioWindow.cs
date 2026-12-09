using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using Microsoft.Win32;
using SixLabors.ImageSharp.PixelFormats;
using VCVH.Core.Data;
using VCVH.Core.Imaging;
using VCVH.Core.Services;

namespace VCVH.Desktop;

public partial class MainWindow
{
    private void DeckCaseStudio_Click(object sender, RoutedEventArgs e)
    {
        CardCaseExtractionPlan? plan = null;
        if (AccessoryList.SelectedItem is AccessoryGroup group && CardCaseVariants.IsCardCase(group.Category))
        {
            try { plan = CardCaseExtractionService.Plan(group, _accessories.ToArray()); }
            catch (Exception ex) { MessageBox.Show(this, "Native set unavailable: " + ex.Message +
                "\nYou can still design and export standalone PNGs."); }
        }
        new DeckCaseStudioWindow(this, plan).ShowDialog();
    }
}

// One geometry and one set of materials are shared by every camera. No external
// renderer, game resource writes, background jobs, or additional packages.
internal sealed partial class DeckCaseStudioWindow : Window
{
    private static readonly string[] Faces = { "Front", "Back", "Left", "Right", "Lid front", "Lid back",
        "Lid left", "Lid right", "Top", "Bottom", "Interior" };
    private sealed class Face
    {
        public BitmapSource? Image;
        public string Color = "#34303D";
        public string Text = "";
        public int Fit;
        public double Zoom = 1, X, Y, TextSize = 0.12, TextY = 0.5;
    }

    public sealed record FaceSettings(string Name, string Color, string Text, int Fit, double Zoom,
        double X, double Y, double TextSize, double TextY, bool HasImage);
    public sealed record StudioSettings(int Version, double Width, double Height, double Depth,
        double LidFraction, double Yaw, double Pitch, double OpenAngle, double Framing, FaceSettings[] Faces, bool Moldings = true, LightingSettings? Lighting = null, ReliefSettings? Relief = null, SharedFrontSettings? SharedFront = null);
    public sealed record LightingSettings(bool Enabled, int ShellFinish, int ArtworkFinish,
        double Intensity, double Ambient, double Azimuth, double Elevation, double Fill, double Rim,
        double Gloss, double Grain, bool ExportNativeLit, int InteriorFinish = 8);
    private sealed record Finish(string Name,double Specular,double Power,double Grain,int Pattern,bool Metallic=false);
    private static readonly Finish[] Finishes =
    {
        new("Matte plastic / Plastico mate",.07,18,.20,0),
        new("Satin plastic / Satinado",.23,35,.12,0),
        new("Glossy lacquer / Lacado brillante",.65,105,.03,0),
        new("Polished metal / Metal pulido",.80,150,.02,0,true),
        new("Brushed metal / Metal cepillado",.43,52,.65,1,true),
        new("Leather / Cuero",.10,12,.85,2),
        new("Fine fabric / Tela fina",.04,10,.90,3),
        new("Ceramic / Ceramica",.40,78,.08,0),
        new("Normal / Original",0,1,0,0),
        new("Wood / Madera",.16,24,.88,4),
        new("Cardboard / Carton",.025,9,.95,5),
        new("Rubber / Goma",.035,12,.75,2),
        new("Velvet / Terciopelo",.045,8,.95,6)
    };

    private const int NormalFinish=8;
    private static int InheritFinish=>Finishes.Length;
    private readonly Dictionary<string, Face> _faces = Faces.ToDictionary(x => x, _ => new Face());
    private readonly CardCaseExtractionPlan? _plan;
    private readonly Viewport3D _preview = new() { ClipToBounds = true, Width = 600, Height = 600 };
    private readonly Image _texture = new() { Width = 200, Height = 140, Stretch = Stretch.Uniform };
    private readonly ComboBox _face = new(), _fit = new(), _view = new(), _resolution = new();
    private readonly TextBox _color = new(), _text = new();
    private readonly CheckBox _moldings = new() { Content = "Molded borders / Molduras", IsChecked = true };
    private readonly CheckBox _lighting = new() { Content = "Studio lighting / Iluminacion 3D", IsChecked = false },
        _nativeLit = new() { Content = "Use lighting in 7 native PNGs / Exportar con luz", IsChecked = true };
    private readonly ComboBox _shellFinish=new(),_artFinish=new(),_interiorFinish=new();
    private readonly Slider _lightIntensity=Slider(0,1.5,.75),_ambient=Slider(.10,1,.62),
        _lightAzimuth=Slider(-180,180,-35),_lightElevation=Slider(5,85,45),
        _fill=Slider(0,.8,.20),_rim=Slider(0,.8,.18),_gloss=Slider(0,1,.55),_grain=Slider(0,1,.65);
    // Reference sprites measured at alpha > 127: closed 417x510 / 416x508,
    // open 328x484 (512px canvas). These are projected target proportions,
    // not recovered measurements of Konami's source mesh.
    private const double ReferenceWidth=1.40,ReferenceHeight=1.78,ReferenceDepth=1.12,
        ReferenceLid=.42,ReferenceYaw=26,ReferencePitch=13,ReferenceOpenAngle=95;
    private readonly Slider _zoom = Slider(0.25, 3, 1), _x = Slider(-1, 1, 0), _y = Slider(-1, 1, 0),
        _textSize = Slider(.035, .35, .12), _textY = Slider(.05, .95, .5),
        _width = Slider(.8, 2, ReferenceWidth), _height = Slider(1, 2.5, ReferenceHeight), _depth = Slider(.35, 1.5, ReferenceDepth),
        _lid = Slider(.18, .45, ReferenceLid), _yaw = Slider(0, 65, ReferenceYaw), _pitch = Slider(5, 45, ReferencePitch),
        _angle = Slider(0, 160, ReferenceOpenAngle), _framing = Slider(.65, 1.35, 1);
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap };
    private bool _loading = true;
    private bool _autosaveActive,_needsAutosave;
    private string _recoverySession=Guid.NewGuid().ToString("N");
    private readonly System.Windows.Threading.DispatcherTimer _autosaveTimer=new(){Interval=TimeSpan.FromMinutes(2)};
    private readonly System.Windows.Threading.DispatcherTimer _previewTimer=new(){Interval=TimeSpan.FromMilliseconds(55)};
    private static Slider Slider(double min, double max, double value) =>
        new() { Minimum = min, Maximum = max, Value = value, Margin = new Thickness(0, 0, 0, 5) };

    public DeckCaseStudioWindow(Window owner, CardCaseExtractionPlan? plan)
    {
        if (owner.IsVisible) Owner = owner;
        _plan = plan; Title = "Deck Case Studio 3D / Estudio de estuches";
        Width = 1100; Height = 760; MinWidth = 760; MinHeight = 490;
        MaxWidth = SystemParameters.WorkArea.Width; MaxHeight = SystemParameters.WorkArea.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = owner.Background; Foreground = owner.Foreground;
        foreach (var face in _faces.Values) face.Color = "#612B86";
        _faces["Interior"].Color = "#473054"; _faces["Interior"].Fit = 1;
        var root = new DockPanel { Margin = new Thickness(12) };
        var bottom = new StackPanel();
        var actions = new WrapPanel();
        AddButton(actions, "Export 3 PNGs…", () => Export(false));
        AddButton(actions, "Export surface PNGs…", ExportFaces);
        AddButton(actions, "Save project…", SaveProject);
        AddButton(actions, "Open project…", OpenProject);
        AddButton(actions, "Recover project / Recuperar", RecoverProject);
        AddButton(actions, "Open storage / Archivos", () => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(AppContext.BaseDirectory){UseShellExecute=true}));
        if (_plan != null) AddButton(actions, "Export 7 native PNGs…", () => Export(true));
        bottom.Children.Add(actions); bottom.Children.Add(_status);
        DockPanel.SetDock(bottom, Dock.Bottom); root.Children.Add(bottom);
        var panel = new Grid();
        panel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(290) });
        panel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var settings = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
        var scroll = new ScrollViewer { Content = settings, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        panel.Children.Add(scroll);
        settings.Children.Add(new TextBlock { Text = "Surface / Superficie", FontWeight = FontWeights.Bold });
        foreach (var f in Faces) _face.Items.Add(f);
        settings.Children.Add(_face);
        var imageActions = new WrapPanel();
        AddButton(imageActions, "Load image…", LoadImage);
        AddButton(imageActions, "Clear image", ClearCurrentImage);
        settings.Children.Add(imageActions);
        settings.Children.Add(_texture);
        AddBaseColorControls(settings);
        foreach (var f in new[] { "Fit", "Cover", "Stretch" }) _fit.Items.Add(f);
        Field(settings, "Image placement", _fit);
        Field(settings, "Zoom", _zoom); Field(settings, "Horizontal offset", _x); Field(settings, "Vertical offset", _y);
        AddSharedFrontControls(settings);
        _text.AcceptsReturn = true; _text.MinHeight = 44; _text.TextWrapping = TextWrapping.Wrap;
        _text.MaxLength = 200;
        Field(settings, "Text overlay / Texto", _text);
        Field(settings, "Text size", _textSize); Field(settings, "Text vertical position", _textY);
        settings.Children.Add(new Separator());
        settings.Children.Add(_moldings);
        AddReliefControls(settings);
        var lightingPanel=new StackPanel();
        lightingPanel.Children.Add(_lighting);
        foreach(var finish in Finishes)
        {
            _shellFinish.Items.Add(finish.Name);_artFinish.Items.Add(finish.Name);_interiorFinish.Items.Add(finish.Name);
        }
        _artFinish.Items.Add("Same as shell / Igual que carcasa");
        _shellFinish.SelectedIndex=NormalFinish;_artFinish.SelectedIndex=InheritFinish;_interiorFinish.SelectedIndex=NormalFinish;
        Field(lightingPanel,"Exterior construction / Material exterior",_shellFinish);
        Field(lightingPanel,"Printed surface / Material bajo el arte",_artFinish);
        Field(lightingPanel,"Interior lining / Revestimiento interior",_interiorFinish);
        lightingPanel.Children.Add(new TextBlock{Text="Materials work with or without studio lights. Normal preserves the original surface.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,4)});
        Field(lightingPanel,"Key intensity / Intensidad",_lightIntensity);
        Field(lightingPanel,"Ambient / Ambiente",_ambient);
        Field(lightingPanel,"Light direction / Direccion",_lightAzimuth);
        Field(lightingPanel,"Light height / Altura",_lightElevation);
        Field(lightingPanel,"Fill / Relleno",_fill);
        Field(lightingPanel,"Rim / Contraluz",_rim);
        Field(lightingPanel,"Gloss / Brillo",_gloss);
        Field(lightingPanel,"Microtexture / Microtextura",_grain);
        lightingPanel.Children.Add(_nativeLit);
        AddButton(lightingPanel,"Reset light / Restablecer luz",ResetLighting);
        settings.Children.Add(new Expander{Header="Lighting & materials / Luz y materiales",Content=lightingPanel,IsExpanded=true});
        settings.Children.Add(new Separator());
        AddButton(settings, "Reference proportions / Proporciones", ResetGeometry);
        Field(settings, "Box width", _width); Field(settings, "Box height", _height);
        Field(settings, "Box depth", _depth); Field(settings, "Lid height", _lid);
        Field(settings, "Camera yaw", _yaw); Field(settings, "Camera elevation", _pitch);
        Field(settings, "Open angle", _angle); Field(settings, "Framing scale", _framing);
        foreach (var r in new[] { 512, 1024, 2048, 4096 }) _resolution.Items.Add(r);
        _resolution.SelectedIndex = 1; Field(settings, "PNG resolution", _resolution);
        var right = new DockPanel();
        Grid.SetColumn(right, 1); panel.Children.Add(right);
        var header = new StackPanel();
        foreach (var s in new[] { "Normal", "Reverse", "Open" }) _view.Items.Add(s);
        _view.SelectedIndex = 0;
        Field(header, "Preview / Vista previa", _view);
        header.Children.Add(new TextBlock { Text = "One shared model. Optional studio lighting and materials. Transparent PNG export.\n" +
            "Rounded molded shell, recessed panels and deep hollow lid. Reference-inspired cameras; native alignment remains approximate.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
        DockPanel.SetDock(header, Dock.Top); right.Children.Add(header);
        right.Children.Add(new Border { Background = new SolidColorBrush(Color.FromRgb(104, 104, 111)),
            Child = new Viewbox { Child = _preview, Stretch = Stretch.Uniform }, Padding = new Thickness(8) });
        root.Children.Add(panel); Content = root;
        _previewTimer.Tick+=(_,_)=>{_previewTimer.Stop();Refresh();};
        var autoRecovery=new CheckBox{Content="Automatic recovery / Recuperacion automatica (optional)",IsChecked=false,Margin=new Thickness(0,4,0,4)};
        bottom.Children.Insert(1,autoRecovery);
        autoRecovery.Checked+=(_,_)=>{_autosaveActive=true;_needsAutosave=true;_autosaveTimer.Start();};
        autoRecovery.Unchecked+=(_,_)=>{_autosaveActive=false;_autosaveTimer.Stop();};
        _autosaveTimer.Tick+=(_,_)=>TryAutosave();
        Closing+=(_,e)=>
        {
            if(_autosaveActive&&!TryAutosave()&&MessageBox.Show(this,
                "Recovery save failed. Close without a new recovery copy?","Deck Case Studio",
                MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)e.Cancel=true;
        };
        Closed+=(_,_)=>{_autosaveActive=false;_autosaveTimer.Stop();_previewTimer.Stop();_preview.Children.Clear();_texture.Source=null;};
        _face.SelectionChanged += (_, _) => SyncFace();
        _fit.SelectionChanged += (_, _) => EditFace();
        _view.SelectionChanged += (_, _) => Refresh();
        _moldings.Checked += (_, _) => Refresh();
        _moldings.Unchecked += (_, _) => Refresh();
        _lighting.Checked+=(_,_)=>Refresh();_lighting.Unchecked+=(_,_)=>Refresh();
        _nativeLit.Checked+=(_,_)=>{if(_autosaveActive&&!_loading)_needsAutosave=true;};
        _nativeLit.Unchecked+=(_,_)=>{if(_autosaveActive&&!_loading)_needsAutosave=true;};
        _shellFinish.SelectionChanged+=(_,_)=>Refresh();_artFinish.SelectionChanged+=(_,_)=>Refresh();_interiorFinish.SelectionChanged+=(_,_)=>Refresh();
        foreach(var slider in new[]{_lightIntensity,_ambient,_lightAzimuth,_lightElevation,_fill,_rim,_gloss,_grain})
            slider.ValueChanged+=(_,_)=>QueuePreview();
        _color.TextChanged += (_, _) => EditFace();
        _text.TextChanged += (_, _) => EditFace();
        foreach (var slider in new[] { _zoom, _x, _y, _textSize, _textY })
            slider.ValueChanged += (_, _) => EditFace();
        foreach (var slider in new[] { _width, _height, _depth, _lid, _yaw, _pitch, _angle, _framing })
            slider.ValueChanged += (_, _) => QueuePreview();
        _face.SelectedIndex = 0;
        _loading = false; SyncFace();
        _status.Text = plan == null ? "Standalone mode. Select a complete case in Accessories to export a native set."
            : "Native target: " + plan.Name + " / " + plan.Id + " · export only; nothing is installed.";
    }

    private void ResetGeometry()
    {
        _loading=true;
        try
        {
            _width.Value=ReferenceWidth; _height.Value=ReferenceHeight; _depth.Value=ReferenceDepth;
            _lid.Value=ReferenceLid; _yaw.Value=ReferenceYaw; _pitch.Value=ReferencePitch;
            _angle.Value=ReferenceOpenAngle; _framing.Value=1; // leave moldings, artwork and materials untouched
        }
        finally { _loading=false; }
        Refresh();
    }

    private LightingSettings CaptureLighting()=>new(_lighting.IsChecked==true,Math.Max(0,_shellFinish.SelectedIndex),
        Math.Max(0,_artFinish.SelectedIndex),_lightIntensity.Value,_ambient.Value,_lightAzimuth.Value,
        _lightElevation.Value,_fill.Value,_rim.Value,_gloss.Value,_grain.Value,_nativeLit.IsChecked==true,Math.Max(0,_interiorFinish.SelectedIndex));
    private static LightingSettings DefaultLighting()=>new(false,NormalFinish,InheritFinish,.75,.62,-35,45,.20,.18,.55,.65,true,NormalFinish);
    private void ValidateLighting(LightingSettings l)
    {
        if(l.ShellFinish<0||l.ShellFinish>=Finishes.Length||l.ArtworkFinish<0||l.ArtworkFinish>InheritFinish||l.InteriorFinish<0||l.InteriorFinish>=Finishes.Length)
            throw new InvalidDataException("Unknown material preset.");
        foreach(var p in new[]{(_lightIntensity,l.Intensity),(_ambient,l.Ambient),(_lightAzimuth,l.Azimuth),
            (_lightElevation,l.Elevation),(_fill,l.Fill),(_rim,l.Rim),(_gloss,l.Gloss),(_grain,l.Grain)})
            Bounded(p.Item2,p.Item1);
    }
    private void ApplyLighting(LightingSettings l)
    {
        _lighting.IsChecked=l.Enabled;_shellFinish.SelectedIndex=l.ShellFinish;_artFinish.SelectedIndex=l.ArtworkFinish;_interiorFinish.SelectedIndex=l.InteriorFinish;
        _lightIntensity.Value=l.Intensity;_ambient.Value=l.Ambient;_lightAzimuth.Value=l.Azimuth;
        _lightElevation.Value=l.Elevation;_fill.Value=l.Fill;_rim.Value=l.Rim;_gloss.Value=l.Gloss;
        _grain.Value=l.Grain;_nativeLit.IsChecked=l.ExportNativeLit;
    }
    private void ResetLighting()
    {
        _loading=true;
        try{var l=DefaultLighting();_lighting.IsChecked=true;_lightIntensity.Value=l.Intensity;_ambient.Value=l.Ambient;_lightAzimuth.Value=l.Azimuth;_lightElevation.Value=l.Elevation;_fill.Value=l.Fill;_rim.Value=l.Rim;_gloss.Value=l.Gloss;}
        finally{_loading=false;}
        Refresh();
    }

    private Face Current => _faces[_face.SelectedItem as string ?? Faces[0]];
    private static void Field(Panel panel, string label, FrameworkElement element)
    {
        panel.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 5, 0, 2) });
        panel.Children.Add(element);
    }
    private void AddButton(Panel panel, string title, Action action)
    {
        var button = new Button { Content = title, Padding = new Thickness(9, 4, 9, 4), Margin = new Thickness(3) };
        button.Click += (_, _) => { try { action(); } catch (Exception ex) { _status.Text = ex.Message; } };
        panel.Children.Add(button);
    }
    private void SyncFace()
    {
        if (_loading || _face.SelectedIndex < 0) return;
        _loading = true;
        var f = Current;
        _color.Text = f.Color; _text.Text = f.Text; _fit.SelectedIndex = f.Fit;
        _zoom.Value = f.Zoom; _x.Value = f.X; _y.Value = f.Y;
        _textSize.Value = f.TextSize; _textY.Value = f.TextY;
        _loading = false; SyncSharedFrontUi(); Refresh();
    }
    private static bool ValidColor(string value) => value.Length == 7 && value[0] == '#' &&
        value.Skip(1).All(Uri.IsHexDigit);
    private void EditFace()
    {
        if (_loading || _face.SelectedIndex < 0) return;
        var f = Current;
        if (ValidColor(_color.Text)) f.Color = _color.Text;
        UpdateBaseColorSwatch(f.Color);
        f.Text = _text.Text; f.Fit = Math.Max(0, _fit.SelectedIndex);
        f.Zoom = _zoom.Value; f.X = _x.Value; f.Y = _y.Value;
        f.TextSize = _textSize.Value; f.TextY = _textY.Value;
        Refresh();
    }

    private static BitmapSource ReadImage(string path)
    {
        var file = new FileInfo(path);
        if (!file.Exists || file.Length > 64L * 1024 * 1024) throw new InvalidDataException("Image exceeds 64 MiB.");
        var info = SafeImage.Identify(path);
        if (info.Width < 1 || info.Height < 1 || (long)info.Width * info.Height > 16_777_216 ||
            info.Width > 8192 || info.Height > 8192) throw new InvalidDataException("Image exceeds the 16 MP limit.");
        using var image = SafeImage.Load<Rgba32>(path);
        if (image.Frames.Count != 1) throw new InvalidDataException("Use a single-frame image.");
        var pixels = new byte[checked(image.Width * image.Height * 4)];
        for (int y = 0; y < image.Height; y++)
            for (int x = 0; x < image.Width; x++)
            {
                var p = image[x, y]; int i = (y * image.Width + x) * 4;
                pixels[i] = p.B; pixels[i + 1] = p.G; pixels[i + 2] = p.R; pixels[i + 3] = p.A;
            }
        var bitmap = BitmapSource.Create(image.Width, image.Height, 96, 96, PixelFormats.Bgra32,
            null, pixels, image.Width * 4);
        bitmap.Freeze(); return bitmap;
    }
    private static void CheckImageBudget(IEnumerable<BitmapSource?> images)
    {
        if (images.Where(i => i != null).Sum(i => (long)i!.PixelWidth * i.PixelHeight) > 48_000_000)
            throw new InvalidDataException("Project images exceed the combined 48 MP memory budget.");
    }
    private void LoadImage()
    {
        var dialog = new OpenFileDialog { Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.webp" };
        if (dialog.ShowDialog(this) != true) return;
        var image = ReadImage(dialog.FileName);
        if (IsLinkedFront((string)_face.SelectedItem)) { SetSharedImage(image); return; }
        CheckImageBudget(_faces.Values.Where(f => !ReferenceEquals(f, Current)).Select(f => f.Image).Append(_sharedFrontImage).Append(image));
        Current.Image = image; Refresh();
    }

    // Surface compositions use a common coordinate system and explicit clipping.
    // No lighting is baked into artwork; the same brush is used on every view.
    private DrawingGroup Surface(string name)
    {
        var f = _faces[name];
        var (w, h) = SurfaceSize(name);
        double ratio = w / h;
        var rect = new Rect(0, 0, 512 * ratio, 512);
        var drawing = new DrawingGroup();
        using (var dc = drawing.Open())
        {
            dc.PushClip(new RectangleGeometry(rect));
            dc.DrawRectangle(new SolidColorBrush((Color)ColorConverter.ConvertFromString(f.Color)), null, rect);
            if (IsLinkedFront(name)) DrawSharedFront(dc,name,rect);
            else if (f.Image is { } img)
            {
                double sx = rect.Width / img.PixelWidth, sy = rect.Height / img.PixelHeight;
                double scale = f.Fit == 1 ? Math.Max(sx, sy) : Math.Min(sx, sy);
                double iw = (f.Fit == 2 ? rect.Width : img.PixelWidth * scale) * f.Zoom;
                double ih = (f.Fit == 2 ? rect.Height : img.PixelHeight * scale) * f.Zoom;
                dc.DrawImage(img, new Rect((rect.Width - iw) / 2 + f.X * rect.Width / 2,
                    (rect.Height - ih) / 2 + f.Y * rect.Height / 2, iw, ih));
            }
            if (!string.IsNullOrWhiteSpace(f.Text))
            {
                var ft = new FormattedText(f.Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                    new Typeface("Segoe UI Semibold"), rect.Height * f.TextSize, Brushes.White, 1)
                { MaxTextWidth = rect.Width * .94, TextAlignment = TextAlignment.Center };
                dc.DrawText(ft, new Point(rect.Width * .03, rect.Height * f.TextY - ft.Height / 2));
            }
            dc.Pop();
        }
        drawing.Freeze(); return drawing;
    }

    private (double Width, double Height) SurfaceSize(string name)
    {
        double w = _width.Value, h = _height.Value, d = _depth.Value, l = h * _lid.Value;
        return name switch
        {
            "Left" or "Right" => (d, h - l),
            "Lid left" or "Lid right" => (d, l),
            "Lid front" or "Lid back" => (w, l),
            "Top" or "Bottom" or "Interior" => (w, d),
            _ => (w, h - l)
        };
    }

    private static Material Flat(Brush brush)
    {
        var material = new DiffuseMaterial(brush); material.Freeze(); return material;
    }
    // WPF's default relative viewport renormalizes the UV bounding box of
    // every mesh, stretching the complete image onto each narrow bevel.
    // Fix the brush to the shared unit UV square instead.
    private static Material SurfaceMaterial(Drawing drawing) => Flat(new DrawingBrush(drawing)
    {
        ViewportUnits = BrushMappingMode.Absolute,
        Viewport = new Rect(0, 0, 1, 1),
        ViewboxUnits = BrushMappingMode.RelativeToBoundingBox,
        Viewbox = new Rect(0, 0, 1, 1),
        Stretch = Stretch.Fill,
        TileMode = TileMode.None,
        AlignmentX = AlignmentX.Left,
        AlignmentY = AlignmentY.Top
    });

    private static Point3D P(double x, double y, double z) => new(x, y, z);

    private static void Polygon(Model3DGroup model, Material material, Point3D[] points,
        Point[] uv, bool twoSided = false)
    {
        var mesh = new MeshGeometry3D
        {
            Positions = new Point3DCollection(points),
            TextureCoordinates = new PointCollection(uv)
        };
        for (int i = 1; i + 1 < points.Length; i++)
        {
            mesh.TriangleIndices.Add(0);
            mesh.TriangleIndices.Add(i);
            mesh.TriangleIndices.Add(i + 1);
        }
        mesh.Freeze();
        var face = new GeometryModel3D(mesh, material);
        if (twoSided) face.BackMaterial = material;
        model.Children.Add(face);
    }

    // Rounded rectangular ring, clockwise as seen in the X/Z plane.
    // Four arcs are separated by four straight, individually textured panels.
    private const int CornerSteps = 6;
    private const int ArcLength = CornerSteps + 1;
    private static Point3D[] Ring(double w,double d,double radius,Func<double,double> height)
    {
        double x=w/2,z=d/2;
        double r=Math.Clamp(radius,.001,Math.Min(x,z)*.75);
        var centers=new[]{(x-r,z-r),(x-r,-z+r),(-x+r,-z+r),(-x+r,z-r)};
        var result=new List<Point3D>();
        for(int c=0;c<4;c++)
        for(int k=0;k<=CornerSteps;k++)
        {
            double angle=(90-c*90-k*90.0/CornerSteps)*Math.PI/180;
            double xx=centers[c].Item1+r*Math.Cos(angle),zz=centers[c].Item2+r*Math.Sin(angle);
            result.Add(P(xx,height(zz),zz));
        }
        return result.ToArray();
    }

    private static Material Tone(string hex,double factor)
    {
        var c=(Color)ColorConverter.ConvertFromString(hex);
        byte Scale(byte n)=>(byte)Math.Clamp(Math.Round(n*factor),0,255);
        return Flat(new SolidColorBrush(Color.FromRgb(Scale(c.R),Scale(c.G),Scale(c.B))));
    }

    private static readonly Point[] UnitQuad={new(0,1),new(1,1),new(1,0),new(0,0)};
    private static int StraightFace(int i) => i%ArcLength==CornerSteps
        ? new[]{3,1,2,0}[i/ArcLength] : -1;
    private static int EdgeFace(int i)
    {
        int corner=i/ArcLength,k=i%ArcLength;
        return k<CornerSteps/2 ? new[]{0,3,1,2}[corner] : new[]{3,1,2,0}[corner];
    }

    // Artwork appears on precisely one full-UV quad per planar surface.
    // Rounded corners and cap shoulders use their adjacent base-color material.
    private static void Band(Model3DGroup model,Point3D[] lower,Point3D[] upper,
        Material[] flat,Material[] edges,bool inward=false)
    {
        for(int i=0;i<lower.Length;i++)
        {
            int j=(i+1)%lower.Length,face=StraightFace(i);
            var pts=new[]{lower[i],lower[j],upper[j],upper[i]};
            if(inward)Array.Reverse(pts);
            Polygon(model,face>=0?flat[face]:edges[EdgeFace(i)],pts,UnitQuad);
        }
    }

    private static void Cap(Model3DGroup model,Material material,Point3D[] ring,
        double w,double d,bool up)
    {
        var pts=(Point3D[])ring.Clone();
        if(!up)Array.Reverse(pts);
        // Use a full square of UV space even for the inset rounded cap.
        double x=pts.Max(p=>Math.Abs(p.X)),z=pts.Max(p=>Math.Abs(p.Z));
        Polygon(model,material,pts,pts.Select(p=>new Point(.5+p.X/(2*x),.5-p.Z/(2*z))).ToArray());
    }

    private static void Rim(Model3DGroup model,Material material,Point3D[] outer,Point3D[] inner)
    {
        for(int i=0;i<outer.Length;i++)
        {
            int j=(i+1)%outer.Length;
            Polygon(model,material,new[]{outer[i],outer[j],inner[j],inner[i]},UnitQuad,true);
        }
    }

    // One continuous atlas for the concave inner lid. Its perimeter
    // folds down the four walls; its center covers the main panel.
    private static void InteriorLid(Model3DGroup model,Material artwork,Point3D[] opening,Point3D[] cap)
    {
        double x=opening.Max(p=>Math.Abs(p.X)),z=opening.Max(p=>Math.Abs(p.Z));
        var mesh=new MeshGeometry3D();
        Point UV(Point3D p,double inset)=>new(.5+(1-2*inset)*p.X/(2*x),.5-(1-2*inset)*p.Z/(2*z));
        void Add(Point3D[] pts,Point[] uv)
        {
            int offset=mesh.Positions.Count;
            for(int i=0;i<pts.Length;i++){mesh.Positions.Add(pts[i]);mesh.TextureCoordinates.Add(uv[i]);}
            for(int i=1;i+1<pts.Length;i++){mesh.TriangleIndices.Add(offset);mesh.TriangleIndices.Add(offset+i);mesh.TriangleIndices.Add(offset+i+1);}
        }
        const double inset=.10;
        var reversed=cap.Reverse().ToArray();
        Add(reversed,reversed.Select(p=>UV(p,inset)).ToArray());
        for(int i=0;i<opening.Length;i++)
        {
            int j=(i+1)%opening.Length;
            Add(new[]{opening[j],opening[i],cap[i],cap[j]},
                new[]{UV(opening[j],0),UV(opening[i],0),UV(cap[i],inset),UV(cap[j],inset)});
        }
        mesh.Freeze();
        model.Children.Add(new GeometryModel3D(mesh,artwork));
    }

    // A small raised frame follows the actual sloped face. Its four strips
    // leave the center clear for artwork; the inner ridge provides depth.
    private static void PanelFrame(Model3DGroup model,Point3D[] lo,Point3D[] hi,
        Material[] dark,Material[] light, bool lid)
    {
        for(int i=0;i<lo.Length;i++)
        {
            int face=StraightFace(i);if(face<0)continue;
            int j=(i+1)%lo.Length;
            var normal=Vector3D.CrossProduct(lo[j]-lo[i],hi[i]-lo[i]);normal.Normalize();
            Point3D At(double u,double v,double lift)
            {
                var a=lo[i]+(lo[j]-lo[i])*u;var b=hi[i]+(hi[j]-hi[i])*u;
                return a+(b-a)*v+normal*lift;
            }
            void Frame(double u0,double v0,double u1,double v1,double du,double dv,double depth,Material mat)
            {
                var outer=new[]{At(u0,v0,depth),At(u1,v0,depth),At(u1,v1,depth),At(u0,v1,depth)};
                var inner=new[]{At(u0+du,v0+dv,depth),At(u1-du,v0+dv,depth),
                    At(u1-du,v1-dv,depth),At(u0+du,v1-dv,depth)};
                Rim(model,mat,outer,inner);
            }
            // Physical-width moldings, rather than distorted full-face textures.
            double width=(lo[j]-lo[i]).Length;
            double height=Math.Min((hi[i]-lo[i]).Length,(hi[j]-lo[j]).Length);
            double u=Math.Clamp(.036/width,.035,.14),v=Math.Clamp(.036/height,.035,.16);
            Frame(u,v,1-u,1-v,u*.55,v*.55,.002,dark[face]);
            Frame(u*1.22,v*1.22,1-u*1.22,1-v*1.22,u*.30,v*.30,.006,light[face]);
        }
    }

    private static void Shell(Model3DGroup model,double w,double d,double low,double high,
        double seamFront,double seamBack,Material[] art,Material[] colors,Material[] edgeLight,
        Material[] edgeDark,Material cap,Material inside,Material interiorArtwork,Material rim,
        bool lid,bool moldings)
    {
        double t=Math.Min(lid?.079:.075,Math.Min(w,d)*(lid?.089:.085));
        // The body floor may be thinner than the side walls to preserve usable cavity depth.
        double capThickness=lid?t:t*.84;
        double radius=Math.Min(.078,Math.Min(w,d)*.095);
        double roll=Math.Min(.052,Math.Min(w,d)*.060);
        double Seam(double z)=>seamFront+(seamBack-seamFront)*(.5-z/d);
        double capY=lid?high:low,sign=lid?1:-1;
        // Thick rounded top/bottom transition. The main panel is exactly one
        // quad; three separate roll rings have no image on them.
        var seam=Ring(w,d,radius,Seam);
        var shoulder=Ring(w,d,radius,_=>capY-sign*roll);
        var insideSeam=Ring(w-2*t,d-2*t,Math.Max(.006,radius-t),Seam);
        var insideCap=Ring(w-2*t,d-2*t,Math.Max(.006,radius-t),_=>capY-sign*capThickness);
        var previous=shoulder;
        var plain=new[]{inside,inside,inside,inside};
        if(lid)Band(model,seam,shoulder,art,colors);
        else Band(model,shoulder,seam,art,colors);
        for(int k=1;k<=4;k++)
        {
            double angle=k*Math.PI/8;
            double inset=roll*(1-Math.Cos(angle)), y=capY-sign*roll*(1-Math.Sin(angle));
            var next=Ring(w-2*inset,d-2*inset,Math.Max(.005,radius-inset),_=>y);
            var tone=k<=2?colors:edgeLight;
            if(lid)Band(model,previous,next,tone,tone);
            else Band(model,next,previous,tone,tone);
            previous=next;
        }
        Cap(model,cap,previous,w,d,lid);
        if(lid)InteriorLid(model,interiorArtwork,insideSeam,insideCap);
        else
        {
            Band(model,insideCap,insideSeam,plain,plain,true);
            Cap(model,inside,insideCap,w,d,true);
        }
        Rim(model,rim,seam,insideSeam);
        if(moldings)
        {
            if(lid)PanelFrame(model,seam,shoulder,edgeDark,edgeLight,true);
            else PanelFrame(model,shoulder,seam,edgeDark,edgeLight,false);
        }
    }

    // Continuous inner sleeve with a lowered central front lip. Its base
    // overlaps the body wall; the center remains open all the way to the floor.
    private static void Collar(Model3DGroup model,double w,double d,double seamFront,double seamBack,
        double h,Material outside,Material inside,Material rim)
    {
        double t=Math.Min(.075,Math.Min(w,d)*.085);
        double x=w/2-t*1.12,z=d/2-t*1.12;
        double b=Math.Min(.06,Math.Min(x,z)*.20);
        double rise=Math.Min(Math.Min(h*.17,Math.Min(w,d)*.27),Math.Max(.005,(h-seamBack-t)*.80));
        double wall=Math.Min(.0475,t*.65);
        double Seam(double zz)=>seamFront+(seamBack-seamFront)*(.5-zz/d);
        var outline=new (double X,double Z,double Rise)[]{
            (-x+b,z,rise),(-x*.69,z,rise),(-x*.56,z,rise*.18),
            (x*.56,z,rise*.18),(x*.69,z,rise),(x-b,z,rise),
            (x,z-b,rise),(x,-z+b,rise*.65),(x-b,-z,rise*.65),
            (-x+b,-z,rise*.65),(-x,-z+b,rise*.65),(-x,z-b,rise)};
        Point3D A(int i,bool inner,bool top)
        {
            var p=outline[i];
            double xx=inner?p.X*(x-wall)/x:p.X,zz=inner?p.Z*(z-wall)/z:p.Z;
            return P(xx,Seam(p.Z)+(top?p.Rise:-t*1.5),zz);
        }
        for(int i=0;i<outline.Length;i++)
        {
            int j=(i+1)%outline.Length;
            Polygon(model,outside,new[]{A(i,false,false),A(j,false,false),A(j,false,true),A(i,false,true)},UnitQuad);
            Polygon(model,inside,new[]{A(j,true,false),A(i,true,false),A(i,true,true),A(j,true,true)},UnitQuad);
            Polygon(model,rim,new[]{A(i,false,true),A(j,false,true),A(j,true,true),A(i,true,true)},UnitQuad,true);
        }
    }

    // These are WPF diffuse/specular approximations, not a PBR shader.
    // A single material group per surface keeps UV mapping and artwork intact.
    private static DrawingBrush Microtexture(Finish finish,double strength)
    {
        var tile=new DrawingGroup();
        using(var dc=tile.Open())
        {
            dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,48,48));
            var random=new Random(781);
            double alpha=Math.Clamp(strength*finish.Grain,0,1)*(finish.Pattern>=2?.36:.24);
            var dark=new SolidColorBrush(Color.FromArgb((byte)(alpha*255),0,0,0));
            var light=new SolidColorBrush(Color.FromArgb((byte)(alpha*160),255,255,255));
            if(finish.Pattern==1)
            {
                for(int i=0;i<24;i++)
                {
                    double y=i*2;
                    dc.DrawLine(new Pen(i%3==0?light:dark,.38),new Point(0,y),new Point(48,y));
                }
            }
            else if(finish.Pattern==4)
            {
                for(int i=0;i<14;i++)
                {
                    double y=i*3.5;
                    var geometry=new StreamGeometry();
                    using(var g=geometry.Open())
                    {
                        g.BeginFigure(new Point(0,y),false,false);
                        g.BezierTo(new Point(12,y+4*Math.Sin(i)),new Point(35,y-3*Math.Cos(i)),new Point(48,y),true,false);
                    }
                    dc.DrawGeometry(null,new Pen(i%3==0?light:dark,i%3==0?1.1:.55),geometry);
                }
            }
            else if(finish.Pattern==5||finish.Pattern==6)
            {
                for(int i=0;i<180;i++)
                {
                    double x=random.NextDouble()*48,y=random.NextDouble()*48;
                    double length=finish.Pattern==5?1.8+random.NextDouble()*2:.7+random.NextDouble();
                    dc.DrawLine(new Pen(i%3==0?light:dark,finish.Pattern==5?.55:.8),new Point(x,y),
                        new Point(x+length,y+(finish.Pattern==5?.5:1.3)));
                }
            }
            else if(finish.Pattern==3)
            {
                for(int i=0;i<12;i++)
                {
                    double p=i*4;
                    dc.DrawLine(new Pen(dark,.65),new Point(p,0),new Point(p,48));
                    dc.DrawLine(new Pen(light,.55),new Point(0,p),new Point(48,p));
                }
            }
            else
            {
                for(int i=0;i<(finish.Pattern==2?160:95);i++)
                {
                    double x=random.NextDouble()*48,y=random.NextDouble()*48;
                    double radius=finish.Pattern==2?.65+random.NextDouble()*.7:.25+random.NextDouble()*.30;
                    dc.DrawEllipse(i%3==0?light:dark,null,new Point(x,y),radius,radius*.75);
                }
            }
        }
        tile.Freeze();
        var brush=new DrawingBrush(tile){TileMode=TileMode.Tile,ViewportUnits=BrushMappingMode.Absolute,
            Viewport=new Rect(0,0,.12,.12),Stretch=Stretch.Fill};
        brush.Freeze();return brush;
    }
    private static Material Finished(Material original,Finish finish,LightingSettings settings,bool lit=true)
    {
        if(original is not DiffuseMaterial diffuse||finish==Finishes[NormalFinish])return original;
        Material baseMaterial=diffuse;
        // Composite the material grain over the original albedo in unit UV
        // space. This preserves imported colors and texture placement without
        // stacking additional diffuse lighting or mutating source images.
        if(settings.Grain>0&&finish.Grain>0)
        {
            var drawing=new DrawingGroup();
            using(var dc=drawing.Open())
            {
                var bounds=new Rect(0,0,1,1);
                dc.DrawRectangle(diffuse.Brush,null,bounds);
                dc.DrawRectangle(Microtexture(finish,settings.Grain),null,bounds);
            }
            drawing.Freeze();
            baseMaterial=SurfaceMaterial(drawing);
        }
        double amount=lit?Math.Clamp(finish.Specular*settings.Gloss*1.35,0,.85):0;
        if(amount<=0)return baseMaterial;
        var group=new MaterialGroup();
        group.Children.Add(baseMaterial);
        var tint=finish.Metallic&&diffuse.Brush is SolidColorBrush solid
            ? Color.FromRgb((byte)((solid.Color.R+255)/2),(byte)((solid.Color.G+255)/2),(byte)((solid.Color.B+255)/2))
            : Colors.White;
        var highlight=new SolidColorBrush(tint){Opacity=amount};
        group.Children.Add(new SpecularMaterial(highlight,finish.Power));
        group.Freeze();return group;
    }
    private static Color LightColor(double amount)
    {
        float n=(float)Math.Clamp(amount,0,1);
        return Color.FromScRgb(1,n,n,n);
    }
    private static void Illuminate(Model3DGroup model,LightingSettings l,bool lit,HashSet<Material> interior)
    {
        if(lit)
        {
        model.Children.Add(new AmbientLight(LightColor(l.Ambient)));
        double a=l.Azimuth*Math.PI/180,e=l.Elevation*Math.PI/180;
        var key=new Vector3D(-Math.Sin(a)*Math.Cos(e),-Math.Sin(e),-Math.Cos(a)*Math.Cos(e));
        model.Children.Add(new DirectionalLight(LightColor(l.Intensity/1.5),key));
        model.Children.Add(new DirectionalLight(LightColor(l.Fill),new Vector3D(-key.X,-.35,-.80)));
        model.Children.Add(new DirectionalLight(LightColor(l.Rim),new Vector3D(.45,-.6,.85)));
        }
        var cache=new Dictionary<Material,Material>();
        Material Convert(Material m)
        {
            if(cache.TryGetValue(m,out var finished))return finished;
            int index=interior.Contains(m)?l.InteriorFinish:
                m is DiffuseMaterial dm&&dm.Brush is DrawingBrush?l.ArtworkFinish:l.ShellFinish;
            if(index==InheritFinish)index=l.ShellFinish;
            finished=Finished(m,Finishes[index],l,lit);cache[m]=finished;return finished;
        }
        void Visit(Model3DGroup group)
        {
            foreach(var child in group.Children)
                if(child is Model3DGroup nested)Visit(nested);
                else if(child is GeometryModel3D geo)
                {
                    if(geo.Material!=null)geo.Material=Convert(geo.Material);
                    if(geo.BackMaterial!=null)geo.BackMaterial=Convert(geo.BackMaterial);
                }
        }
        Visit(model);
    }
    private void Scene(Viewport3D view, string orientation, bool? lightingOverride=null)
    {
        double w=_width.Value,h=_height.Value,d=_depth.Value;
        double body=h*(1-_lid.Value);
        double rearRise=Math.Min(h*.12,h*_lid.Value*.35);
        double rear=body+rearRise;
        const double gap=.006;
        var materials=Faces.ToDictionary(n=>n,n=>SurfaceMaterial(Surface(n)));
        // Only the lid's inside panel carries the Interior artwork. Narrow
        // rims, collar segments and inner walls use its base color, not
        // independent copies of the artwork.
        var inside=Tone(_faces["Interior"].Color,.61);
        var rim=Tone(_faces["Interior"].Color,1.22);
        var collar=Tone(_faces["Interior"].Color,1.02);
        Material[] Tones(string[] names,double factor)=>names.Select(n=>Tone(_faces[n].Color,factor)).ToArray();
        var bodyNames=new[]{"Front","Back","Left","Right"};
        var lidNames=new[]{"Lid front","Lid back","Lid left","Lid right"};
        var model=new Model3DGroup();
        var lighting=CaptureLighting();
        bool lit=lightingOverride??lighting.Enabled;
        if(!lit)model.Children.Add(new AmbientLight(Colors.White));
        Shell(model,w,d,0,body,body,rear,bodyNames.Select(n=>materials[n]).ToArray(),
            Tones(bodyNames,.94),Tones(bodyNames,1.25),Tones(bodyNames,.64),
            materials["Bottom"],inside,materials["Interior"],rim,false,_moldings.IsChecked==true);
        Collar(model,w,d,body,rear,h,collar,inside,rim);
        var top=new Model3DGroup();
        Shell(top,w,d,body+gap,h+gap,body+gap,rear+gap,lidNames.Select(n=>materials[n]).ToArray(),
            Tones(lidNames,.94),Tones(lidNames,1.25),Tones(lidNames,.64),
            materials["Top"],inside,materials["Interior"],rim,true,_moldings.IsChecked==true);
        if(orientation=="Open")
            top.Transform=new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(1,0,0),-_angle.Value),
                0,rear+gap,-d/2);
        model.Children.Add(top);
        Illuminate(model,lighting,lit,new HashSet<Material>{inside,rim,collar,materials["Interior"]});
        AddLidRelief(top,w,d,body+gap,h+gap,lighting,lit);
        // Reference Normal and Open show the left face; Reverse shows the right.
        double yaw=_yaw.Value*(orientation=="Open"?23.0/26.0:1)*Math.PI/180*(orientation=="Reverse"?1:-1);
        double pitch=Math.Min(60,_pitch.Value+(orientation=="Open"?7:0))*Math.PI/180;
        double radius=10,targetY=h*(orientation=="Open"?.72:.50);
        var target=P(0,targetY,0);
        var offset=new Vector3D(radius*Math.Sin(yaw)*Math.Cos(pitch),radius*Math.Sin(pitch),
            radius*Math.Cos(yaw)*Math.Cos(pitch));
        // Fit the actual projected geometry (including the opened lid), with a
        // small margin. Preview and PNG export use exactly the same camera.
        var forward=-offset; forward.Normalize();
        var right=Vector3D.CrossProduct(forward,new Vector3D(0,1,0)); right.Normalize();
        var up=Vector3D.CrossProduct(right,forward); up.Normalize();
        var points=new List<Point3D>();
        void Collect(Model3DGroup group,Transform3D? parent)
        {
            var transforms=new Transform3DGroup();
            if(group.Transform!=null)transforms.Children.Add(group.Transform);
            if(parent!=null)transforms.Children.Add(parent);
            foreach(var child in group.Children)
            {
                if(child is Model3DGroup nested)Collect(nested,transforms);
                else if(child is GeometryModel3D geo && geo.Geometry is MeshGeometry3D mesh)
                    foreach(var p in mesh.Positions)points.Add(transforms.Transform(geo.Transform.Transform(p)));
            }
        }
        Collect(model,null);
        var origin=P(0,0,0);
        double minX=points.Min(p=>Vector3D.DotProduct(p-origin,right)),maxX=points.Max(p=>Vector3D.DotProduct(p-origin,right));
        double minY=points.Min(p=>Vector3D.DotProduct(p-origin,up)),maxY=points.Max(p=>Vector3D.DotProduct(p-origin,up));
        target=origin+right*((minX+maxX)/2)+up*((minY+maxY)/2);
        double span=Math.Max(maxX-minX,maxY-minY)*(orientation=="Open"?1.055:1.015)/_framing.Value;
        view.Camera=new OrthographicCamera(target+offset,-offset,new Vector3D(0,1,0),span);
        view.Children.Clear();view.Children.Add(new ModelVisual3D{Content=model});
    }
    private void QueuePreview()
    {
        if(_loading)return;
        if(_autosaveActive)_needsAutosave=true;
        if(!_previewTimer.IsEnabled)_previewTimer.Start();
    }
    private void Refresh()
    {
        _previewTimer.Stop();
        if (_loading || _face.SelectedIndex < 0) return;
        if(_autosaveActive)_needsAutosave=true;
        try
        {
            Scene(_preview, _view.SelectedItem as string ?? "Normal");
            _texture.Source = RasterSurface((string)_face.SelectedItem, 384);
            UpdateBaseColorSwatch(Current.Color);
            UpdateDominantPalette(IsLinkedFront((string)_face.SelectedItem)?_sharedFrontImage:Current.Image);
        }
        catch (Exception ex) { _status.Text = "Preview: " + ex.Message; }
    }
    private BitmapSource RasterSurface(string name, int maxSide)
    {
        var drawing = Surface(name); var bounds = drawing.Bounds;
        double scale = maxSide / Math.Max(bounds.Width, bounds.Height);
        int width = Math.Max(1,(int)Math.Ceiling(bounds.Width*scale));
        int height = Math.Max(1,(int)Math.Ceiling(bounds.Height*scale));
        var visual = new DrawingVisual();
        using(var dc = visual.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(scale,scale));
            dc.DrawDrawing(drawing); dc.Pop();
        }
        var bmp = new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        bmp.Render(visual); bmp.Freeze(); return bmp;
    }
    private BitmapSource Render(string orientation, int size, bool? lightingOverride=null)
    {
        var viewport = new Viewport3D { Width = size, Height = size, ClipToBounds = true };
        Scene(viewport, orientation, lightingOverride);
        viewport.Measure(new Size(size,size)); viewport.Arrange(new Rect(0,0,size,size)); viewport.UpdateLayout();
        var bitmap = new RenderTargetBitmap(size,size,96,96,PixelFormats.Pbgra32);
        bitmap.Render(viewport);
        // A completely transparent or opaque-background frame must never be reported as success.
        int stride = size*4; var row = new byte[stride];
        bool hasClear = false, hasArt = false;
        for(int y=0;y<size;y++)
        {
            bitmap.CopyPixels(new Int32Rect(0,y,size,1),row,stride,0);
            for(int x=3;x<stride;x+=4) { hasClear |= row[x]==0; hasArt |= row[x]>0; }
            if(hasClear && hasArt) break;
        }
        if(!hasClear || !hasArt) throw new InvalidOperationException("Render failed alpha/empty-frame check. Try a different framing or graphics configuration.");
        bitmap.Freeze(); return bitmap;
    }

    internal static void VerifyRendering(Window owner)
    {
        VerifyDominantColors();
        var studio = new DeckCaseStudioWindow(owner, null);
        try
        {
            studio.VerifySharedFront();
            studio._faces["Front"].Text = "FRONT";
            studio._faces["Left"].Text = "LEFT";
            studio._faces["Lid front"].Text = "LID";
            studio._faces["Interior"].Text = "INTERIOR";
            // Guard against returning to per-polygon relative brush mapping.
            if (SurfaceMaterial(studio.Surface("Left")) is not DiffuseMaterial material ||
                material.Brush is not DrawingBrush brush ||
                brush.ViewportUnits != BrushMappingMode.Absolute ||
                brush.Viewport != new Rect(0,0,1,1) || brush.TileMode != TileMode.None)
                throw new InvalidDataException("Deck case texture must use absolute, non-repeating UV mapping.");
            // Each material with a DrawingBrush belongs to a single polygon,
            // including the artwork on the inside of the lid.
            studio._loading=true;studio.ApplyRelief(DefaultRelief() with { Enabled=false });studio._loading=false;
            var testView=new Viewport3D();
            studio.Scene(testView,"Open",false);
            var textured=new List<GeometryModel3D>();
            void CollectTextured(Model3DGroup group)
            {
                foreach(var child in group.Children)
                    if(child is Model3DGroup nested)CollectTextured(nested);
                    else if(child is GeometryModel3D geo && geo.Material is DiffuseMaterial dm && dm.Brush is DrawingBrush)
                        textured.Add(geo);
            }
            CollectTextured((Model3DGroup)((ModelVisual3D)testView.Children[0]).Content);
            if(textured.Count!=Faces.Length || textured.GroupBy(g=>g.Material).Any(g=>g.Count()!=1))
                throw new InvalidDataException("Expected exactly one artwork mesh per surface.");
            if(textured.All(g=>g.Geometry is not MeshGeometry3D mesh || mesh.Positions.Count<=ArcLength*4))
                throw new InvalidDataException("Interior artwork must cover the lid panel and walls in one atlas.");
            var normal = studio.Render("Normal", 256,false);
            var reverse = studio.Render("Reverse", 256,false);
            var open = studio.Render("Open", 256,false);
            var a = new byte[256*256*4]; var b = new byte[a.Length]; var c = new byte[a.Length];
            normal.CopyPixels(a,1024,0); reverse.CopyPixels(b,1024,0); open.CopyPixels(c,1024,0);
            studio.VerifyRelief(a);
            if(a.SequenceEqual(b)||a.SequenceEqual(c)||b.SequenceEqual(c))
                throw new InvalidDataException("Deck case views are not distinct.");
            // Compare solid-alpha bounding boxes at native preview size.
            // Allow rounding and rasterization variation, but catch major
            // silhouette regressions such as the old narrow upright case.
            static double Aspect(byte[] pixels)
            {
                int minX=256,minY=256,maxX=-1,maxY=-1;
                for(int y=0;y<256;y++)for(int x=0;x<256;x++)
                    if(pixels[(y*256+x)*4+3]>127)
                    { minX=Math.Min(minX,x);minY=Math.Min(minY,y);maxX=Math.Max(maxX,x);maxY=Math.Max(maxY,y); }
                if(maxX<minX||maxY<minY)throw new InvalidDataException("Missing solid case silhouette.");
                return (maxX-minX+1.0)/(maxY-minY+1.0);
            }
            if(Math.Abs(Aspect(a)-417.0/510)>.075||Math.Abs(Aspect(b)-416.0/508)>.075||
                Math.Abs(Aspect(c)-328.0/484)>.085)
                throw new InvalidDataException("Deck case proportions outside reference tolerance.");
            studio._loading=true;
            studio._moldings.IsChecked=false;
            studio._loading=false;
            var before=studio.CaptureLighting();
            studio.ResetGeometry();
            if(studio._moldings.IsChecked!=false||studio.CaptureLighting()!=before||studio._faces["Front"].Text!="FRONT")
                throw new InvalidDataException("Reference proportions changed customization.");
            studio._loading=true;studio._moldings.IsChecked=true;studio._loading=false;
            foreach(var finish in Finishes.Where(x=>x!=Finishes[NormalFinish]))
                if(Finished(material,finish,DefaultLighting() with { Grain=.4 }) is not MaterialGroup group||group.Children.Count<2)
                    throw new InvalidDataException("Invalid studio finish.");
            if(!ReferenceEquals(Finished(material,Finishes[NormalFinish],DefaultLighting(),false),material))
                throw new InvalidDataException("Normal material changed source artwork.");
            studio._loading=true;
            studio.ApplyLighting(DefaultLighting() with { Enabled=false,InteriorFinish=12,Grain=.85 });
            studio._loading=false;
            var lined=studio.Render("Open",256,false);
            var linedBytes=new byte[c.Length];lined.CopyPixels(linedBytes,1024,0);
            if(c.SequenceEqual(linedBytes))throw new InvalidDataException("Interior lining did not affect unlit render.");
            var closed=studio.Render("Normal",256,false);
            var closedBytes=new byte[a.Length];closed.CopyPixels(closedBytes,1024,0);
            // Exterior stays unchanged when only the lining is selected (the
            // visible seam can include interior material, so compare a center pixel).
            int mid=(128*256+128)*4;
            if(!a.Skip(mid).Take(4).SequenceEqual(closedBytes.Skip(mid).Take(4)))
                throw new InvalidDataException("Interior material changed exterior panel.");
            studio._loading=true;
            studio.ApplyLighting(DefaultLighting() with { Enabled=true, ShellFinish=3,ArtworkFinish=2, Grain=.25 });
            studio._loading=false;
            var lit=studio.Render("Normal",256,true);
            var litBytes=new byte[a.Length];lit.CopyPixels(litBytes,1024,0);
            if(a.SequenceEqual(litBytes))throw new InvalidDataException("Lighting does not change the rendered image.");
        }
        finally { studio.Close(); }
    }

    private static void Png(BitmapSource bitmap, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); encoder.Save(output);
    }
    private static string LocalFolder(string group,string category)
    {
        string path=Path.Combine(AppContext.BaseDirectory,group,category);
        Directory.CreateDirectory(path);
        return path;
    }
    private string? ChooseProjectFolder(string title)
    {
        var dialog = new OpenFolderDialog { Title=title, Multiselect=false, InitialDirectory=LocalFolder("projects","deck-cases") };
        return dialog.ShowDialog(this)==true ? dialog.FolderName : null;
    }
    private static string NewPath(string parent, string name)
    {
        string path=Path.Combine(parent,name);
        for(int i=2;Directory.Exists(path)||File.Exists(path);i++) path=Path.Combine(parent,name+"_"+i);
        return path;
    }
    // Export into an isolated staging folder. Existing exports and game files are untouched.
    private void WriteFolder(string parent,string name,Action<string> write)
    {
        string final=NewPath(parent,name), stage=Path.Combine(parent,".deckstudio-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        try { write(stage); Directory.Move(stage,final); _status.Text="Saved: "+final; }
        finally { if(Directory.Exists(stage)) Directory.Delete(stage,true); }
    }
    private void Export(bool native)
    {
        var parent=LocalFolder("exports", "deck-cases");
        if(native && _plan is null)throw new InvalidOperationException("Select a complete native case first.");
        int size=(int)(_resolution.SelectedItem??1024);
        WriteFolder(parent,native?"CardCase_Studio_"+_plan!.Id:"DeckCase_PNGs",stage=>
        {
            if(!native)
            {
                foreach(string v in new[]{"Normal","Reverse","Open"}) Png(Render(v,size),Path.Combine(stage,v+".png"));
            }
            else
            {
                // Sizes and names come exclusively from the selected live catalog plan.
                foreach(var file in _plan!.Files)
                {
                    string path=Path.Combine(stage,file.RelativePath);
                    Png(Render(file.Orientation,file.Width,_lighting.IsChecked==true&&_nativeLit.IsChecked==true),path);
                    CardCaseImportService.ValidatePng(file,path);
                }
                File.WriteAllText(Path.Combine(stage,"cardcase_info.json"),JsonSerializer.Serialize(
                    new{formatVersion=1,name=_plan.Name,id=_plan.Id,files=_plan.Files},
                    new JsonSerializerOptions{WriteIndented=true,PropertyNamingPolicy=JsonNamingPolicy.CamelCase}));
                File.WriteAllText(Path.Combine(stage,"README.txt"),CardCaseExtractionService.BuildReadme(_plan)+
                    "\nGenerated in Deck Case Studio. Small/Medium currently share camera framing; verify each native slot against the game before replacing.");
                CardCaseImportService.Validate(_plan,stage);
            }
        });
    }
    private void ExportFaces()
    {
        var parent=LocalFolder("exports", "deck-cases");
        int size=(int)(_resolution.SelectedItem??1024);
        WriteFolder(parent,"DeckCase_Surfaces",stage=>
        {
            foreach(string name in Faces) Png(RasterSurface(name,size),Path.Combine(stage,name.Replace(' ','_')+".png"));
        });
    }
    private string RecoveryRoot()
    {
        string root=Path.Combine(LocalFolder("projects","deck-cases"),"recovery");
        Directory.CreateDirectory(root);
        return root;
    }
    private string RecoverySession()=>Path.Combine(RecoveryRoot(),_recoverySession);
    private static string[] ProjectFiles=>Faces.Select(n=>n.Replace(' ','_')+".png").Append(SharedFrontFile).Append("deckcase_project.json").ToArray();

    private void WriteProject(string stage)
    {
        foreach(string name in Faces)
            if(_faces[name].Image is { } img) Png(img,Path.Combine(stage,name.Replace(' ','_')+".png"));
        if(_sharedFrontImage is { } shared) Png(shared,Path.Combine(stage,SharedFrontFile));
        var state=new StudioSettings(6,_width.Value,_height.Value,_depth.Value,_lid.Value,_yaw.Value,_pitch.Value,
            _angle.Value,_framing.Value,Faces.Select(n=>{var f=_faces[n];return new FaceSettings(n,f.Color,f.Text,f.Fit,
                f.Zoom,f.X,f.Y,f.TextSize,f.TextY,f.Image!=null);}).ToArray(),_moldings.IsChecked==true,CaptureLighting(),CaptureRelief(),CaptureSharedFront());
        File.WriteAllText(Path.Combine(stage,"deckcase_project.json"),JsonSerializer.Serialize(state,
            new JsonSerializerOptions{WriteIndented=true}));
    }
    private bool TryAutosave()
    {
        if(!_needsAutosave||!_autosaveActive)return true;
        try
        {
            RecoverySnapshots.Save(RecoverySession(),ProjectFiles,WriteProject);
            _needsAutosave=false;
            _status.Text="Recovery copy saved / Recuperacion guardada: "+DateTime.Now.ToString("T");
            return true;
        }
        catch(Exception ex){_status.Text="Recovery save failed: "+ex.Message;return false;}
    }
    private void SaveProject()
    {
        var parent=LocalFolder("projects","deck-cases");
        WriteFolder(parent,"DeckCase_Project",WriteProject);
        _needsAutosave=false;
        // Only this session's generated copies can be removed after a successful manual save.
        try{RecoverySnapshots.Prune(RecoverySession(),ProjectFiles,0);}catch(IOException){}catch(UnauthorizedAccessException){}
    }
    private void RecoverProject()
    {
        var dialog=new OpenFolderDialog{Title="Select a recovery snapshot folder (contains deckcase_project.json)",Multiselect=false,InitialDirectory=RecoveryRoot()};
        if(dialog.ShowDialog(this)==true)LoadProjectFolder(dialog.FolderName);
    }
    private static double Bounded(double n,Slider slider)
    {
        if(!double.IsFinite(n)||n<slider.Minimum||n>slider.Maximum)throw new InvalidDataException("Invalid project slider value.");
        return n;
    }
    private void OpenProject()
    {
        var parent=ChooseProjectFolder("Choose the saved DeckCase_Project folder"); if(parent is null)return;
        LoadProjectFolder(parent);
    }
    private void LoadProjectFolder(string parent)
    {
        if(!TryAutosave())throw new IOException("Save current project before opening another.");
        string path=Path.Combine(parent,"deckcase_project.json");
        if(new FileInfo(path).Length>64*1024)throw new InvalidDataException("Project metadata exceeds 64 KiB.");
        var s=JsonSerializer.Deserialize<StudioSettings>(File.ReadAllText(path));
        if(s is null||s.Version is not (1 or 2 or 3 or 4 or 5 or 6)||s.Faces is null||s.Faces.Length!=Faces.Length)throw new InvalidDataException("Unsupported project.");
        var staged=new Dictionary<string,Face>();
        foreach(string n in Faces)
        {
            var item=s.Faces.Single(f=>f.Name==n);
            if(item.Color is null||!ValidColor(item.Color)||item.Text is null||item.Text.Length>200||item.Fit is <0 or >2)
                throw new InvalidDataException("Invalid surface settings.");
            staged[n]=new Face{Color=item.Color,Text=item.Text,Fit=item.Fit,Zoom=Bounded(item.Zoom,_zoom),
                X=Bounded(item.X,_x),Y=Bounded(item.Y,_y),TextSize=Bounded(item.TextSize,_textSize),
                TextY=Bounded(item.TextY,_textY),Image=item.HasImage?ReadImage(Path.Combine(parent,n.Replace(' ','_')+".png")):null};
            CheckImageBudget(staged.Values.Select(f=>f.Image));
        }
        CheckImageBudget(staged.Values.Select(f=>f.Image));
        var pairs=new (Slider Slider,double Value)[]{(_width,s.Width),(_height,s.Height),(_depth,s.Depth),
            (_lid,s.LidFraction),(_yaw,s.Yaw),(_pitch,s.Pitch),(_angle,s.OpenAngle),(_framing,s.Framing)};
        foreach(var p in pairs)Bounded(p.Value,p.Slider);
        var lighting=s.Lighting??DefaultLighting();
        if(s.Version<4&& !lighting.Enabled)
            lighting=lighting with { ShellFinish=NormalFinish,ArtworkFinish=InheritFinish,InteriorFinish=NormalFinish };
        ValidateLighting(lighting);
        // Preserve legacy custom text; only migrate the exact factory overlay.
        var relief=s.Relief??(DefaultRelief() with { Enabled=false });
        var legacy=staged["Lid front"];
        if(s.Version<5&&legacy.Text=="DUELIST\nCARD CASE"&&Math.Abs(legacy.TextSize-.28)<.0001&&Math.Abs(legacy.TextY-.5)<.0001)
        { legacy.Text=""; relief=DefaultRelief(); }
        ValidateRelief(relief);
        var sharedSettings=s.SharedFront??DefaultSharedFront();
        ValidateSharedFront(sharedSettings);
        var sharedImage=sharedSettings.HasImage?ReadImage(Path.Combine(parent,SharedFrontFile)):null;
        CheckImageBudget(staged.Values.Select(f=>f.Image).Append(sharedImage));
        _loading=true;
        try
        {
            foreach(var f in staged)_faces[f.Key]=f.Value;
            foreach(var p in pairs)p.Slider.Value=p.Value;
            _moldings.IsChecked=s.Moldings;
            ApplyLighting(lighting);
            ApplyRelief(relief);
            ApplySharedFront(sharedSettings,sharedImage);
        }
        finally{_loading=false;}
        SyncFace(); _recoverySession=Guid.NewGuid().ToString("N");_needsAutosave=false; _status.Text="Loaded project: "+parent;
    }
}
