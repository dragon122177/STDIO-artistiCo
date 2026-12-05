using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using VCVH.Core.Services;

namespace VCVH.Desktop;

internal sealed class PersonalThemeWindow : Window
{
    public PersonalThemeLibrary Library {get;}
    public PersonalTheme? Result {get;private set;}
    private PersonalTheme _draft;
    private readonly IReadOnlyDictionary<string,string> _labels;
    private PersonalThemeVisuals _visuals=new();
    private readonly ComboBox _presets=new(){MinWidth=180};
    private readonly TextBox _name=new(){MinWidth=180};
    private readonly ListBox _buttons=new(){MinWidth=155};
    private readonly StackPanel _fields=new();
    private readonly TabControl _preview=new(){Height=180};
    private readonly ComboBox _section=new(){ItemsSource=new[]{"Button & artwork","Whole application & colors"},SelectedIndex=0};
    private readonly WrapPanel _paletteSwatches=new();
    private readonly Border _previewShell=new(){CornerRadius=new CornerRadius(9),BorderThickness=new Thickness(1),Padding=new Thickness(6),Margin=new Thickness(0,4,0,4)};
    private string? _lastChrome;
    private LivingIconPlayer? _livingPreview;
    private Point? _dragStart;
    private double _dragX,_dragY;
    private readonly TextBlock _message=new(){TextWrapping=TextWrapping.Wrap};
    private bool _building;
    private string _id="CardArtTab";

