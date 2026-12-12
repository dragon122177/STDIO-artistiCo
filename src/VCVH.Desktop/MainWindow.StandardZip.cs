using VCVH.Core.Data;
using VCVH.Core.Backup;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using VCVH.Core.Services;

namespace VCVH.Desktop;

public partial class MainWindow
{
    private readonly List<StandardModItem> _standardZipQueue=new();

    private void ClearStandardZipQueue()
    {
        _standardZipQueue.Clear();RefreshStandardZipList();
    }
    private void RefreshStandardZipList()
    {
        if(StandardZipList is null||StandardZipStatus is null)return;
        StandardZipList.ItemsSource=_standardZipQueue.ToArray();
        StandardZipStatus.Text=$"{_standardZipQueue.Count} resources queued.";
    }

    private void QueueStandardItem(StandardModItem item)=>QueueStandardItems(new[]{item});
    private void QueueStandardItems(IReadOnlyList<StandardModItem> items)
    {
        if(items.Count==0)throw new InvalidDataException("No eligible resources selected.");
        var keys=items.Select(x=>(x.Category,x.Id)).ToHashSet();
        var updated=_standardZipQueue.Where(x=>!keys.Contains((x.Category,x.Id))).Concat(items).ToArray();
        StandardModZip.ValidateMixedSelection(updated);
        _standardZipQueue.Clear();_standardZipQueue.AddRange(updated);
        RefreshStandardZipList();
        Status($"Added to ZIP: {items.Count} resource(s) ({_standardZipQueue.Count} total)");
    }
    private void AddCardToZip_Click(object sender,RoutedEventArgs e)
    {
        if(_selected is null||string.IsNullOrWhiteSpace(GamePathBox.Text))return;
        try{QueueStandardItem(StandardModItem.Card(_selected));}
        catch(Exception ex){MessageBox.Show(this,ex.Message,"ZIP export",MessageBoxButton.OK,MessageBoxImage.Warning);}
    }
    private void AddAccessoryToZip_Click(object sender,RoutedEventArgs e)
    {
        if(_accessoryEditing||_accessoryScan is not null||AccessoryList.SelectedItem is not VCVH.Core.Data.AccessoryGroup group)return;
        try{QueueStandardItem(StandardModItem.Accessory(group));}
        catch(Exception ex){MessageBox.Show(this,ex.Message,"ZIP export",MessageBoxButton.OK,MessageBoxImage.Warning);}
    }
    private void StandardZipRemove_Click(object sender,RoutedEventArgs e)
    {
        foreach(var item in StandardZipList.SelectedItems.Cast<StandardModItem>().ToArray())_standardZipQueue.Remove(item);
        RefreshStandardZipList();
    }
    private void StandardZipClear_Click(object sender,RoutedEventArgs e)=>ClearStandardZipQueue();

    private void StandardZipPreview_Click(object sender,RoutedEventArgs e)
    {
        var preview=new Window{Owner=this,Title="README preview",Width=690,Height=620,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=Background,Foreground=Foreground};
        preview.Content=new TextBox{Text=StandardModZip.BuildReadme(StandardZipDescription.Text,_standardZipQueue,StandardZipNotes.Text),
            IsReadOnly=true,TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(12)};
        preview.ShowDialog();
    }

