using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using VCVH.Core.Services;

namespace VCVH.Desktop;

public partial class MainWindow
{
    private PersonalTheme? _personalTheme;
    private PersonalThemeVisuals? _personalThemeVisuals;
    private IEnumerable<TabItem> ThemeTabs()=>MainTabs.Items.OfType<TabItem>();
    private void LoadPersonalTheme()
    {
        try
        {
            var library=PersonalThemeLibrary.Load(PersonalThemeVisuals.LibraryPath);
            if(library.Active is not null)ApplyPersonalTheme(library.Themes.Single(t=>t.Name==library.Active));
            else if(!File.Exists(PersonalThemeVisuals.LibraryPath))
            {
                // First theme-enabled launch only; an explicitly saved classic selection is respected.
                var starter=PersonalTheme.NeonIdol();ApplyPersonalTheme(starter);
                library.Themes.Add(starter);library.Active=starter.Name;library.Save(PersonalThemeVisuals.LibraryPath);
            }
        }
        catch(Exception ex){Status("Personal theme unavailable; classic appearance retained: "+ex.Message);try{ApplyPersonalTheme(null);}catch{}}
    }
    private void ApplyPersonalTheme(PersonalTheme? theme)
    {
        theme?.Validate();
        var visuals=new PersonalThemeVisuals();
        var tabs=ThemeTabs().ToArray();
        var prepared=theme is null?null:tabs.ToDictionary(t=>t.Name,t=>visuals.For(theme,t.Name,t.Header?.ToString()??t.Name));
        var template=theme is null?null:PersonalThemeVisuals.ButtonTemplate;
        var nav=theme is null?null:PersonalThemeVisuals.NavigationTemplate;
        var bitmap=theme is not null&&!theme.UseLegacyBackground?visuals.Read(theme.BackgroundImage):
            File.Exists(ApplicationBackgroundPath)?ReadApplicationBackground(ApplicationBackgroundPath):null;
        var header=theme is null?null:visuals.Read(theme.HeaderImage);
        bool decorated=theme?.DecorativeChrome==true;
        Application.Current.Resources["ThemeChromeVisibility"]=decorated?Visibility.Visible:Visibility.Collapsed;
        Application.Current.Resources["ThemeControlRadius"]=new CornerRadius(decorated?7:3);
        Application.Current.Resources["ThemePanelRadius"]=new CornerRadius(decorated?10:4);
        Application.Current.Resources["ThemePanelStroke"]=new Thickness(decorated?1:0);
        ThemeHeaderImage.Source=header;ThemeHeaderImage.Visibility=header is null?Visibility.Collapsed:Visibility.Visible;
        ThemeHeaderChrome.Visibility=decorated?Visibility.Visible:Visibility.Collapsed;
        HomeTitleText.FontStyle=decorated?FontStyles.Italic:FontStyles.Normal;
        foreach(var kv in theme?.Colors??PersonalTheme.DefaultColors())
            Application.Current.Resources[kv.Key]=PersonalThemeVisuals.BrushOf(kv.Value);
        foreach(var tab in tabs)
        {
            if(prepared is null){tab.ClearValue(TabItem.TemplateProperty);tab.ClearValue(TagProperty);}
            else{tab.Tag=prepared[tab.Name];tab.Template=template;}
        }
        if(theme is null){MainTabs.ClearValue(TabControl.TemplateProperty);MainTabs.TabStripPlacement=Dock.Top;}
        else{MainTabs.Template=nav;MainTabs.TabStripPlacement=theme.Sidebar?Dock.Left:Dock.Top;}
        _personalTheme=theme?.Clone();_personalThemeVisuals=theme is null?null:visuals;
        DisplayApplicationBackground(bitmap);
        ApplicationBackgroundDim.Background=new SolidColorBrush((Color)ColorConverter.ConvertFromString((theme?.Colors??PersonalTheme.DefaultColors())["BgBrush"]));
        ApplicationBackgroundDim.Opacity=theme?.Dim??.65;
    }
    private void RefreshPersonalThemeLabels()
    {
        if(_personalTheme is null||_personalThemeVisuals is null)return;
        foreach(var tab in ThemeTabs())tab.Tag=_personalThemeVisuals.For(_personalTheme,tab.Name,tab.Header?.ToString()??tab.Name);
    }
    private void PersonalThemeStudio_Click(object sender,RoutedEventArgs e)
    {
        if(_uiBusyDepth>0)return;
        try
        {
            var library=PersonalThemeLibrary.Load(PersonalThemeVisuals.LibraryPath);
            var labels=ThemeTabs().ToDictionary(t=>t.Name,t=>t.Header?.ToString()??t.Name);
            var dialog=new PersonalThemeWindow(this,library,labels);
            if(dialog.ShowDialog()!=true)return;
            var previous=_personalTheme?.Clone();
            try
            {
                ApplyPersonalTheme(dialog.Result);
                dialog.Library.Save(PersonalThemeVisuals.LibraryPath);
                Status("Personal theme saved. Game resources unchanged.");
            }
            catch{ApplyPersonalTheme(previous);throw;}
        }
        catch(Exception ex){MessageBox.Show(this,ex.Message,"Personal Theme Studio",MessageBoxButton.OK,MessageBoxImage.Warning);}
    }
    private void PersonalThemeClassic_Click(object sender,RoutedEventArgs e)
    {
        if(_uiBusyDepth>0)return;
        try
        {
            var library=PersonalThemeLibrary.Load(PersonalThemeVisuals.LibraryPath);
            library.Active=null;ApplyPersonalTheme(null);library.Save(PersonalThemeVisuals.LibraryPath);
            Status("Classic appearance restored. Saved themes retained.");
        }
        catch(Exception ex){Status("Classic appearance reset failed: "+ex.Message);}
    }
}