    public PersonalThemeWindow(Window owner,PersonalThemeLibrary library,IReadOnlyDictionary<string,string> labels)
    {
        Owner=owner;Title="Personal Theme Studio";
        var area=SystemParameters.WorkArea;
        Width=Math.Min(1050,area.Width*.94);Height=Math.Min(760,area.Height*.92);
        MinWidth=Math.Min(720,Width);MinHeight=Math.Min(450,Height);
        MaxWidth=area.Width;MaxHeight=area.Height;
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        SetResourceReference(BackgroundProperty,"BgBrush");SetResourceReference(ForegroundProperty,"TextBrush");
        Library=library;_labels=labels;_draft=library.Themes.FirstOrDefault(t=>t.Name==library.Active)?.Clone()??PersonalTheme.Create();
        var root=new DockPanel{Margin=new Thickness(14)};
        var top=new StackPanel();
        var mast=new Grid();mast.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});mast.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        var titleBlock=new StackPanel();var title=new TextBlock{Text="✦ Personal Theme Studio",FontSize=24,FontWeight=FontWeights.Bold,FontStyle=FontStyles.Italic};title.SetResourceReference(TextBlock.ForegroundProperty,"AccentBrush");titleBlock.Children.Add(title);
        titleBlock.Children.Add(new TextBlock{Text="Design your characters, frames and palette. Preview before applying.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,0)});mast.Children.Add(titleBlock);
        var ornament=new Image{Width=150,Height=34,Stretch=Stretch.Uniform,Margin=new Thickness(8,0,0,0),IsHitTestVisible=false};ornament.SetResourceReference(Image.SourceProperty,"StageHeaderArtwork");ornament.SetResourceReference(VisibilityProperty,"StageChromeVisibility");Grid.SetColumn(ornament,1);mast.Children.Add(ornament);
        var mastFrame=new Border{Child=mast,Padding=new Thickness(10),CornerRadius=new CornerRadius(9),BorderThickness=new Thickness(1),Margin=new Thickness(0,0,0,10)};mastFrame.SetResourceReference(Border.BackgroundProperty,"ThemeSurfaceBrush");mastFrame.SetResourceReference(Border.BorderBrushProperty,"ThemePanelOutlineBrush");top.Children.Add(mastFrame);
        var row=new WrapPanel{Margin=new Thickness(0,0,0,8)};
        row.Children.Add(_presets);row.Children.Add(Action("Load preset",LoadPreset));row.Children.Add(Action("Technical base",()=>{_draft=PersonalTheme.Create();_draft.Name="Technical";Rebuild();}));
        row.Children.Add(Action("Neon Idol base",()=>{_draft=PersonalTheme.NeonIdol();Rebuild();}));
        row.Children.Add(Action("Stage Pop base",()=>{_draft=PersonalTheme.StagePop();Rebuild();}));
        row.Children.Add(Action("Colors…",()=>{var dialog=new ThemePaletteWindow(this,_draft,Library);if(dialog.ShowDialog()==true)RebuildFields();}));
        row.Children.Add(Action("Delete preset",DeletePreset));row.Children.Add(Action("Save as / update",()=>{SavePreset();}));top.Children.Add(row);
        var nr=new WrapPanel{Margin=new Thickness(0,0,0,8)};nr.Children.Add(new TextBlock{Text="Theme name",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0)});nr.Children.Add(_name);top.Children.Add(nr);
        DockPanel.SetDock(top,Dock.Top);root.Children.Add(top);
        var bottom=new StackPanel();
        bottom.Children.Add(_message);
        var actions=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,8,0,0)};
        actions.Children.Add(Action("Apply classic",()=>{Library.Active=null;Result=null;DialogResult=true;}));
        actions.Children.Add(Action("Cancel",()=>DialogResult=false));
        actions.Children.Add(Action("Save & apply",()=>{if(SavePreset()){Library.Active=_draft.Name;Result=_draft.Clone();DialogResult=true;}}));
        bottom.Children.Add(actions);DockPanel.SetDock(bottom,Dock.Bottom);root.Children.Add(bottom);
        var main=new Grid();main.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(270)});main.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
        foreach(var id in PersonalTheme.ButtonIds)_buttons.Items.Add(new ListBoxItem{Content=_labels.GetValueOrDefault(id,id),Tag=id});
        _buttons.SelectionChanged+=(_,_)=>{if(_buttons.SelectedItem is ListBoxItem item){_id=(string)item.Tag;RebuildFields();}};
        var left=new DockPanel();
        var previewPane=new StackPanel{Margin=new Thickness(0,0,0,8)};
        previewPane.Children.Add(new TextBlock{Text="✦ LIVE BUTTON PREVIEW",FontSize=15,FontWeight=FontWeights.Bold,Margin=new Thickness(0,0,0,4)});
        _previewShell.Child=_preview;_previewShell.SetResourceReference(Border.BackgroundProperty,"ThemeSurfaceBrush");_previewShell.SetResourceReference(Border.BorderBrushProperty,"ThemePanelOutlineBrush");
        previewPane.Children.Add(_previewShell);previewPane.Children.Add(_paletteSwatches);
        DockPanel.SetDock(previewPane,Dock.Top);left.Children.Add(previewPane);left.Children.Add(_buttons);main.Children.Add(left);_buttons.SelectedIndex=0;
        var right=new DockPanel{Margin=new Thickness(12,0,0,0)};Grid.SetColumn(right,1);main.Children.Add(right);
        _section.SelectionChanged+=(_,_)=>RebuildFields();DockPanel.SetDock(_section,Dock.Top);right.Children.Add(_section);
        var scroll=new ScrollViewer{Content=_fields,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        right.Children.Add(scroll);root.Children.Add(main);Content=root;
        RefreshPresets();Rebuild();
    }
    private static Button Action(string text,Action action)
    {
        var b=new Button{Content=text,Margin=new Thickness(0,0,6,4)};b.Click+=(_,_)=>action();return b;
    }
    private void RefreshPresets(){_presets.ItemsSource=Library.Themes.Select(t=>t.Name).ToArray();_presets.SelectedItem=_draft.Name;}
    private void Rebuild(){_name.Text=_draft.Name;_visuals=new();RebuildFields();RefreshPresets();}
    private void LoadPreset()
    {
        if(_presets.SelectedItem is string name){_draft=Library.Themes.Single(t=>t.Name==name).Clone();Rebuild();}
    }
    private void DeletePreset()
    {
        if(_presets.SelectedItem is not string name)return;
        if(MessageBox.Show(this,"Delete saved preset '"+name+"'? Changes are committed only when you apply.","Theme presets",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
        Library.Themes.RemoveAll(t=>t.Name==name);if(Library.Active==name)Library.Active=null;RefreshPresets();
    }
    private bool SavePreset()
    {
        try
        {
            _draft.Name=_name.Text.Trim();_draft.Validate();
            var old=Library.Themes.FirstOrDefault(t=>t.Name.Equals(_draft.Name,StringComparison.OrdinalIgnoreCase));
            if(old is null&&Library.Themes.Count>=32)throw new InvalidDataException("Up to 32 saved themes.");
            if(old is not null){Library.Themes.Remove(old);if(Library.Active==old.Name)Library.Active=_draft.Name;}
            Library.Themes.Add(_draft.Clone());RefreshPresets();_message.Text="Preset prepared. Save & apply to persist the library.";return true;
        }
        catch(Exception ex){_message.Text=ex.Message;return false;}
    }
    private void RebuildFields()
    {
        _building=true;_fields.Children.Clear();var b=_draft.Buttons[_id];
        if(_section.SelectedIndex==0)
        {
        Section("Navigation button — "+_labels.GetValueOrDefault(_id,_id));
        var trim=new CheckBox{Content="Center visible PNG on import (trim transparent margins)",IsChecked=b.TrimIconOnImport,Margin=new Thickness(0,4,0,4)};
        trim.Checked+=(_,_)=>b.TrimIconOnImport=true;trim.Unchecked+=(_,_)=>b.TrimIconOnImport=false;_fields.Children.Add(trim);
        ImageField("Normal image",()=>b.Normal,v=>b.Normal=v,false,()=>b.TrimIconOnImport);
        ImageField("Hover image",()=>b.Hover,v=>b.Hover=v,false,()=>b.TrimIconOnImport);
        ImageField("Selected image",()=>b.Selected,v=>b.Selected=v,false,()=>b.TrimIconOnImport);
        Section("Living icons");
        SequenceField("Normal animation",()=>b.IdleFrames,v=>b.IdleFrames=v);
        SequenceField("Hover animation",()=>b.HoverFrames,v=>b.HoverFrames=v);
        Number("Normal FPS",b.IdleFps,4,10,v=>b.IdleFps=(int)v);Number("Hover FPS",b.HoverFps,4,15,v=>b.HoverFps=(int)v);
        var loop=new CheckBox{Content="Loop hover animation",IsChecked=b.HoverLoop};loop.Checked+=(_,_)=>{b.HoverLoop=true;Preview();};loop.Unchecked+=(_,_)=>{b.HoverLoop=false;Preview();};_fields.Children.Add(loop);
        var feedback=new CheckBox{Content="Light click feedback",IsChecked=b.ClickFeedback};feedback.Checked+=(_,_)=>{b.ClickFeedback=true;Preview();};feedback.Unchecked+=(_,_)=>{b.ClickFeedback=false;Preview();};_fields.Children.Add(feedback);
        _fields.Children.Add(new TextBlock{Text="2–24 zero-padded PNG frames, same canvas per state; use the same canvas for both sequences. Automatically reduced to 256 px.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,6)});
        var pop=new CheckBox{Content="3D Pop-Out Card Effect (automatic)",IsChecked=b.PopOut,Margin=new Thickness(0,6,0,6),ToolTip="Use a transparent PNG. Automatically lifts the character beyond the frame, reserves space, and enlarges it on hover."};
        pop.Checked+=(_,_)=>{b.PopOut=true;Preview();};pop.Unchecked+=(_,_)=>{b.PopOut=false;Preview();};
        _fields.Children.Add(pop);
        _fields.Children.Add(new TextBlock{Text="Pop-out needs a normal image. Transparent PNGs look best; existing size and position sliders still apply.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,6)});
        ImageField("Button background image",()=>b.Backdrop,v=>b.Backdrop=v,false);
        Choice("Decorative frame",PersonalTheme.FrameStyles,b.FrameStyle,v=>{b.FrameStyle=v;});
        var frames=new WrapPanel();foreach(string style in PersonalTheme.FrameStyles.Where(x=>x!="Inherit")){
            var choice=Action(style,()=>{b.FrameStyle=style;RebuildFields();});
            var tile=new StackPanel();var sample=new TabItem{Tag=_visuals.For(FrameSample(style),_id,""),Template=PersonalThemeVisuals.ButtonTemplate,IsHitTestVisible=false,Focusable=false};
            var view=new Viewbox{Width=72,Height=30,Stretch=Stretch.Uniform,Child=sample};tile.Children.Add(view);tile.Children.Add(new TextBlock{Text=style,FontSize=11,HorizontalAlignment=HorizontalAlignment.Center});choice.Content=tile;frames.Children.Add(choice);
        } _fields.Children.Add(frames);
        _fields.Children.Add(Action("Apply this frame to all buttons (keep images and sizes)",()=>{_draft.ApplyFrameStyle(b.FrameStyle);RebuildFields();}));
        Number("Button width",b.Width,72,320,v=>b.Width=v);Number("Button height",b.Height,32,200,v=>b.Height=v);
        Number("Image width",b.IconWidth,12,240,v=>b.IconWidth=v);Number("Image height",b.IconHeight,12,180,v=>b.IconHeight=v);
        Number("Image zoom (%)",b.IconZoom,40,150,v=>b.IconZoom=v);
        _fields.Children.Add(Action("Center image / reset zoom",()=>{b.OffsetX=b.OffsetY=0;b.IconZoom=100;RebuildFields();}));
        _fields.Children.Add(new TextBlock{Text="Drag the character button in the live preview to adjust its position.",TextWrapping=TextWrapping.Wrap});
        Number("Image horizontal position",b.OffsetX,-150,150,v=>b.OffsetX=v);Number("Image vertical position",b.OffsetY,-100,100,v=>b.OffsetY=v);
        Choice("Image fit",["Fit","Fill","Stretch"],b.Fit,v=>b.Fit=v);
        Choice("Text position",["Right","Below","Overlay","Hidden"],b.TextPosition,v=>b.TextPosition=v);
        var label=new TextBox{Text=b.Label??"",MaxLength=64};label.TextChanged+=(_,_)=>{b.Label=label.Text;Preview();};Field("Custom label (blank = original)",label);
        Number("Font size",b.FontSize,10,36,v=>b.FontSize=v);Number("Corner radius",b.Radius,0,40,v=>b.Radius=v);Number("Border thickness",b.BorderWidth,0,8,v=>b.BorderWidth=v);
        _fields.Children.Add(Action("Inherit all palette colors for this button",()=>{b.Background=b.Border=b.Foreground=null;RebuildFields();}));
        ColorField("Button color",b.Background,v=>b.Background=v,true);
        ColorField("Button border",b.Border,v=>b.Border=v,true);
        ColorField("Button text",b.Foreground,v=>b.Foreground=v,true);
        _fields.Children.Add(Action("Copy dimensions and frame to all buttons",()=>{foreach(var other in _draft.Buttons.Values){other.Width=b.Width;other.Height=b.Height;other.IconWidth=b.IconWidth;other.IconHeight=b.IconHeight;other.Radius=b.Radius;other.BorderWidth=b.BorderWidth;other.FrameStyle=b.FrameStyle;}Preview();}));
        _fields.Children.Add(Action("Inherit palette colors for ALL buttons",()=>{foreach(var item in _draft.Buttons.Values)item.Background=item.Border=item.Foreground=null;RebuildFields();}));
        _fields.Children.Add(Action("Reset this button",()=>{_draft.Buttons[_id]=new ThemeButton();RebuildFields();}));
        }
        else
        {
        Section("Whole application");
        var animation=new CheckBox{Content="Enable living icon animations",IsChecked=_draft.AnimateIcons,Margin=new Thickness(0,4,0,6)};animation.Checked+=(_,_)=>{_draft.AnimateIcons=true;Preview();};animation.Unchecked+=(_,_)=>{_draft.AnimateIcons=false;Preview();};_fields.Children.Add(animation);
        _fields.Children.Add(Action("Color Harmony & palette presets…",()=>{var dialog=new ThemePaletteWindow(this,_draft,Library);if(dialog.ShowDialog()==true)RebuildFields();}));
        _fields.Children.Add(new TextBlock{Text="Palette presets change only shared colors. Full themes also save characters, button geometry and artwork. Clear a button color to inherit the palette.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8)});
        var stage=new CheckBox{Content="Stage Pop decorations across the app",IsChecked=_draft.StageChrome,Margin=new Thickness(0,4,0,8)};
        stage.Checked+=(_,_)=>{_draft.StageChrome=true;Preview();};stage.Unchecked+=(_,_)=>{_draft.StageChrome=false;Preview();};_fields.Children.Add(stage);
        var chrome=new CheckBox{Content="Decorative Neon chrome",IsChecked=_draft.DecorativeChrome,Margin=new Thickness(0,4,0,8)};
        chrome.Checked+=(_,_)=>{_draft.DecorativeChrome=true;Preview();};chrome.Unchecked+=(_,_)=>{_draft.DecorativeChrome=false;Preview();};_fields.Children.Add(chrome);
        ImageField("Header character / banner image",()=>_draft.HeaderImage,v=>_draft.HeaderImage=v,true);
        Number("Header image width",_draft.HeaderArtWidth,80,400,v=>_draft.HeaderArtWidth=v);
        Number("Header image height",_draft.HeaderArtHeight,32,100,v=>_draft.HeaderArtHeight=v);
        Choice("Navigation",["Sidebar","Top tabs"],_draft.Sidebar?"Sidebar":"Top tabs",v=>_draft.Sidebar=v=="Sidebar");
        // Global colors are edited in the dedicated palette dialog.
        ImageField("Theme background image",()=>_draft.BackgroundImage,v=>{_draft.BackgroundImage=v;_draft.UseLegacyBackground=false;},true);
        var legacy=new CheckBox{Content="Use existing classic background",IsChecked=_draft.UseLegacyBackground,Margin=new Thickness(0,4,0,8)};
        legacy.Checked+=(_,_)=>_draft.UseLegacyBackground=true;legacy.Unchecked+=(_,_)=>_draft.UseLegacyBackground=false;_fields.Children.Add(legacy);
        Number("Background dim (%)",_draft.Dim*100,0,100,v=>_draft.Dim=v/100);
        }
        _building=false;Preview();
    }
    private PersonalTheme FrameSample(string style){var t=_draft.Clone();var b=t.Buttons[_id];b.Normal=b.Hover=b.Selected=b.Backdrop=null;b.IdleFrames.Clear();b.HoverFrames.Clear();b.PopOut=false;b.IconZoom=100;b.FrameStyle=style;b.Width=120;b.Height=42;b.IconWidth=24;b.IconHeight=24;b.Label=" ";b.TextPosition="Hidden";return t;}
    private void Section(string title)=>_fields.Children.Add(new TextBlock{Text=title,FontSize=17,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,12,0,6)});
    private void Field(string name,FrameworkElement control)
    {
        var row=new DockPanel{Margin=new Thickness(0,2,0,4)};
        var label=new TextBlock{Text=name,Width=145,VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap};
        DockPanel.SetDock(label,Dock.Left);row.Children.Add(label);row.Children.Add(control);_fields.Children.Add(row);
    }
    private void Number(string name,double value,double min,double max,Action<double> setter)
    {
        var row=new DockPanel();
        var read=new TextBlock{Text=value.ToString("0",CultureInfo.InvariantCulture),Width=42,VerticalAlignment=VerticalAlignment.Center};DockPanel.SetDock(read,Dock.Right);row.Children.Add(read);
        var slider=new Slider{Minimum=min,Maximum=max,Value=value,TickFrequency=1,IsSnapToTickEnabled=true};
        slider.ValueChanged+=(_,_)=>{setter(slider.Value);read.Text=slider.Value.ToString("0",CultureInfo.InvariantCulture);Preview();};
        row.Children.Add(slider);Field(name,row);
    }
    private void Choice(string name,string[] values,string value,Action<string> setter)
    {
        var combo=new ComboBox{ItemsSource=values,SelectedItem=value};combo.SelectionChanged+=(_,_)=>{if(combo.SelectedItem is string v){setter(v);Preview();}};Field(name,combo);
    }
    private void ImageField(string name,Func<string?> getter,Action<string?> setter,bool background,Func<bool>? trim=null)
    {
        var row=new DockPanel();var label=new TextBlock{Text=getter() is null?"Not set":"Custom PNG",VerticalAlignment=VerticalAlignment.Center};
        var choose=Action("Choose…",async ()=>{
            var dlg=new OpenFileDialog{Filter="Images|*.png;*.jpg;*.jpeg;*.bmp;*.webp",CheckFileExists=true};
            if(dlg.ShowDialog(this)!=true)return;
            try{IsEnabled=false;bool center=trim?.Invoke()==true;var asset=await Task.Run(()=>PersonalThemeVisuals.ImportImage(dlg.FileName,background,center));setter(asset);RebuildFields();}
            catch(Exception ex){_message.Text=ex.Message;}finally{IsEnabled=true;}
        });
        var clear=Action("Clear",()=>{setter(null);RebuildFields();});
        DockPanel.SetDock(choose,Dock.Right);DockPanel.SetDock(clear,Dock.Right);row.Children.Add(clear);row.Children.Add(choose);row.Children.Add(label);Field(name,row);
    }
    private void SequenceField(string name,Func<List<string>> get,Action<List<string>> set)
    {
        var row=new WrapPanel();row.Children.Add(new TextBlock{Text=$"{get().Count} frames",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,6,0)});
        row.Children.Add(Action("Choose PNGs…",async ()=>{
            var dlg=new OpenFileDialog{Filter="PNG frames|*.png",Multiselect=true,CheckFileExists=true};if(dlg.ShowDialog(this)!=true)return;
            try{IsEnabled=false;var result=await Task.Run(()=>PersonalThemeVisuals.ImportSequence(dlg.FileNames));set(result);RebuildFields();}
            catch(Exception ex){_message.Text=ex.Message;}finally{IsEnabled=true;}
        }));row.Children.Add(Action("Clear",()=>{set(new());RebuildFields();}));Field(name,row);
    }
    private void ColorField(string name,string? value,Action<string?> setter,bool optional)
    {
        var row=new DockPanel();var box=new TextBox{Text=value??"",MaxLength=7,MinWidth=90};
        var swatch=new Border{Width=30,Height=24,Margin=new Thickness(4),Background=PersonalTheme.ValidColor(value)?PersonalThemeVisuals.BrushOf(value!):Brushes.Transparent};
        var pick=Action("Pick…",()=>{
            var initial=PersonalTheme.ValidColor(box.Text)?(Color)ColorConverter.ConvertFromString(box.Text):Colors.White;
            var dialog=new Window{Owner=this,Title="Choose color",Width=360,Height=270,WindowStartupLocation=WindowStartupLocation.CenterOwner,ResizeMode=ResizeMode.NoResize};
            var panel=new StackPanel{Margin=new Thickness(12)};var sample=new Border{Height=45,Background=new SolidColorBrush(initial)};panel.Children.Add(sample);
            var channels=new[]{new Slider{Minimum=0,Maximum=255,Value=initial.R},new Slider{Minimum=0,Maximum=255,Value=initial.G},new Slider{Minimum=0,Maximum=255,Value=initial.B}};
            Color Current()=>Color.FromRgb((byte)channels[0].Value,(byte)channels[1].Value,(byte)channels[2].Value);
            for(int i=0;i<3;i++){panel.Children.Add(new TextBlock{Text=new[]{"Red","Green","Blue"}[i]});panel.Children.Add(channels[i]);channels[i].ValueChanged+=(_,_)=>sample.Background=new SolidColorBrush(Current());}
            panel.Children.Add(Action("Use color",()=>{var v=Current();box.Text=$"#{v.R:X2}{v.G:X2}{v.B:X2}";dialog.DialogResult=true;}));dialog.Content=panel;dialog.ShowDialog();
        });
        DockPanel.SetDock(pick,Dock.Right);DockPanel.SetDock(swatch,Dock.Right);row.Children.Add(pick);row.Children.Add(swatch);row.Children.Add(box);
        box.TextChanged+=(_,_)=>{if(PersonalTheme.ValidColor(box.Text)){setter(box.Text);swatch.Background=PersonalThemeVisuals.BrushOf(box.Text);Preview();}else if(optional&&box.Text.Length==0){setter(null);swatch.Background=Brushes.Transparent;Preview();}};
        Field(name,row);
    }
    private void Preview()
    {
        if(_building)return;
        try
        {
            string signature=string.Join("|",_draft.Colors.OrderBy(k=>k.Key).Select(k=>k.Value))+"|"+_draft.StageChrome+"|"+_draft.DecorativeChrome;
            if(signature!=_lastChrome){
                foreach(var kv in _draft.Colors)Resources[kv.Key]=PersonalThemeVisuals.BrushOf(kv.Value);
                Resources["ThemeChromeVisibility"]=_draft.DecorativeChrome?Visibility.Visible:Visibility.Collapsed;
                Resources["ThemeControlRadius"]=new CornerRadius(_draft.DecorativeChrome?7:3);
                Resources["ThemePanelRadius"]=new CornerRadius(_draft.DecorativeChrome?10:4);
                StageArtwork.ApplyChrome(Resources,_draft);
                _paletteSwatches.Children.Clear();foreach(string key in new[]{"BgBrush","PanelBrush","AccentBrush","ControlBorderBrush","TextBrush"})_paletteSwatches.Children.Add(new Border{Width=36,Height=9,Margin=new Thickness(2,4,2,4),CornerRadius=new CornerRadius(2),Background=PersonalThemeVisuals.BrushOf(_draft.Colors[key])});
                _lastChrome=signature;
            }
            var visual=_visuals.For(_draft,_id,_labels.GetValueOrDefault(_id,_id));
            // Reuse the real tab template; selected state and hover are genuine WPF triggers.
            if(_preview.Items.Count==0)
            {
                _preview.Template=PersonalThemeVisuals.NavigationTemplate;
                _preview.Items.Add(new TabItem{Header="Preview",Template=PersonalThemeVisuals.ButtonTemplate,Content=new TextBlock{Text="Select the sample or hover over it.",Margin=new Thickness(8),TextWrapping=Wrap()}});
                _preview.Items.Add(new TabItem{Header="Other",Content=new TextBlock{Text="Hover to preview. Select the sample for active state.",Margin=new Thickness(8),TextWrapping=Wrap()}});
                _preview.SelectedIndex=1;
                var sample=(TabItem)_preview.Items[0];
                sample.PreviewMouseLeftButtonDown+=(_,e)=>{_dragStart=e.GetPosition(_preview);var b=_draft.Buttons[_id];_dragX=b.OffsetX;_dragY=b.OffsetY;sample.CaptureMouse();e.Handled=true;};
                sample.PreviewMouseMove+=(_,e)=>{if(_dragStart is Point start&&e.LeftButton==System.Windows.Input.MouseButtonState.Pressed){var delta=e.GetPosition(_preview)-start;var b=_draft.Buttons[_id];b.OffsetX=Math.Clamp(_dragX+delta.X,-150,150);b.OffsetY=Math.Clamp(_dragY+delta.Y,-100,100);Preview();}};
                sample.PreviewMouseLeftButtonUp+=(_,e)=>{if(_dragStart is null)return;_dragStart=null;sample.ReleaseMouseCapture();_preview.SelectedIndex=0;RebuildFields();e.Handled=true;};
                sample.LostMouseCapture+=(_,_)=>{_dragStart=null;};
                _livingPreview=new LivingIconPlayer(this,new[]{sample});
            }
            ((TabItem)_preview.Items[0]).Tag=visual;_livingPreview?.Refresh();
            _preview.Background=PersonalThemeVisuals.BrushOf(_draft.Colors["BgBrush"]);
            _preview.BorderBrush=PersonalThemeVisuals.BrushOf(_draft.Colors["ControlBorderBrush"]);
            _preview.Foreground=PersonalThemeVisuals.BrushOf(_draft.Colors["TextBrush"]);
        }
        catch(Exception ex){_message.Text=ex.Message;}
    }
    private static TextWrapping Wrap()=>TextWrapping.Wrap;
}