    private async void StandardZipExport_Click(object sender,RoutedEventArgs e)
    {
        if(_uiBusyDepth>0||_accessoryEditing||_accessoryScan is not null||_wallpaperWorking||_wallpaperScan is not null)return;
        if(_standardZipQueue.Count==0){StandardZipStatus.Text="Add resources to the ZIP first.";return;}
        string player=GamePathBox.Text,description=StandardZipDescription.Text,notes=StandardZipNotes.Text;
        var queued=_standardZipQueue.ToArray();
        var items=queued.Where(x=>x.Category!="Overframe").ToArray();
        var overframes=queued.Where(x=>x.Category=="Overframe").ToArray();
        var mode=(StandardZipMode)Math.Max(0,StandardZipModeBox.SelectedIndex);
        var dialog=new SaveFileDialog{Filter="Mod archive (*.zip)|*.zip",DefaultExt=".zip",AddExtension=true,FileName="VCVH mods.zip"};
        if(dialog.ShowDialog(this)!=true)return;
        var outputs=StandardModZip.OutputPaths(dialog.FileName,mode);
        if(outputs.Length==2&&File.Exists(outputs[1]))
        {
            StandardZipStatus.Text="The with-manifest ZIP already exists. Choose another filename.";
            return;
        }
        string? staging=null;
        SetUiBusy(true);
        try
        {
            StandardModZip.ValidateMixedSelection(queued);
            // Explicitly verify the live gate before exporting any normal card; never package OF resources by accident.
            if(items.Any(x=>x.Category=="Card"))
            {
                if(_database is null||_overFrameService is null)throw new InvalidOperationException("Open the card database first.");
                var database=_database;var service=_overFrameService;
                var gate=await Task.Run(()=>service.ReadGate(player,database,allowFullScan:true));
                if(gate is null)throw new InvalidOperationException("Cannot verify the over-frame gate. Locate it in Tools before exporting standard cards.");
                foreach(var item in items.Where(x=>x.Category=="Card"))
                {
                    if(!int.TryParse(item.Id,out int id))throw new InvalidDataException("Invalid card ID.");
                    var card=database.GetById(id);
                    if(card is null||card.IsOverframe||gate.Contains(id)||gate.Contains(card.ArtId??id)||
                        !string.Equals(card.Bundle,item.Files[0].Bundle,StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Card is over-framed or its catalog entry changed: "+item.Name);
                }
            }
            var progress=new Progress<string>(s=>{StandardZipStatus.Text=s;Status(s);});
            string? vframe=null;
            if(overframes.Length>0)
            {
                if(_database is null||_overFrameService is null)throw new InvalidOperationException("Open the card database first.");
                var database=_database;var service=_overFrameService;
                var ids=overframes.Select(x=>int.Parse(x.Id,System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                staging=Path.Combine(PortableStorage.TempDirectory,"vcvh-mixed-export-"+Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(staging);
                vframe=Path.Combine(staging,StandardModZip.VFrameEntry);
                var path=vframe;
                var version=typeof(MainWindow).Assembly.GetName().Version?.ToString()??"0.0.0";
                await Task.Run(()=>
                {
                    using var exporter=new OverFrameBundleService(service);
                    var result=exporter.Export(player,database,ids,path,version,progress);
                    if(!result.Success||result.CardsExported!=ids.Length||result.CardsSkipped!=0)
                        throw new InvalidDataException("Incomplete Overframe export: "+result.Message);
                    var manifest=VFramePackage.Read(path);
                    if(!ids.ToHashSet().SetEquals(manifest.Cards.Select(x=>x.CardId))||
                        manifest.Cards.Any(c=>!overframes.Any(q=>q.Id==c.CardId.ToString(System.Globalization.CultureInfo.InvariantCulture)&&
                            string.Equals(q.Files[0].Bundle,c.Bundle,StringComparison.OrdinalIgnoreCase))))
                        throw new InvalidDataException("Queued Overframe identities changed. Select them again.");
                });
            }
            var written=await Task.Run(()=>StandardModZip.Export(player,items,dialog.FileName,description,notes,progress,mode,vframe));
            StandardZipStatus.Text=$"Exported {queued.Length} resources to {written.Count} ZIP(s):"+Environment.NewLine+string.Join(Environment.NewLine,written);
            Status(StandardZipStatus.Text);
        }
        catch(Exception ex){StandardZipStatus.Text="Export failed: "+ex.Message;Status(StandardZipStatus.Text);}
        finally
        {
            try{if(staging is not null&&Directory.Exists(staging))Directory.Delete(staging,true);}
            catch(IOException){}catch(UnauthorizedAccessException){}
            SetUiBusy(false);
        }
    }
    private async void StandardZipImport_Click(object sender,RoutedEventArgs e)
    {
        if(_uiBusyDepth>0||_accessoryEditing||_accessoryScan is not null||_wallpaperWorking||_wallpaperScan is not null)return;
        if(_database is null||_overFrameService is null||string.IsNullOrWhiteSpace(GamePathBox.Text))
        {StandardZipImportStatus.Text="Select a game installation and open the catalog first.";return;}
        var dialog=new OpenFileDialog{Filter="Standard mod ZIP (*.zip)|*.zip",CheckFileExists=true};
        if(dialog.ShowDialog(this)!=true)return;
        string player=GamePathBox.Text,archive=dialog.FileName;
        var db=_database;var of=_overFrameService;
        string accessoryCache=AccessoryIndexPath(player),wallpaperCache=WallpaperIndexPath(player);
        string accessoryRoot=Path.Combine(new BackupService().RootDirectory,"accessories"),wallpaperRoot=WallpaperBackupRoot,cardRoot=_backupRoot;
        SetUiBusy(true);
        try
        {
            var progress=new Progress<string>(s=>{StandardZipImportStatus.Text=s;Status(s);});
            using var plan=await Task.Run(()=>
            {
                var accessories=CardCatalogExtractor.LoadAccessoryCatalog(player,accessoryCache)??Array.Empty<AccessoryGroup>();
                var wallpapers=CardCatalogExtractor.LoadWallpaperCatalog(wallpaperCache)??Array.Empty<WallpaperTexture>();
                return StandardModImport.Prepare(player,archive,db.GetByBundle,accessories,wallpapers,cardRoot,accessoryRoot,wallpaperRoot,progress);
            });
            async Task VerifyGate()
            {
                if(!plan.Items.Any(x=>x.Category=="Card"))return;
                var gate=await Task.Run(()=>of.ReadGate(player,db,allowFullScan:true));
                if(gate is null)throw new InvalidDataException("Cannot verify over-frame gate. Locate it in Tools first.");
                foreach(var item in plan.Items.Where(x=>x.Category=="Card"))
                {
                    var card=db.GetByBundle(item.Files[0].Bundle);
                    if(card is null||card.IsOverframe||gate.Contains(card.Id)||gate.Contains(card.ArtId??card.Id))
                        throw new InvalidDataException("Over-framed or unknown card: "+item.Name);
                }
            }
            await VerifyGate();
            string summary=(plan.HasManifest?"Manifest SHA-256 verified":"No manifest — matched local catalog and verified native textures")+
                $"\n{plan.Items.Length} resources · {plan.ChangedCount} bundles to replace · {plan.UnchangedCount} identical bundles.\n"+
                "Close the game. Original backups will be kept. Only texture data is imported into current bundles; no foreign gate or scripts.";
            var preview=new Window{Owner=this,Title="Review standard ZIP import",Width=800,Height=560,WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=Background,Foreground=Foreground};
            var panel=new DockPanel{Margin=new Thickness(14)};
            var header=new TextBlock{Text=summary,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,10)};
            DockPanel.SetDock(header,Dock.Top);panel.Children.Add(header);
            var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,10,0,0)};
            var cancel=new Button{Content="Cancel",IsCancel=true};
            var apply=new Button{Content="Install verified resources",IsDefault=true};
            apply.Click+=(_,_)=>preview.DialogResult=true;buttons.Children.Add(cancel);buttons.Children.Add(apply);
            DockPanel.SetDock(buttons,Dock.Bottom);panel.Children.Add(buttons);
            var list=new ListBox{ItemsSource=plan.Items.Select(i=>$"{i.Category} | {i.Name} | {i.Codes}").ToArray()};
            panel.Children.Add(list);preview.Content=panel;
            if(preview.ShowDialog()!=true){StandardZipImportStatus.Text="Import cancelled. No game files changed.";return;}
            if(!string.Equals(player,GamePathBox.Text,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Installation changed.");
            await VerifyGate();
            var warnings=await Task.Run(()=>plan.Apply(progress));
            foreach(var item in plan.Items.Where(x=>x.Category=="Card"))
            {
                var card=db.GetByBundle(item.Files[0].Bundle);
                if(card is not null)
                {
                    if(new BackupService(cardRoot).HasBundleBackup(card.Bundle))db.SetHasBackup(card.Id,true);
                    new BackupService(cardRoot).TryInvalidateOverFrameTextureBackup(card.Name);
                }
            }
            _thumbnailCache.Clear();RunSearch();RunOfSearch();RunDatabaseQuery(resetOffset:true);
            StandardZipImportStatus.Text=$"Imported {plan.ChangedCount} bundles; {plan.UnchangedCount} already identical."+
                (warnings.Length>0?Environment.NewLine+string.Join(Environment.NewLine,warnings):" Original backups retained.");
            await RefreshModIntegrityAsync();
        }
        catch(Exception ex){StandardZipImportStatus.Text="Import stopped: "+ex.Message;Status(StandardZipImportStatus.Text);}
        finally{SetUiBusy(false);}
    }

}
