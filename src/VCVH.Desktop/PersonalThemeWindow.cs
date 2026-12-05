using VCVH.Desktop.Localization;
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
    private readonly CheckBox _reinterpretImports=new(){VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(12,0,0,0)};
    private bool _syncImportDefault;
    private readonly ListBox _buttons=new(){MinWidth=155};
    private readonly StackPanel _fields=new();
    private readonly TabControl _preview=new(){Height=180};
    private readonly ComboBox _section=new(){ItemsSource=new[]{Loc.T("theme_ui.label_15"),Loc.T("theme_ui.label_16")},SelectedIndex=0};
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
        Owner=owner;Title=Loc.T("theme_ui.label_0");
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
        var titleBlock=new StackPanel();var title=new TextBlock{Text=Loc.T("theme_ui.label_1"),FontSize=24,FontWeight=FontWeights.Bold,FontStyle=FontStyles.Italic};title.SetResourceReference(TextBlock.ForegroundProperty,"AccentBrush");titleBlock.Children.Add(title);
        titleBlock.Children.Add(new TextBlock{Text=Loc.T("theme_ui.label_2"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,0)});mast.Children.Add(titleBlock);
        var ornament=new Image{Width=150,Height=34,Stretch=Stretch.Uniform,Margin=new Thickness(8,0,0,0),IsHitTestVisible=false};ornament.SetResourceReference(Image.SourceProperty,"StageHeaderArtwork");ornament.SetResourceReference(VisibilityProperty,"StageChromeVisibility");Grid.SetColumn(ornament,1);mast.Children.Add(ornament);
        var mastFrame=new Border{Child=mast,Padding=new Thickness(10),CornerRadius=new CornerRadius(9),BorderThickness=new Thickness(1),Margin=new Thickness(0,0,0,10)};mastFrame.SetResourceReference(Border.BackgroundProperty,"ThemeSurfaceBrush");mastFrame.SetResourceReference(Border.BorderBrushProperty,"ThemePanelOutlineBrush");top.Children.Add(mastFrame);
        var row=new WrapPanel{Margin=new Thickness(0,0,0,8)};
        row.Children.Add(_presets);row.Children.Add(Action(Loc.T("theme_ui.label_3"),LoadPreset));row.Children.Add(Action(Loc.T("theme_ui.label_4"),()=>{_draft=PersonalTheme.Create();_draft.Name="Technical";Rebuild();}));
        row.Children.Add(Action(Loc.T("theme_ui.label_5"),()=>{_draft=PersonalTheme.NeonIdol();Rebuild();}));
        row.Children.Add(Action(Loc.T("theme_ui.label_6"),()=>{_draft=PersonalTheme.StagePop();Rebuild();}));
        row.Children.Add(Action(Loc.T("theme_ui.label_7"),()=>{var dialog=new ThemePaletteWindow(this,_draft,Library);if(dialog.ShowDialog()==true)RebuildFields();}));
        row.Children.Add(Action(Loc.T("guide.open"),()=>new LivingIconGuideWindow(this).ShowDialog()));
        row.Children.Add(Action(Loc.T("theme_ui.label_8"),DeletePreset));row.Children.Add(Action(Loc.T("theme_ui.label_9"),()=>{SavePreset();}));top.Children.Add(row);
        var nr=new WrapPanel{Margin=new Thickness(0,0,0,8)};nr.Children.Add(new TextBlock{Text=Loc.T("theme_ui.label_10"),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0)});nr.Children.Add(_name);
        _reinterpretImports.Content=Loc.T("theme_reinterpret.default");_reinterpretImports.ToolTip=Loc.T("theme_reinterpret.help");
        _reinterpretImports.Checked+=(_,_)=>ChangeImportDefault(true);_reinterpretImports.Unchecked+=(_,_)=>ChangeImportDefault(false);nr.Children.Add(_reinterpretImports);top.Children.Add(nr);
        DockPanel.SetDock(top,Dock.Top);root.Children.Add(top);
        var bottom=new StackPanel();
        bottom.Children.Add(_message);
        var actions=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,8,0,0)};
        actions.Children.Add(Action(Loc.T("theme_reinterpret.all_save"),()=>ReinterpretAllAndSave()));
        actions.Children.Add(Action(Loc.T("theme_ui.label_11"),()=>{Library.Active=null;Result=null;DialogResult=true;}));
        actions.Children.Add(Action(Loc.T("theme_ui.label_12"),()=>DialogResult=false));
        actions.Children.Add(Action(Loc.T("theme_ui.label_13"),()=>{if(SavePreset()){Library.Active=_draft.Name;Result=_draft.Clone();DialogResult=true;}}));
        bottom.Children.Add(actions);DockPanel.SetDock(bottom,Dock.Bottom);root.Children.Add(bottom);
        var main=new Grid();main.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(270)});main.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
        foreach(var id in PersonalTheme.ButtonIds)_buttons.Items.Add(new ListBoxItem{Content=_labels.GetValueOrDefault(id,id),Tag=id});
        _buttons.SelectionChanged+=(_,_)=>{if(_buttons.SelectedItem is ListBoxItem item){_id=(string)item.Tag;RebuildFields();}};
        var left=new DockPanel();
        var previewPane=new StackPanel{Margin=new Thickness(0,0,0,8)};
        previewPane.Children.Add(new TextBlock{Text=Loc.T("theme_ui.label_14"),FontSize=15,FontWeight=FontWeights.Bold,Margin=new Thickness(0,0,0,4)});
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
    private void Rebuild(){_name.Text=_draft.Name;_syncImportDefault=true;_reinterpretImports.IsChecked=_draft.ReinterpretNewImages;_syncImportDefault=false;_visuals=new();RebuildFields();RefreshPresets();}
    private void ChangeImportDefault(bool value){if(_syncImportDefault)return;_draft.ReinterpretNewImages=value;RebuildFields();}
    private CheckBox ReinterpretOption()=>new(){Content=Loc.T("theme_reinterpret.option"),IsChecked=_draft.ReinterpretNewImages,ToolTip=Loc.T("theme_reinterpret.help"),Margin=new Thickness(0,3,0,4)};
    private async void ReinterpretAllAndSave()
    {
        try
        {
            var candidate=_draft.Clone();candidate.Name=_name.Text.Trim();candidate.Validate();
            var existing=Library.Themes.FirstOrDefault(t=>t.Name.Equals(candidate.Name,StringComparison.OrdinalIgnoreCase));
            if(existing is null&&Library.Themes.Count>=32)throw new InvalidDataException("Up to 32 saved themes.");
            int count=ThemeImageReinterpretation.Assets(candidate).Count+(candidate.UseLegacyBackground&&PersonalThemeVisuals.HasClassicBackground?1:0);
            if(count==0){_message.Text=Loc.T("theme_reinterpret.none");return;}
            if(MessageBox.Show(this,Loc.T("theme_reinterpret.confirm",candidate.Name,count),Loc.T("theme_reinterpret.all_save"),MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
            IsEnabled=false;_message.Text=Loc.T("theme_reinterpret.progress",0,count);
            var progress=new Progress<int>(n=>_message.Text=Loc.T("theme_reinterpret.progress",n,count));
            var result=await Task.Run(()=>PersonalThemeVisuals.ReinterpretTheme(candidate,progress));
            // Only change the draft after all images were processed successfully.
            _draft=result.Theme;_visuals=new();
            if(SavePreset()){Library.Active=_draft.Name;Result=_draft.Clone();DialogResult=true;}
        }
        catch(Exception ex){_message.Text=Loc.T("theme_reinterpret.failed",ex.Message);}
        finally{IsEnabled=true;}
    }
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
            Library.Themes.Add(_draft.Clone());RefreshPresets();_message.Text=Loc.T("theme_ui.label_91");return true;
        }
        catch(Exception ex){_message.Text=ex.Message;return false;}
    }
    private void RebuildFields()
    {
        _building=true;_fields.Children.Clear();var b=_draft.Buttons[_id];
        if(_section.SelectedIndex==0)
        {
        Section("Navigation button — "+_labels.GetValueOrDefault(_id,_id));
        var trim=new CheckBox{Content=Loc.T("theme_ui.label_17"),IsChecked=b.TrimIconOnImport,Margin=new Thickness(0,4,0,4)};
        trim.Checked+=(_,_)=>b.TrimIconOnImport=true;trim.Unchecked+=(_,_)=>b.TrimIconOnImport=false;_fields.Children.Add(trim);
        ImageField(Loc.T("theme_ui.label_18"),()=>b.Normal,v=>b.Normal=v,false,()=>b.TrimIconOnImport);
        ImageField(Loc.T("theme_ui.label_19"),()=>b.Hover,v=>b.Hover=v,false,()=>b.TrimIconOnImport);
        ImageField(Loc.T("theme_ui.label_20"),()=>b.Selected,v=>b.Selected=v,false,()=>b.TrimIconOnImport);
        Section(Loc.T("theme_ui.label_21"));
        SequenceField(Loc.T("theme_ui.label_22"),()=>b.IdleFrames,v=>b.IdleFrames=v);
        SequenceField(Loc.T("theme_ui.label_23"),()=>b.HoverFrames,v=>b.HoverFrames=v);
        Number(Loc.T("theme_ui.label_24"),b.IdleFps,4,10,v=>b.IdleFps=(int)v);Number(Loc.T("theme_ui.label_25"),b.HoverFps,4,15,v=>b.HoverFps=(int)v);
        var loop=new CheckBox{Content=Loc.T("theme_ui.label_26"),IsChecked=b.HoverLoop};loop.Checked+=(_,_)=>{b.HoverLoop=true;Preview();};loop.Unchecked+=(_,_)=>{b.HoverLoop=false;Preview();};_fields.Children.Add(loop);
        var feedback=new CheckBox{Content=Loc.T("theme_ui.label_27"),IsChecked=b.ClickFeedback};feedback.Checked+=(_,_)=>{b.ClickFeedback=true;Preview();};feedback.Unchecked+=(_,_)=>{b.ClickFeedback=false;Preview();};_fields.Children.Add(feedback);
        _fields.Children.Add(new TextBlock{Text=Loc.T("theme_ui.label_28"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,6)});
        var pop=new CheckBox{Content=Loc.T("theme_ui.label_29"),IsChecked=b.PopOut,Margin=new Thickness(0,6,0,6),ToolTip=Loc.T("theme_ui.label_30")};
        pop.Checked+=(_,_)=>{b.PopOut=true;Preview();};pop.Unchecked+=(_,_)=>{b.PopOut=false;Preview();};
        _fields.Children.Add(pop);
        _fields.Children.Add(new TextBlock{Text=Loc.T("theme_ui.label_31"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,6)});
        ImageField(Loc.T("theme_ui.label_32"),()=>b.Backdrop,v=>b.Backdrop=v,false);
        Choice(Loc.T("theme_ui.label_33"),PersonalTheme.FrameStyles,b.FrameStyle,v=>{b.FrameStyle=v;});
        var frames=new WrapPanel();foreach(string style in PersonalTheme.FrameStyles.Where(x=>x!="Inherit")){
            var choice=Action(style,()=>{b.FrameStyle=style;RebuildFields();});
            var tile=new StackPanel();var sample=new TabItem{Tag=_visuals.For(FrameSample(style),_id,""),Template=PersonalThemeVisuals.ButtonTemplate,IsHitTestVisible=false,Focusable=false};
            var view=new Viewbox{Width=72,Height=30,Stretch=Stretch.Uniform,Child=sample};tile.Children.Add(view);tile.Children.Add(new TextBlock{Text=style,FontSize=11,HorizontalAlignment=HorizontalAlignment.Center});choice.Content=tile;frames.Children.Add(choice);
        } _fields.Children.Add(frames);
        _fields.Children.Add(Action(Loc.T("theme_ui.label_34"),()=>{_draft.ApplyFrameStyle(b.FrameStyle);RebuildFields();}));
        Number(Loc.T("theme_ui.label_35"),b.Width,72,320,v=>b.Width=v);Number(Loc.T("theme_ui.label_36"),b.Height,32,200,v=>b.Height=v);
        Number(Loc.T("theme_ui.label_37"),b.IconWidth,12,240,v=>b.IconWidth=v);Number(Loc.T("theme_ui.label_38"),b.IconHeight,12,180,v=>b.IconHeight=v);
        Number(Loc.T("theme_ui.label_39"),b.IconZoom,40,150,v=>b.IconZoom=v);
        _fields.Children.Add(Action(Loc.T("theme_ui.label_40"),()=>{b.OffsetX=b.OffsetY=0;b.IconZoom=100;RebuildFields();}));
        _fields.Children.Add(new TextBlock{Text=Loc.T("theme_ui.label_41"),TextWrapping=TextWrapping.Wrap});
        Number(Loc.T("theme_ui.label_42"),b.OffsetX,-150,150,v=>b.OffsetX=v);Number(Loc.T("theme_ui.label_43"),b.OffsetY,-100,100,v=>b.OffsetY=v);
        Choice(Loc.T("theme_ui.label_44"),["Fit","Fill","Stretch"],b.Fit,v=>b.Fit=v);
        Choice(Loc.T("theme_ui.label_45"),["Right","Below","Overlay","Hidden"],b.TextPosition,v=>b.TextPosition=v);
        var label=new TextBox{Text=b.Label??"",MaxLength=64};label.TextChanged+=(_,_)=>{b.Label=label.Text;Preview();};Field(Loc.T("theme_ui.label_46"),label);
        Number(Loc.T("theme_ui.label_47"),b.FontSize,10,36,v=>b.FontSize=v);Number(Loc.T("theme_ui.label_48"),b.Radius,0,40,v=>b.Radius=v);Number(Loc.T("theme_ui.label_49"),b.BorderWidth,0,8,v=>b.BorderWidth=v);
        _fields.Children.Add(Action(Loc.T("theme_ui.label_50"),()=>{b.Background=b.Border=b.Foreground=null;RebuildFields();}));
        ColorField(Loc.T("theme_ui.label_51"),b.Background,v=>b.Background=v,true);
        ColorField(Loc.T("theme_ui.label_52"),b.Border,v=>b.Border=v,true);
        ColorField(Loc.T("theme_ui.label_53"),b.Foreground,v=>b.Foreground=v,true);
        _fields.Children.Add(Action(Loc.T("theme_ui.label_54"),()=>{foreach(var other in _draft.Buttons.Values){other.Width=b.Width;other.Height=b.Height;other.IconWidth=b.IconWidth;other.IconHeight=b.IconHeight;other.Radius=b.Radius;other.BorderWidth=b.BorderWidth;other.FrameStyle=b.FrameStyle;}Preview();}));
        _fields.Children.Add(Action(Loc.T("theme_ui.label_55"),()=>{foreach(var item in _draft.Buttons.Values)item.Background=item.Border=item.Foreground=null;RebuildFields();}));
        _fields.Children.Add(Action(Loc.T("theme_ui.label_56"),()=>{_draft.Buttons[_id]=new ThemeButton();RebuildFields();}));
        }
        else
        {
        Section(Loc.T("theme_ui.label_57"));
        var animation=new CheckBox{Content=Loc.T("theme_ui.label_58"),IsChecked=_draft.AnimateIcons,Margin=new Thickness(0,4,0,6)};animation.Checked+=(_,_)=>{_draft.AnimateIcons=true;Preview();};animation.Unchecked+=(_,_)=>{_draft.AnimateIcons=false;Preview();};_fields.Children.Add(animation);
        _fields.Children.Add(Action(Loc.T("theme_ui.label_59"),()=>{var dialog=new ThemePaletteWindow(this,_draft,Library);if(dialog.ShowDialog()==true)RebuildFields();}));
        _fields.Children.Add(new TextBlock{Text=Loc.T("theme_ui.label_90"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8)});
        var stage=new CheckBox{Content=Loc.T("theme_ui.label_60"),IsChecked=_draft.StageChrome,Margin=new Thickness(0,4,0,8)};
        stage.Checked+=(_,_)=>{_draft.StageChrome=true;Preview();};stage.Unchecked+=(_,_)=>{_draft.StageChrome=false;Preview();};_fields.Children.Add(stage);
        var chrome=new CheckBox{Content=Loc.T("theme_ui.label_61"),IsChecked=_draft.DecorativeChrome,Margin=new Thickness(0,4,0,8)};
        chrome.Checked+=(_,_)=>{_draft.DecorativeChrome=true;Preview();};chrome.Unchecked+=(_,_)=>{_draft.DecorativeChrome=false;Preview();};_fields.Children.Add(chrome);
        ImageField(Loc.T("theme_ui.label_62"),()=>_draft.HeaderImage,v=>_draft.HeaderImage=v,true);
        Number(Loc.T("theme_ui.label_63"),_draft.HeaderArtWidth,80,400,v=>_draft.HeaderArtWidth=v);
        Number(Loc.T("theme_ui.label_64"),_draft.HeaderArtHeight,32,100,v=>_draft.HeaderArtHeight=v);
        Choice(Loc.T("theme_ui.label_65"),["Sidebar","Top tabs"],_draft.Sidebar?"Sidebar":"Top tabs",v=>_draft.Sidebar=v=="Sidebar");
        // Global colors are edited in the dedicated palette dialog.
        ImageField(Loc.T("theme_ui.label_66"),()=>_draft.BackgroundImage,v=>{_draft.BackgroundImage=v;_draft.UseLegacyBackground=false;},true);
        var legacy=new CheckBox{Content=Loc.T("theme_ui.label_67"),IsChecked=_draft.UseLegacyBackground,Margin=new Thickness(0,4,0,8)};
        legacy.Checked+=(_,_)=>_draft.UseLegacyBackground=true;legacy.Unchecked+=(_,_)=>_draft.UseLegacyBackground=false;_fields.Children.Add(legacy);
        Number(Loc.T("theme_ui.label_68"),_draft.Dim*100,0,100,v=>_draft.Dim=v/100);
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
        var option=ReinterpretOption();
        var row=new DockPanel();var label=new TextBlock{Text=getter() is null?Loc.T("theme_ui.label_69"):Loc.T("theme_ui.label_70"),VerticalAlignment=VerticalAlignment.Center};
        var choose=Action(Loc.T("theme_ui.label_71"),async ()=>{
            var dlg=new OpenFileDialog{Filter="Images|*.png;*.jpg;*.jpeg;*.bmp;*.webp",CheckFileExists=true};
            if(dlg.ShowDialog(this)!=true)return;
            try{IsEnabled=false;bool center=trim?.Invoke()==true,reinterpret=option.IsChecked==true;var asset=await Task.Run(()=>PersonalThemeVisuals.ImportImage(dlg.FileName,background,center,reinterpret));setter(asset);RebuildFields();}
            catch(Exception ex){_message.Text=ex.Message;}finally{IsEnabled=true;}
        });
        var clear=Action(Loc.T("theme_ui.label_73"),()=>{setter(null);RebuildFields();});
        DockPanel.SetDock(choose,Dock.Right);DockPanel.SetDock(clear,Dock.Right);row.Children.Add(clear);row.Children.Add(choose);row.Children.Add(label);var stack=new StackPanel();stack.Children.Add(row);stack.Children.Add(option);Field(name,stack);
    }
    private void SequenceField(string name,Func<List<string>> get,Action<List<string>> set)
    {
        var option=ReinterpretOption();
        var row=new WrapPanel();row.Children.Add(new TextBlock{Text=Loc.T("theme_reinterpret.frames",get().Count),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,6,0)});
        row.Children.Add(Action(Loc.T("theme_ui.label_72"),async ()=>{
            var dlg=new OpenFileDialog{Filter="PNG frames|*.png",Multiselect=true,CheckFileExists=true};if(dlg.ShowDialog(this)!=true)return;
            try{IsEnabled=false;bool reinterpret=option.IsChecked==true;var result=await Task.Run(()=>PersonalThemeVisuals.ImportSequence(dlg.FileNames,reinterpret));set(result);RebuildFields();}
            catch(Exception ex){_message.Text=ex.Message;}finally{IsEnabled=true;}
        }));row.Children.Add(Action(Loc.T("theme_ui.label_73"),()=>{set(new());RebuildFields();}));var stack=new StackPanel();stack.Children.Add(row);stack.Children.Add(option);Field(name,stack);
    }
    private void ColorField(string name,string? value,Action<string?> setter,bool optional)
    {
        var row=new DockPanel();var box=new TextBox{Text=value??"",MaxLength=7,MinWidth=90};
        var swatch=new Border{Width=30,Height=24,Margin=new Thickness(4),Background=PersonalTheme.ValidColor(value)?PersonalThemeVisuals.BrushOf(value!):Brushes.Transparent};
        var pick=Action(Loc.T("theme_ui.label_74"),()=>{
            var initial=PersonalTheme.ValidColor(box.Text)?(Color)ColorConverter.ConvertFromString(box.Text):Colors.White;
            var dialog=new Window{Owner=this,Title=Loc.T("theme_ui.label_75"),Width=360,Height=270,WindowStartupLocation=WindowStartupLocation.CenterOwner,ResizeMode=ResizeMode.NoResize};
            var panel=new StackPanel{Margin=new Thickness(12)};var sample=new Border{Height=45,Background=new SolidColorBrush(initial)};panel.Children.Add(sample);
            var channels=new[]{new Slider{Minimum=0,Maximum=255,Value=initial.R},new Slider{Minimum=0,Maximum=255,Value=initial.G},new Slider{Minimum=0,Maximum=255,Value=initial.B}};
            Color Current()=>Color.FromRgb((byte)channels[0].Value,(byte)channels[1].Value,(byte)channels[2].Value);
            for(int i=0;i<3;i++){panel.Children.Add(new TextBlock{Text=new[]{Loc.T("theme_ui.label_77"),Loc.T("theme_ui.label_78"),Loc.T("theme_ui.label_79")}[i]});panel.Children.Add(channels[i]);channels[i].ValueChanged+=(_,_)=>sample.Background=new SolidColorBrush(Current());}
            panel.Children.Add(Action(Loc.T("theme_ui.label_76"),()=>{var v=Current();box.Text=$"#{v.R:X2}{v.G:X2}{v.B:X2}";dialog.DialogResult=true;}));dialog.Content=panel;dialog.ShowDialog();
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
                _preview.Items.Add(new TabItem{Header="Preview",Template=PersonalThemeVisuals.ButtonTemplate,Content=new TextBlock{Text=Loc.T("theme_ui.label_92"),Margin=new Thickness(8),TextWrapping=Wrap()}});
                _preview.Items.Add(new TabItem{Header="Other",Content=new TextBlock{Text=Loc.T("theme_ui.label_93"),Margin=new Thickness(8),TextWrapping=Wrap()}});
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
