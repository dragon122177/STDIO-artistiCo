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
internal sealed class DeckCaseStudioWindow : Window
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
        double LidFraction, double Yaw, double Pitch, double OpenAngle, double Framing, FaceSettings[] Faces);

    private readonly Dictionary<string, Face> _faces = Faces.ToDictionary(x => x, _ => new Face());
    private readonly CardCaseExtractionPlan? _plan;
    private readonly Viewport3D _preview = new() { ClipToBounds = true, Width = 600, Height = 600 };
    private readonly Image _texture = new() { Width = 200, Height = 140, Stretch = Stretch.Uniform };
    private readonly ComboBox _face = new(), _fit = new(), _view = new(), _resolution = new();
    private readonly TextBox _color = new(), _text = new();
    private readonly Slider _zoom = Slider(0.25, 3, 1), _x = Slider(-1, 1, 0), _y = Slider(-1, 1, 0),
        _textSize = Slider(.035, .35, .12), _textY = Slider(.05, .95, .5),
        _width = Slider(.8, 2, 1.25), _height = Slider(1, 2.5, 1.65), _depth = Slider(.35, 1.5, .68),
        _lid = Slider(.18, .45, .31), _yaw = Slider(0, 65, 27), _pitch = Slider(5, 45, 15),
        _angle = Slider(0, 160, 105), _framing = Slider(.65, 1.35, 1);
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap };
    private bool _loading = true;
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
        _faces["Front"].Color = "#612B86"; _faces["Lid front"].Color = "#612B86";
        _faces["Lid front"].Text = "DUELIST\nCARD CASE"; _faces["Lid front"].TextSize = .28;
        _faces["Interior"].Color = "#241A32";
        var root = new DockPanel { Margin = new Thickness(12) };
        var bottom = new StackPanel();
        var actions = new WrapPanel();
        AddButton(actions, "Export 3 PNGs…", () => Export(false));
        AddButton(actions, "Export surface PNGs…", ExportFaces);
        AddButton(actions, "Save project…", SaveProject);
        AddButton(actions, "Open project…", OpenProject);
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
        AddButton(imageActions, "Clear image", () => { Current.Image = null; Refresh(); });
        settings.Children.Add(imageActions);
        settings.Children.Add(_texture);
        Field(settings, "Base color (#RRGGBB)", _color);
        foreach (var f in new[] { "Fit", "Cover", "Stretch" }) _fit.Items.Add(f);
        Field(settings, "Image placement", _fit);
        Field(settings, "Zoom", _zoom); Field(settings, "Horizontal offset", _x); Field(settings, "Vertical offset", _y);
        _text.AcceptsReturn = true; _text.MinHeight = 44; _text.TextWrapping = TextWrapping.Wrap;
        _text.MaxLength = 200;
        Field(settings, "Text overlay / Texto", _text);
        Field(settings, "Text size", _textSize); Field(settings, "Text vertical position", _textY);
        settings.Children.Add(new Separator());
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
        header.Children.Add(new TextBlock { Text = "One shared model. Flat unlit artwork. Transparent PNG export.\n" +
            "Angles and framing are adjustable; native sprite alignment is not yet game-calibrated.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
        DockPanel.SetDock(header, Dock.Top); right.Children.Add(header);
        right.Children.Add(new Border { Background = new SolidColorBrush(Color.FromRgb(104, 104, 111)),
            Child = new Viewbox { Child = _preview, Stretch = Stretch.Uniform }, Padding = new Thickness(8) });
        root.Children.Add(panel); Content = root;
        _face.SelectionChanged += (_, _) => SyncFace();
        _fit.SelectionChanged += (_, _) => EditFace();
        _view.SelectionChanged += (_, _) => Refresh();
        _color.TextChanged += (_, _) => EditFace();
        _text.TextChanged += (_, _) => EditFace();
        foreach (var slider in new[] { _zoom, _x, _y, _textSize, _textY })
            slider.ValueChanged += (_, _) => EditFace();
        foreach (var slider in new[] { _width, _height, _depth, _lid, _yaw, _pitch, _angle, _framing })
            slider.ValueChanged += (_, _) => Refresh();
        _face.SelectedIndex = 0;
        _loading = false; SyncFace();
        _status.Text = plan == null ? "Standalone mode. Select a complete case in Accessories to export a native set."
            : "Native target: " + plan.Name + " / " + plan.Id + " · export only; nothing is installed.";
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
        _loading = false; Refresh();
    }
    private static bool ValidColor(string value) => value.Length == 7 && value[0] == '#' &&
        value.Skip(1).All(Uri.IsHexDigit);
    private void EditFace()
    {
        if (_loading || _face.SelectedIndex < 0) return;
        var f = Current;
        if (ValidColor(_color.Text)) f.Color = _color.Text;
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
        CheckImageBudget(_faces.Values.Where(f => !ReferenceEquals(f, Current)).Select(f => f.Image).Append(image));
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
            if (f.Image is { } img)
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
    private static GeometryModel3D Quad(Material material, Point3D a, Point3D b, Point3D c, Point3D d)
    {
        var mesh = new MeshGeometry3D
        {
            Positions = new Point3DCollection { a, b, c, d },
            TextureCoordinates = new PointCollection { new(0, 1), new(1, 1), new(1, 0), new(0, 0) },
            TriangleIndices = new Int32Collection { 0, 1, 2, 0, 2, 3 }
        };
        mesh.Freeze();
        return new GeometryModel3D(mesh, material);
    }
    private static Point3D P(double x, double y, double z) => new(x, y, z);
    // x is screen-right when viewed from +Z; each outer face has outward winding.
    private static void Shell(Model3DGroup model, double w, double d, double lo, double hi,
        Material front, Material back, Material left, Material right, Material cap,
        Material inside, bool lid, Material interiorCap)
    {
        double x = w / 2, z = d / 2, t = Math.Min(.045, Math.Min(w, d) / 10);
        double xi = x - t, zi = z - t;
        void Q(Material m, Point3D a, Point3D b, Point3D c, Point3D e) => model.Children.Add(Quad(m, a, b, c, e));
        // Exterior, texture orientation independent of camera.
        Q(front, P(-x,lo,z),P(x,lo,z),P(x,hi,z),P(-x,hi,z));
        Q(back, P(x,lo,-z),P(-x,lo,-z),P(-x,hi,-z),P(x,hi,-z));
        Q(left, P(-x,lo,-z),P(-x,lo,z),P(-x,hi,z),P(-x,hi,-z));
        Q(right, P(x,lo,z),P(x,lo,-z),P(x,hi,-z),P(x,hi,z));
        double open = lid ? lo : hi, inner = lid ? hi-t : lo+t;
        double outer = lid ? hi : lo;
        if (lid)
        {
            Q(cap,P(-x,outer,z),P(x,outer,z),P(x,outer,-z),P(-x,outer,-z));
            Q(interiorCap,P(-xi,inner,-zi),P(xi,inner,-zi),P(xi,inner,zi),P(-xi,inner,zi));
        }
        else
        {
            Q(cap,P(-x,outer,-z),P(x,outer,-z),P(x,outer,z),P(-x,outer,z));
            Q(inside,P(-xi,inner,zi),P(xi,inner,zi),P(xi,inner,-zi),P(-xi,inner,-zi));
        }
        double low = Math.Min(open, inner), high = Math.Max(open, inner);
        Q(inside,P(xi,low,zi),P(-xi,low,zi),P(-xi,high,zi),P(xi,high,zi));
        Q(inside,P(-xi,low,-zi),P(xi,low,-zi),P(xi,high,-zi),P(-xi,high,-zi));
        Q(inside,P(-xi,low,zi),P(-xi,low,-zi),P(-xi,high,-zi),P(-xi,high,zi));
        Q(inside,P(xi,low,-zi),P(xi,low,zi),P(xi,high,zi),P(xi,high,-zi));
        // Rim quads need to be visible from either side at the moving seam.
        void Rim(Point3D a,Point3D b,Point3D c,Point3D e)
        {
            var q = Quad(inside,a,b,c,e); q.BackMaterial = inside; model.Children.Add(q);
        }
        Rim(P(-x,open,z),P(x,open,z),P(xi,open,zi),P(-xi,open,zi));
        Rim(P(x,open,-z),P(-x,open,-z),P(-xi,open,-zi),P(xi,open,-zi));
        Rim(P(-x,open,-z),P(-x,open,z),P(-xi,open,zi),P(-xi,open,-zi));
        Rim(P(x,open,z),P(x,open,-z),P(xi,open,-zi),P(xi,open,zi));
    }

    private void Scene(Viewport3D view, string orientation)
    {
        double w = _width.Value, h = _height.Value, d = _depth.Value, body = h * (1 - _lid.Value);
        var materials = Faces.ToDictionary(n => n, n => Flat(new DrawingBrush(Surface(n)) { Stretch = Stretch.Fill }));
        var inside = Flat(new SolidColorBrush(Color.FromRgb(36, 27, 47)));
        var model = new Model3DGroup();
        model.Children.Add(new AmbientLight(Colors.White));
        Shell(model,w,d,0,body,materials["Front"],materials["Back"],materials["Left"],materials["Right"],
            materials["Bottom"],inside,false,materials["Interior"]);
        var top = new Model3DGroup();
        Shell(top,w,d,body+.008,h+.008,materials["Lid front"],materials["Lid back"],materials["Lid left"],
            materials["Lid right"],materials["Top"],inside,true,materials["Interior"]);
        if (orientation == "Open")
            top.Transform = new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(1,0,0), -_angle.Value),
                0,body+.008,-d/2);
        model.Children.Add(top);
        // Camera always faces the real front. Reverse changes the yaw, not the image.
        double yaw = _yaw.Value * Math.PI / 180 * (orientation == "Reverse" ? -1 : 1);
        double pitch = _pitch.Value * Math.PI / 180;
        double radius = 10, targetY = h * .60;
        var target = P(0,targetY,0);
        var offset = new Vector3D(radius*Math.Sin(yaw)*Math.Cos(pitch),radius*Math.Sin(pitch),
            radius*Math.Cos(yaw)*Math.Cos(pitch));
        double span = Math.Max(w+d*.55, h+d*.8)*1.45 / _framing.Value;
        view.Camera = new OrthographicCamera(target+offset,-offset,new Vector3D(0,1,0),span);
        view.Children.Clear(); view.Children.Add(new ModelVisual3D { Content = model });
    }
    private void Refresh()
    {
        if (_loading || _face.SelectedIndex < 0) return;
        try
        {
            Scene(_preview, _view.SelectedItem as string ?? "Normal");
            _texture.Source = RasterSurface((string)_face.SelectedItem, 384);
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
    private BitmapSource Render(string orientation, int size)
    {
        var viewport = new Viewport3D { Width = size, Height = size, ClipToBounds = true };
        Scene(viewport, orientation);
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
        var studio = new DeckCaseStudioWindow(owner, null);
        try
        {
            studio._faces["Front"].Text = "FRONT";
            var normal = studio.Render("Normal", 256);
            var reverse = studio.Render("Reverse", 256);
            var open = studio.Render("Open", 256);
            var a = new byte[256*256*4]; var b = new byte[a.Length]; var c = new byte[a.Length];
            normal.CopyPixels(a,1024,0); reverse.CopyPixels(b,1024,0); open.CopyPixels(c,1024,0);
            if(a.SequenceEqual(b)||a.SequenceEqual(c)||b.SequenceEqual(c))
                throw new InvalidDataException("Deck case views are not distinct.");
        }
        finally { studio.Close(); }
    }

    private static void Png(BitmapSource bitmap, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); encoder.Save(output);
    }
    private string? Parent(string title)
    {
        var dialog = new OpenFolderDialog { Title=title, Multiselect=false };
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
        var parent=Parent("Choose a folder for new PNGs");
        if(parent is null)return;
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
                    Png(Render(file.Orientation,file.Width),path);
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
        var parent=Parent("Choose a folder for surface artwork"); if(parent is null)return;
        int size=(int)(_resolution.SelectedItem??1024);
        WriteFolder(parent,"DeckCase_Surfaces",stage=>
        {
            foreach(string name in Faces) Png(RasterSurface(name,size),Path.Combine(stage,name.Replace(' ','_')+".png"));
        });
    }
    private void SaveProject()
    {
        var parent=Parent("Choose a folder for a new editable project"); if(parent is null)return;
        WriteFolder(parent,"DeckCase_Project",stage=>
        {
            foreach(string name in Faces)
                if(_faces[name].Image is { } img) Png(img,Path.Combine(stage,name.Replace(' ','_')+".png"));
            var state=new StudioSettings(1,_width.Value,_height.Value,_depth.Value,_lid.Value,_yaw.Value,_pitch.Value,
                _angle.Value,_framing.Value,Faces.Select(n=>{var f=_faces[n];return new FaceSettings(n,f.Color,f.Text,f.Fit,
                    f.Zoom,f.X,f.Y,f.TextSize,f.TextY,f.Image!=null);}).ToArray());
            File.WriteAllText(Path.Combine(stage,"deckcase_project.json"),JsonSerializer.Serialize(state,
                new JsonSerializerOptions{WriteIndented=true}));
        });
    }
    private static double Bounded(double n,Slider slider)
    {
        if(!double.IsFinite(n)||n<slider.Minimum||n>slider.Maximum)throw new InvalidDataException("Invalid project slider value.");
        return n;
    }
    private void OpenProject()
    {
        var parent=Parent("Choose the saved DeckCase_Project folder"); if(parent is null)return;
        string path=Path.Combine(parent,"deckcase_project.json");
        if(new FileInfo(path).Length>64*1024)throw new InvalidDataException("Project metadata exceeds 64 KiB.");
        var s=JsonSerializer.Deserialize<StudioSettings>(File.ReadAllText(path));
        if(s is null||s.Version!=1||s.Faces is null||s.Faces.Length!=Faces.Length)throw new InvalidDataException("Unsupported project.");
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
        _loading=true;
        try
        {
            foreach(var f in staged)_faces[f.Key]=f.Value;
            foreach(var p in pairs)p.Slider.Value=p.Value;
        }
        finally{_loading=false;}
        SyncFace(); _status.Text="Loaded project: "+parent;
    }
}
