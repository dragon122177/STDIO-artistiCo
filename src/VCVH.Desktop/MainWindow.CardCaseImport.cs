using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using VCVH.Core.Data;
using VCVH.Core.Services;

namespace VCVH.Desktop;

public partial class MainWindow
{
    private async void AccessoryReplaceFull_Click(object sender,RoutedEventArgs e)=>await EditCardCaseSetAsync(false);
    private async void AccessoryRestoreFull_Click(object sender,RoutedEventArgs e)=>await EditCardCaseSetAsync(true);

    private async Task EditCardCaseSetAsync(bool restore)
    {
        if(_accessoryEditing||_accessoryScan is not null||_uiBusyDepth>0||
            AccessoryList.SelectedItem is not AccessoryGroup group||!CardCaseVariants.IsCardCase(group.Category))return;
        string player=GamePathBox.Text;
        var catalog=_accessories.ToArray();
        string? folder=null;
        bool reinterpret=false;
        try
        {
            var plan=CardCaseExtractionService.Plan(group,catalog);
            if(!restore)
            {
                var dialog=new OpenFolderDialog{Title="Select the edited card case folder",Multiselect=false,InitialDirectory=Path.Combine(AppContext.BaseDirectory,"exports","deck-cases")};
                if(dialog.ShowDialog(this)!=true)return;
                folder=dialog.FolderName;
                var paths=CardCaseImportService.Validate(plan,folder);
                if(!ConfirmCardCaseSet(plan,paths,out reinterpret))return;
            }
            else if(MessageBox.Show(this,$"Restore all seven verified backups for {plan.Name} ({plan.Id})?\nClose the game before continuing.",
                "Restore full card case",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;

            if(!string.Equals(player,GamePathBox.Text,StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Installation changed; select the resource again.");
            string backup=Path.Combine(new VCVH.Core.Backup.BackupService().RootDirectory,"accessories");
            _accessoryEditing=true;
            ++_accessoryPreviewGeneration;_accessoryPreviewBytes=null;
            AccessoryEditButtons.IsEnabled=false;AccessoryList.IsEnabled=false;
            SetUiBusy(true);
            try
            {
                var progress=new Progress<string>(s=>{AccessoryStatusText.Text=s;Status(s);});
                await Task.Run(()=>AccessoryEditService.ExecuteCardCaseSet(player,group,catalog,folder,backup,progress,reinterpret));
                AccessoryStatusText.Text=restore?"All seven original backups restored.":"All seven card case textures replaced and verified.";
                Status(AccessoryStatusText.Text);
            }
            finally
            {
                _accessoryEditing=false;AccessoryEditButtons.IsEnabled=true;AccessoryList.IsEnabled=true;
                SetUiBusy(false);
                if(string.Equals(player,GamePathBox.Text,StringComparison.OrdinalIgnoreCase))
                    AccessorySelection_Changed(AccessoryList,null!);
            }
        }
        catch(Exception ex){AccessoryStatusText.Text="Full set failed: "+ex.Message;Status(AccessoryStatusText.Text);}
    }

    private bool ConfirmCardCaseSet(CardCaseExtractionPlan plan,IReadOnlyDictionary<string,string> paths,out bool reinterpret)
    {
        var window=new Window{Owner=this,Title="Review full card case replacement",Width=790,Height=650,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=Background,Foreground=Foreground};
        var root=new DockPanel{Margin=new Thickness(16)};
        var heading=new TextBlock{Text=$"{plan.Name} · {plan.Id}\n7 verified native PNGs. Each texture is applied independently.\nClose the game before applying. Existing sprite geometry is retained; keep the original silhouette.",
            TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12)};
        DockPanel.SetDock(heading,Dock.Top);root.Children.Add(heading);
        var filter=new CheckBox{Content="Reinterpret pixels (gentle detail) — all 7 textures",IsChecked=false,Margin=new Thickness(0,0,0,8),ToolTip="Same Haar Y/RGB filter as sleeves; native dimensions and alpha are retained. The thumbnails below show the original inputs."};
        DockPanel.SetDock(filter,Dock.Top);root.Children.Add(filter);
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        var cancel=new Button{Content="Cancel",IsCancel=true,Margin=new Thickness(4)};
        var apply=new Button{Content="Replace all 7 textures",Margin=new Thickness(4)};
        apply.Click+=(_,_)=>window.DialogResult=true;
        buttons.Children.Add(cancel);buttons.Children.Add(apply);DockPanel.SetDock(buttons,Dock.Bottom);root.Children.Add(buttons);
        var panel=new WrapPanel();
        foreach(var file in plan.Files)
        {
            var bitmap=new BitmapImage();bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;
            using(var stream=File.OpenRead(paths[file.Bundle])){bitmap.StreamSource=stream;bitmap.EndInit();}
            bitmap.Freeze();
            var tile=new StackPanel{Width=170,Margin=new Thickness(5)};
            tile.Children.Add(new Image{Source=bitmap,Width=150,Height=150,Stretch=System.Windows.Media.Stretch.Uniform});
            tile.Children.Add(new TextBlock{Text=$"{file.Orientation} / {file.Slot}\n{file.Width} × {file.Height} · {file.Bundle}",TextAlignment=TextAlignment.Center,TextWrapping=TextWrapping.Wrap});
            panel.Children.Add(tile);
        }
        root.Children.Add(new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        window.Content=root;
        bool accepted=window.ShowDialog()==true;
        reinterpret=accepted&&filter.IsChecked==true;
        return accepted;
    }
}
