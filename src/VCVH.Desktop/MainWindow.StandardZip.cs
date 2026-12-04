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
        StandardModZip.ValidateSelection(updated);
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
        var items=_standardZipQueue.ToArray();
        var mode=(StandardZipMode)Math.Max(0,StandardZipModeBox.SelectedIndex);
        var dialog=new SaveFileDialog{Filter="Mod archive (*.zip)|*.zip",DefaultExt=".zip",AddExtension=true,FileName="VCVH mods.zip"};
        if(dialog.ShowDialog(this)!=true)return;
        var outputs=StandardModZip.OutputPaths(dialog.FileName,mode);
        if(outputs.Length==2&&File.Exists(outputs[1]))
        {
            StandardZipStatus.Text="The with-manifest ZIP already exists. Choose another filename.";
            return;
        }
        SetUiBusy(true);
        try
        {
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
            var written=await Task.Run(()=>StandardModZip.Export(player,items,dialog.FileName,description,notes,progress,mode));
            StandardZipStatus.Text=$"Exported {items.Length} resources to {written.Count} ZIP(s):"+Environment.NewLine+string.Join(Environment.NewLine,written);
            Status(StandardZipStatus.Text);
        }
        catch(Exception ex){StandardZipStatus.Text="Export failed: "+ex.Message;Status(StandardZipStatus.Text);}
        finally{SetUiBusy(false);}
    }
}
