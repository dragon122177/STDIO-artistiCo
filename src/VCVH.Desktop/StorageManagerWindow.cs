using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using VCVH.Core.Data;

namespace VCVH.Desktop;

/// <summary>Read-only storage inventory and explicitly confirmed preview cleanup.</summary>
internal sealed class StorageManagerWindow : Window
{
    private readonly string _root;
    private readonly Func<bool> _canClean;
    private readonly TextBlock _summary=new(){TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,6,0,8)};
    private readonly TextBlock _status=new(){TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,0)};
    private readonly DataGrid _rows=new(){AutoGenerateColumns=false,IsReadOnly=true,SelectionMode=DataGridSelectionMode.Single,CanUserAddRows=false,CanUserDeleteRows=false,EnableRowVirtualization=true};
    private readonly Button _refresh=new(){Content="Refresh / Actualizar",Margin=new Thickness(0,0,8,4),Padding=new Thickness(12,5,12,5)};
    private readonly Button _open=new(){Content="Open folder / Abrir carpeta",Margin=new Thickness(0,0,8,4),Padding=new Thickness(12,5,12,5),IsEnabled=false};
    private readonly Button _clean=new(){Content="Clean expired previews / Limpiar vistas previas",Margin=new Thickness(0,0,8,4),Padding=new Thickness(12,5,12,5),IsEnabled=false};
    private CancellationTokenSource? _scan;
    private StorageInventoryResult? _inventory;
    private bool _closing,_cleaning;

    private sealed record Row(StorageFolder Folder,string Name,string Size,string Files,string Policy,string Skipped)
    {
        public long Bytes=>Folder.Bytes;
    }
    public StorageManagerWindow(Window owner,string root,Func<bool> canClean)
    {
        _root=Path.GetFullPath(root);_canClean=canClean;
        Owner=owner;Title="Storage Manager / Administrador de almacenamiento";
        Width=920;Height=620;MinWidth=620;MinHeight=400;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        Background=owner.Background;Foreground=owner.Foreground;
        var layout=new DockPanel{Margin=new Thickness(16)};
        var top=new StackPanel();
        top.Children.Add(new TextBlock{Text="Portable storage / Almacenamiento portable",FontSize=20,FontWeight=FontWeights.SemiBold});
        top.Children.Add(new TextBlock{Text=_root,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,5,0,0)});
        top.Children.Add(_summary);
        var buttons=new WrapPanel();
        buttons.Children.Add(_refresh);buttons.Children.Add(_open);buttons.Children.Add(_clean);
        var openRoot=new Button{Content="Open program / Abrir programa",Padding=new Thickness(12,5,12,5),Margin=new Thickness(0,0,8,4)};
        openRoot.Click+=(_,_)=>OpenFolder(_root);buttons.Children.Add(openRoot);
        top.Children.Add(buttons);
        DockPanel.SetDock(top,Dock.Top);layout.Children.Add(top);
        var bottom=new StackPanel();
        bottom.Children.Add(new TextBlock{Text="Only recognized preview PNGs older than seven days can be removed. Projects, backups, models, indexes and recovery are protected. Linked folders are not scanned.",TextWrapping=TextWrapping.Wrap});
        bottom.Children.Add(_status);
        DockPanel.SetDock(bottom,Dock.Bottom);layout.Children.Add(bottom);
        _rows.Columns.Add(new DataGridTextColumn{Header="Folder / Carpeta",Binding=new Binding(nameof(Row.Name)),Width=new DataGridLength(1,DataGridLengthUnitType.Star)});
        _rows.Columns.Add(new DataGridTextColumn{Header="Size / Tamaño",Binding=new Binding(nameof(Row.Size)),SortMemberPath=nameof(Row.Bytes),Width=105});
        _rows.Columns.Add(new DataGridTextColumn{Header="Files",Binding=new Binding(nameof(Row.Files)),Width=75});
        _rows.Columns.Add(new DataGridTextColumn{Header="Policy / Proteccion",Binding=new Binding(nameof(Row.Policy)),Width=new DataGridLength(2,DataGridLengthUnitType.Star)});
        _rows.Columns.Add(new DataGridTextColumn{Header="Skipped",Binding=new Binding(nameof(Row.Skipped)),Width=75});
        layout.Children.Add(_rows);Content=layout;
        _refresh.Click+=async(_,_)=>await RefreshAsync();
        _open.Click+=(_,_)=>{if(_rows.SelectedItem is Row row&&row.Folder.CanOpen)OpenFolder(row.Folder.Path);};
        _clean.Click+=async(_,_)=>await CleanAsync();
        _rows.SelectionChanged+=(_,_)=>_open.IsEnabled=_rows.SelectedItem is Row row&&row.Folder.CanOpen;
        Loaded+=async(_,_)=>await RefreshAsync();
        Closing+=(_,e)=>{if(_cleaning){e.Cancel=true;return;}_closing=true;_scan?.Cancel();};
    }
    private static string Size(long bytes)=>bytes>=1073741824?$"{bytes/1073741824d:N2} GiB":bytes>=1048576?$"{bytes/1048576d:N1} MiB":bytes>=1024?$"{bytes/1024d:N1} KiB":$"{bytes:N0} B";
    private void OpenFolder(string path)
    {
        if(!StorageInventory.IsSafeDirectory(path)){_status.Text="Folder unavailable or redirected.";return;}
        try{Process.Start(new ProcessStartInfo(path){UseShellExecute=true});}
        catch(Exception ex){_status.Text="Open folder failed: "+ex.Message;}
    }
    private async Task RefreshAsync()
    {
        if(_scan is not null||_closing)return;
        using var cts=new CancellationTokenSource();
        _scan=cts;_refresh.IsEnabled=_clean.IsEnabled=false;
        _status.Text="Measuring local files / Midiendo archivos...";
        try
        {
            var result=await Task.Run(()=>StorageInventory.Scan(_root,DateTime.UtcNow,cts.Token),cts.Token);
            if(_closing)return;
            _inventory=result;
            _rows.ItemsSource=result.Folders.Select(x=>new Row(x,x.Name,Size(x.Bytes),x.Files.ToString("N0"),x.Policy,x.Skipped.ToString("N0"))).ToArray();
            _summary.Text=$"Program: {Size(result.TotalBytes)} · {result.TotalFiles:N0} files\n"+
                $"Disk free: {(result.AvailableBytes is long free?Size(free):"Unavailable")} · "+
                $"Eligible previews: {result.ExpiredFiles:N0} ({Size(result.ExpiredBytes)})";
            _status.Text=result.Incomplete?"Partial inventory: some linked or inaccessible entries were skipped.":"Inventory complete. Sizes are logical file lengths; no changes made.";
        }
        catch(OperationCanceledException){}
        catch(Exception ex){if(!_closing){_inventory=null;_status.Text="Inventory failed: "+ex.Message;}}
        finally
        {
            _scan=null;
            if(!_closing){_refresh.IsEnabled=true;_clean.IsEnabled=!_cleaning&&_inventory?.ExpiredFiles>0;}
        }
    }
    private async Task CleanAsync()
    {
        if(_cleaning||_scan is not null||_inventory is not {ExpiredFiles:>0}||!_canClean())return;
        if(MessageBox.Show(this,"Remove recognized temporary preview PNGs older than seven days? No project, backup, model or recovery file will be removed.","Safe cleanup",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
        _cleaning=true;_clean.IsEnabled=_refresh.IsEnabled=false;
        try
        {
            string temp=Path.Combine(_root,"temp");
            if(!StorageInventory.IsSafeDirectory(temp))throw new IOException("Temporary directory unavailable or redirected.");
            var result=await Task.Run(()=>TemporaryPreviewCleanup.Clean(temp,DateTime.UtcNow));
            await RefreshAsync();
            _status.Text=$"Removed {result.Files:N0} previews ({Size(result.Bytes)}); {result.Skipped:N0} unavailable. Protected files unchanged.";
        }
        catch(Exception ex){_status.Text="Cleanup failed: "+ex.Message;}
        finally{_cleaning=false;_refresh.IsEnabled=true;_clean.IsEnabled=_inventory?.ExpiredFiles>0;}
    }
}
