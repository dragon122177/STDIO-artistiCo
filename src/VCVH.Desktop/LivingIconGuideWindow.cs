using System.Windows;
using System.Windows.Controls;
using VCVH.Desktop.Localization;
namespace VCVH.Desktop;
internal sealed class LivingIconGuideWindow:Window
{
    public LivingIconGuideWindow(Window owner)
    {
        Owner=owner;Title=Loc.T("guide.title");var area=SystemParameters.WorkArea;
        Width=Math.Min(800,area.Width*.9);Height=Math.Min(720,area.Height*.9);
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty,"BgBrush");SetResourceReference(ForegroundProperty,"TextBrush");
        var root=new DockPanel{Margin=new Thickness(16)};
        var close=new Button{Content=Loc.T("common.close"),HorizontalAlignment=HorizontalAlignment.Right,IsCancel=true,Margin=new Thickness(0,8,0,0)};
        close.Click+=(_,_)=>Close();DockPanel.SetDock(close,Dock.Bottom);root.Children.Add(close);
        var panel=new StackPanel();
        var title=new TextBlock{Text=Loc.T("guide.title"),FontSize=23,FontWeight=FontWeights.Bold,TextWrapping=TextWrapping.Wrap};title.SetResourceReference(TextBlock.ForegroundProperty,"AccentBrush");panel.Children.Add(title);
        panel.Children.Add(new TextBlock{Text=Loc.T("guide.intro"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,10)});
        foreach(string section in new[]{"static","anim","example","perf","theme"})
        {
            var card=new Border{Padding=new Thickness(12),Margin=new Thickness(0,0,0,10),CornerRadius=new CornerRadius(7),BorderThickness=new Thickness(1)};
            card.SetResourceReference(Border.BackgroundProperty,"ThemeSurfaceBrush");card.SetResourceReference(Border.BorderBrushProperty,"ThemePanelOutlineBrush");
            var content=new StackPanel();content.Children.Add(new TextBlock{Text=Loc.T("guide."+section+"_title"),FontSize=17,FontWeight=FontWeights.Bold,TextWrapping=TextWrapping.Wrap});
            content.Children.Add(new TextBlock{Text=Loc.T("guide."+section+"_body"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,6,0,0),LineHeight=22});
            card.Child=content;panel.Children.Add(card);
        }
        root.Children.Add(new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});Content=root;
    }
}
