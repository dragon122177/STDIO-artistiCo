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
    private LivingIconPlayer? _livingIcons;
    private IEnumerable<TabItem> ThemeTabs()=>MainTabs.Items.OfType<TabItem>();
    private void LoadPersonalTheme()
    {
        try
        {
            var library=PersonalThemeLibrary.Load(PersonalThemeVisuals.LibraryPath);
            if(library.RecoveryNotice is string notice){Status(notice);return;}
            if(library.Active is not null)ApplyPersonalTheme(library.Themes.Single(t=>t.Name==library.Active));
            else if(!File.Exists(PersonalThemeVisuals.LibraryPath))
            {
                // Save the optional starter, but never activate it without consent.
                var starter=PersonalTheme.NeonIdol();
                library.Themes.Add(starter);library.Active=null;library.Save(PersonalThemeVisuals.LibraryPath);
            }
        }
        catch(Exception ex)
        {
            try{ApplyPersonalTheme(null);}catch{ResetThemeChrome();}
            Status("Personal theme unavailable; classic appearance retained: "+ex.Message);
            // Preserve the saved theme; only clear its activation on a layout failure.
            try{var library=PersonalThemeLibrary.Load(PersonalThemeVisuals.LibraryPath);library.Active=null;library.Save(PersonalThemeVisuals.LibraryPath);}catch{}
        }
    }
    private void ApplyPersonalTheme(PersonalTheme? theme,bool readStoredImages=true)
    {
        theme?.Validate();
        _livingIcons?.Dispose();_livingIcons=null;
        var visuals=new PersonalThemeVisuals();
        var tabs=ThemeTabs().ToArray();
        var prepared=theme is null?null:tabs.ToDictionary(t=>t.Name,t=>visuals.For(theme,t.Name,t.Header?.ToString()??t.Name));
        var template=theme is null?null:PersonalThemeVisuals.ButtonTemplate;
        var nav=theme is null?null:PersonalThemeVisuals.NavigationTemplate;
        var bitmap=theme is not null&&!theme.UseLegacyBackground?visuals.Read(theme.BackgroundImage):
            readStoredImages&&File.Exists(ApplicationBackgroundPath)?ReadApplicationBackground(ApplicationBackgroundPath):null;
        var header=theme is null?null:visuals.Read(theme.HeaderImage);
        bool decorated=theme?.DecorativeChrome==true;
        Application.Current.Resources["ThemeChromeVisibility"]=decorated?Visibility.Visible:Visibility.Collapsed;
        Application.Current.Resources["ThemeControlRadius"]=new CornerRadius(decorated?7:3);
        Application.Current.Resources["ThemePanelRadius"]=new CornerRadius(decorated?10:4);
        Application.Current.Resources["ThemePanelStroke"]=new Thickness(decorated?1:0);
        ThemeHeaderImage.Source=header;ThemeHeaderImage.Visibility=header is null?Visibility.Collapsed:Visibility.Visible;
        ThemeHeaderImage.Width=theme?.HeaderArtWidth??280;ThemeHeaderImage.Height=theme?.HeaderArtHeight??60;
        ThemeHeaderChrome.Visibility=decorated?Visibility.Visible:Visibility.Collapsed;
        HomeTitleText.FontStyle=decorated?FontStyles.Italic:FontStyles.Normal;
        HomeTitleText.FontSize=decorated?26:22;
        HomeTitleText.FontWeight=decorated?FontWeights.Bold:FontWeights.SemiBold;
        foreach(var kv in theme?.Colors??PersonalTheme.DefaultColors())
            Application.Current.Resources[kv.Key]=PersonalThemeVisuals.BrushOf(kv.Value);
        StageArtwork.ApplyChrome(Application.Current.Resources,theme);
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
        if(theme is not null&&IsLoaded&&MainContent.ActualHeight>=300&&MainContent.ActualWidth>=600)
        {
            MainContent.UpdateLayout();
            AssertThemeLayout();
        }
        if(theme is not null&&readStoredImages)_livingIcons=new LivingIconPlayer(this,tabs);
    }
    private void ResetThemeChrome()
    {
        _livingIcons?.Dispose();_livingIcons=null;
        // Last-resort recovery must not depend on decoding a user image or JSON.
        ThemeHeaderChrome.Visibility=Visibility.Collapsed;ThemeHeaderImage.Source=null;ThemeHeaderImage.Visibility=Visibility.Collapsed;
        HomeTitleText.FontStyle=FontStyles.Normal;HomeTitleText.FontSize=22;HomeTitleText.FontWeight=FontWeights.SemiBold;
        foreach(var kv in PersonalTheme.DefaultColors())Application.Current.Resources[kv.Key]=PersonalThemeVisuals.BrushOf(kv.Value);
        StageArtwork.ApplyChrome(Application.Current.Resources,null);
        Application.Current.Resources["ThemeChromeVisibility"]=Visibility.Collapsed;
        Application.Current.Resources["ThemeControlRadius"]=new CornerRadius(3);
        Application.Current.Resources["ThemePanelRadius"]=new CornerRadius(4);
        Application.Current.Resources["ThemePanelStroke"]=new Thickness(0);
        foreach(var tab in ThemeTabs()){tab.ClearValue(TabItem.TemplateProperty);tab.ClearValue(TagProperty);}
        MainTabs.ClearValue(TabControl.TemplateProperty);MainTabs.TabStripPlacement=Dock.Top;
        _personalTheme=null;_personalThemeVisuals=null;DisplayApplicationBackground(null);
    }
    private void AssertThemeLayout()
    {
        if(ThemeHeaderPanel.ActualHeight>180.5||MainTabs.ActualHeight<120||MainTabs.ActualWidth<300||
            UpdateButton.ActualHeight<10||OptionsTab.ActualHeight<20||OptionsTab.ActualWidth<30)
            throw new InvalidDataException($"Theme layout unusable: header={ThemeHeaderPanel.ActualHeight:0}, tabs={MainTabs.ActualWidth:0}x{MainTabs.ActualHeight:0}, options={OptionsTab.ActualWidth:0}x{OptionsTab.ActualHeight:0}.");
        if(MainTabs.Template.FindName("PART_SelectedContentHost",MainTabs) is not ContentPresenter host||
            host.ActualWidth<180||host.ActualHeight<80||!ReferenceEquals(host.Content,MainTabs.SelectedContent))
            throw new InvalidDataException("Theme layout did not present the selected editor.");
    }
    // Runs on the STA packaged-app check, without showing a window or running Loaded
    // handlers, discovery, game scans, update requests, or user-state writes.
    internal void VerifyPersonalThemeLayout()
    {
        HomePathsExpander.IsExpanded=false;
        if(Content is not FrameworkElement root)throw new InvalidDataException("Main layout missing.");
        var theme=PersonalTheme.StagePop();
        theme.Buttons["CardArtTab"].FrameStyle="Stage Ribbon";theme.Buttons["OptionsTab"].FrameStyle="Stage Crown";theme.Buttons["OverFrameTab"].FrameStyle="Stage Circuit";
        foreach(bool side in new[]{true,false})
        {
            theme.Sidebar=side;ApplyPersonalTheme(theme,readStoredImages:false);
            foreach(var size in new[]{new Size(1400,800),new Size(1100,620)})
            {
                foreach(var tab in new[]{CardArtTab,OptionsTab})
                {
                    MainTabs.SelectedItem=tab;
                    root.Measure(size);root.Arrange(new Rect(size));root.UpdateLayout();
                    AssertThemeLayout();
                    if(MainTabs.Template.FindName("NavigationScroll",MainTabs) is not ScrollViewer scroll||
                        scroll.ActualWidth<30||scroll.ActualHeight<20)
                        throw new InvalidDataException("Navigation viewport is not visible.");
                }
            }
        }
        // A different palette must recolor chrome as well as the buttons.
        theme.HarmonySeed="#39C987";theme.AutoHarmony=true;ThemeHarmony.Regenerate(theme);
        ApplyPersonalTheme(theme,readStoredImages:false);root.Measure(new Size(1100,620));root.Arrange(new Rect(0,0,1100,620));root.UpdateLayout();AssertThemeLayout();
        if(Application.Current.Resources["StageHeaderArtwork"] is not ImageSource||Application.Current.Resources["ThemeSurfaceBrush"] is not LinearGradientBrush)throw new InvalidDataException("Stage chrome missing.");
        ApplyPersonalTheme(null,readStoredImages:false);
        root.Measure(new Size(1100,620));root.Arrange(new Rect(0,0,1100,620));root.UpdateLayout();
        if(MainTabs.ActualHeight<120||UpdateButton.ActualHeight<10||ThemeHeaderChrome.Visibility!=Visibility.Collapsed)
            throw new InvalidDataException("Classic layout recovery failed.");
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
            if(library.RecoveryNotice is string notice)MessageBox.Show(this,notice,"Theme settings recovered",MessageBoxButton.OK,MessageBoxImage.Information);
            if(dialog.ShowDialog()!=true)return;
            var previous=_personalTheme?.Clone();
            try
            {
                ApplyPersonalTheme(dialog.Result);
                dialog.Library.Save(PersonalThemeVisuals.LibraryPath);
                Status("Personal theme saved. Game resources unchanged.");
            }
            catch{try{ApplyPersonalTheme(previous);}catch{ResetThemeChrome();}throw;}
        }
        catch(Exception ex){MessageBox.Show(this,ex.Message,"Personal Theme Studio",MessageBoxButton.OK,MessageBoxImage.Warning);}
    }
    private void PersonalThemeClassic_Click(object sender,RoutedEventArgs e)
    {
        if(_uiBusyDepth>0)return;
        try
        {
            var library=PersonalThemeLibrary.Load(PersonalThemeVisuals.LibraryPath);
            library.Active=null;try{ApplyPersonalTheme(null);}catch{ResetThemeChrome();}library.Save(PersonalThemeVisuals.LibraryPath);
            Status("Classic appearance restored. Saved themes retained.");
        }
        catch(Exception ex){ResetThemeChrome();Status("Classic appearance restored for this session; could not save preference: "+ex.Message);}
    }
}
