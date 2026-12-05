using VCVH.Desktop.Localization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using VCVH.Core.Services;

namespace VCVH.Desktop;

internal sealed class ThemePaletteWindow : Window
{
    private readonly PersonalTheme _target,_draft;
    private readonly PersonalThemeLibrary _library;
    private readonly List<ThemePalette> _palettes;
    private readonly ComboBox _saved=new(){MinWidth=170};
    private readonly TextBox _name=new(){MinWidth=145};
    private readonly TextBox _seed=new(){MaxLength=7,Width=95};
    private readonly ComboBox _mode=new(){ItemsSource=ThemeHarmony.Modes,MinWidth=155};
    private readonly CheckBox _auto=new(){Content=Loc.T("theme_ui.label_81")};
    private readonly WrapPanel _swatches=new();
    private readonly StackPanel _manual=new();
    private readonly TextBlock _status=new(){TextWrapping=TextWrapping.Wrap};
    private readonly Border _sample=new(){CornerRadius=new CornerRadius(10),Padding=new Thickness(12),BorderThickness=new Thickness(1)};
    private readonly TextBlock _heading=new(){Text="✦  Studio Art",FontSize=22,FontWeight=FontWeights.SemiBold};
    private readonly TextBlock _muted=new(){Text=Loc.T("theme_ui.label_82"),Margin=new Thickness(0,4,0,8)};
    private readonly Border _button=new(){CornerRadius=new CornerRadius(8),Padding=new Thickness(10),BorderThickness=new Thickness(2)};
    private readonly TextBlock _buttonText=new(){Text=Loc.T("theme_ui.label_83"),FontWeight=FontWeights.SemiBold};
    private bool _sync;
    public ThemePaletteWindow(Window owner,PersonalTheme target,PersonalThemeLibrary library)
    {
        Owner=owner;Title=Loc.T("theme_ui.label_80");Width=780;Height=700;MinWidth=630;MinHeight=450;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty,"BgBrush");SetResourceReference(ForegroundProperty,"TextBrush");
        _target=target;_draft=target.Clone();_library=library;
        _palettes=library.Palettes.Select(p=>new ThemePalette{Name=p.Name,AutoHarmony=p.AutoHarmony,HarmonySeed=p.HarmonySeed,HarmonyMode=p.HarmonyMode,Colors=new(p.Colors)}).ToList();
        var root=new DockPanel{Margin=new Thickness(15)};
        var foot=new StackPanel();foot.Children.Add(_status);
        var actions=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
        actions.Children.Add(B(Loc.T("theme_ui.label_12"),()=>DialogResult=false));
        actions.Children.Add(B(Loc.T("theme_ui.label_84"),()=>{if(!PersonalTheme.ValidColor(_seed.Text)){_status.Text=Loc.T("theme_ui.label_87");return;}ThemePalette.Capture(_draft,"Preview").Apply(_target);_library.Palettes=_palettes;DialogResult=true;}));
        foot.Children.Add(actions);DockPanel.SetDock(foot,Dock.Bottom);root.Children.Add(foot);
        var body=new StackPanel();var scroll=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=body};root.Children.Add(scroll);Content=root;
        body.Children.Add(new TextBlock{Text=Loc.T("theme_ui.label_85"),FontSize=22,FontWeight=FontWeights.SemiBold});
        body.Children.Add(new TextBlock{Text=Loc.T("theme_ui.label_88"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,6,0,12)});
        var presets=new WrapPanel();presets.Children.Add(_saved);presets.Children.Add(B("Load",Load));presets.Children.Add(B("Delete",Delete));body.Children.Add(presets);
        var save=new WrapPanel{Margin=new Thickness(0,4,0,8)};save.Children.Add(_name);save.Children.Add(B("Save colors only",Save));body.Children.Add(save);
        body.Children.Add(_auto);
        var seedRow=new WrapPanel{Margin=new Thickness(0,8,0,8)};seedRow.Children.Add(new TextBlock{Text=Loc.T("theme_ui.label_86"),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0)});seedRow.Children.Add(_seed);
        seedRow.Children.Add(B(Loc.T("theme_ui.label_74"),()=>{var value=Pick(_seed.Text);if(value is not null)_seed.Text=value;}));seedRow.Children.Add(_mode);body.Children.Add(seedRow);
        var sampleContent=new StackPanel();sampleContent.Children.Add(_heading);sampleContent.Children.Add(_muted);_button.Child=_buttonText;sampleContent.Children.Add(_button);_sample.Child=sampleContent;body.Children.Add(_sample);
        body.Children.Add(_swatches);body.Children.Add(_manual);
        _auto.Checked+=(_,_)=>Changed();_auto.Unchecked+=(_,_)=>Changed();_seed.TextChanged+=(_,_)=>Changed();_mode.SelectionChanged+=(_,_)=>Changed();
        _name.Text=Loc.T("theme_ui.label_89");RefreshSaved();SyncFromDraft();
    }
    private static Button B(string text,Action action){var b=new Button{Content=text,Margin=new Thickness(4,2,4,2)};b.Click+=(_,_)=>action();return b;}
    private void RefreshSaved(){_saved.ItemsSource=_palettes.Select(p=>p.Name).ToArray();_saved.SelectedItem=_name.Text;}
    private void SyncFromDraft(){_sync=true;_auto.IsChecked=_draft.AutoHarmony;_seed.Text=_draft.HarmonySeed;_mode.SelectedItem=_draft.HarmonyMode;_sync=false;RefreshManual();Preview();}
    private void Changed()
    {
        if(_sync)return;
        bool wasAuto=_draft.AutoHarmony;_draft.AutoHarmony=_auto.IsChecked==true;
        if(PersonalTheme.ValidColor(_seed.Text))_draft.HarmonySeed=_seed.Text;
        if(_mode.SelectedItem is string mode)_draft.HarmonyMode=mode;
        if(_draft.AutoHarmony){ThemeHarmony.Regenerate(_draft);if(!wasAuto)RefreshManual();}
        else if(wasAuto)RefreshManual();
        Preview();
    }
    private void RefreshManual()
    {
        _manual.Children.Clear();_manual.Visibility=_draft.AutoHarmony?Visibility.Collapsed:Visibility.Visible;
        if(_draft.AutoHarmony)return;
        foreach(var key in _draft.Colors.Keys.ToArray())
        {
            var row=new DockPanel{Margin=new Thickness(0,2,0,2)};
            var label=new TextBlock{Text=key.Replace("Brush",""),Width=160,VerticalAlignment=VerticalAlignment.Center};DockPanel.SetDock(label,Dock.Left);row.Children.Add(label);
            var box=new TextBox{Text=_draft.Colors[key],MaxLength=7};
            var pick=B(Loc.T("theme_ui.label_74"),()=>{var value=Pick(box.Text);if(value is not null)box.Text=value;});DockPanel.SetDock(pick,Dock.Right);row.Children.Add(pick);
            box.TextChanged+=(_,_)=>{if(PersonalTheme.ValidColor(box.Text)){_draft.Colors[key]=box.Text;Preview();}};
            row.Children.Add(box);_manual.Children.Add(row);
        }
    }
    private void Preview()
    {
        var c=_draft.Colors;Brush C(string key)=>PersonalThemeVisuals.BrushOf(c[key]);
        _sample.Background=C("PanelBrush");_sample.BorderBrush=C("ControlBorderBrush");_heading.Foreground=C("TextBrush");_muted.Foreground=C("MutedBrush");
        _button.Background=C("ButtonBgBrush");_button.BorderBrush=C("AccentBrush");_buttonText.Foreground=C("TextBrush");
        _swatches.Children.Clear();
        foreach(var kv in c)
        {
            var tile=new StackPanel{Width=105,Margin=new Thickness(4)};
            tile.Children.Add(new Border{Background=PersonalThemeVisuals.BrushOf(kv.Value),Height=24,CornerRadius=new CornerRadius(4)});
            tile.Children.Add(new TextBlock{Text=kv.Key.Replace("Brush",""),FontSize=10,TextWrapping=TextWrapping.Wrap});
            tile.Children.Add(new TextBlock{Text=kv.Value,FontSize=10});_swatches.Children.Add(tile);
        }
        double contrast=new[]{"PanelBrush","ButtonBgBrush","AccentBrush","SelectedBrush","HoverBrush"}.Min(k=>ThemeHarmony.Contrast(c["TextBrush"],c[k]));
        _status.Text=$"Lowest sampled text contrast: {contrast:0.00}:1"+(contrast<4.5?" — consider brighter text or darker surfaces.":" — meets 4.5:1 target.");
    }
    private void Load(){if(_saved.SelectedItem is string name){_palettes.Single(p=>p.Name==name).Apply(_draft);_name.Text=name;SyncFromDraft();}}
    private void Save()
    {
        try
        {
            if(!PersonalTheme.ValidColor(_seed.Text))throw new InvalidDataException(Loc.T("theme_ui.label_87"));
            var palette=ThemePalette.Capture(_draft,_name.Text.Trim());palette.Validate();
            var old=_palettes.FirstOrDefault(p=>p.Name.Equals(palette.Name,StringComparison.OrdinalIgnoreCase));
            if(old is null&&_palettes.Count>=64)throw new InvalidDataException("Up to 64 palettes.");
            if(old is not null&&MessageBox.Show(this,"Replace palette '"+old.Name+"'?","Palette",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
            if(old is not null)_palettes.Remove(old);_palettes.Add(palette);RefreshSaved();_status.Text="Palette saved to draft library. Use palette, then Save & apply in Theme Studio to persist.";
        }
        catch(Exception ex){_status.Text=ex.Message;}
    }
    private void Delete(){if(_saved.SelectedItem is string name&&MessageBox.Show(this,"Delete palette '"+name+"'?","Palette",MessageBoxButton.YesNo)==MessageBoxResult.Yes){_palettes.RemoveAll(p=>p.Name==name);RefreshSaved();}}
    private string? Pick(string hex)
    {
        var initial=PersonalTheme.ValidColor(hex)?(Color)ColorConverter.ConvertFromString(hex):Colors.White;
        var dialog=new Window{Owner=this,Title=Loc.T("theme_ui.label_75"),Width=370,Height=295,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        dialog.SetResourceReference(BackgroundProperty,"BgBrush");var p=new StackPanel{Margin=new Thickness(12)};
        var sample=new Border{Height=50,Background=new SolidColorBrush(initial)};p.Children.Add(sample);
        var sliders=new[]{new Slider{Minimum=0,Maximum=255,Value=initial.R},new Slider{Minimum=0,Maximum=255,Value=initial.G},new Slider{Minimum=0,Maximum=255,Value=initial.B}};
        Color Current()=>Color.FromRgb((byte)sliders[0].Value,(byte)sliders[1].Value,(byte)sliders[2].Value);
        for(int i=0;i<3;i++){p.Children.Add(new TextBlock{Text=new[]{Loc.T("theme_ui.label_77"),Loc.T("theme_ui.label_78"),Loc.T("theme_ui.label_79")}[i]});p.Children.Add(sliders[i]);sliders[i].ValueChanged+=(_,_)=>sample.Background=new SolidColorBrush(Current());}
        string? result=null;p.Children.Add(B(Loc.T("theme_ui.label_76"),()=>{var v=Current();result=$"#{v.R:X2}{v.G:X2}{v.B:X2}";dialog.DialogResult=true;}));dialog.Content=p;dialog.ShowDialog();return result;
    }
}
