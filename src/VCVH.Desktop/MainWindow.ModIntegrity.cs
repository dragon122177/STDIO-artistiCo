using System.IO;
using System.Windows;
using VCVH.Core.Backup;
using VCVH.Core.Services;

namespace VCVH.Desktop;

public partial class MainWindow
{
    private int _integrityEpoch;
    private sealed record IntegrityItem(InstalledModIntegrity Registry, InstalledModIntegrity.Row Row)
    {
        public string Display => Row.Display;
    }
    private InstalledModIntegrity[] IntegrityRegistries(string player) => new[]
    {
        new InstalledModIntegrity(player, _backupRoot),
        new InstalledModIntegrity(player, Path.Combine(new BackupService().RootDirectory, "accessories"), accessory: true),
        new InstalledModIntegrity(player, WallpaperBackupRoot, accessory: true)
    };
    private async Task RefreshModIntegrityAsync(bool sync=false)
    {
        int epoch = ++_integrityEpoch;
        string player = GamePathBox.Text;
        ToolsModIntegrityList.ItemsSource = null;
        if (string.IsNullOrWhiteSpace(player))
        {
            ToolsModIntegrityStatus.Text = "Select a game installation.";
            return;
        }
        ToolsModIntegrityStatus.Text = "Checking tracked mods…";
        try
        {
            var registries = IntegrityRegistries(player);
            var results = await Task.Run(() => registries.Select(r => (Registry: r, Report: r.Scan())).ToArray());
            if (epoch != _integrityEpoch || !string.Equals(player, GamePathBox.Text, StringComparison.OrdinalIgnoreCase)) return;
            var rows = results.SelectMany(r => r.Report.Rows.Select(row => new IntegrityItem(r.Registry, row))).ToArray();
            ToolsModIntegrityList.ItemsSource = rows;
            ToolsModIntegrityStatus.Text = $"{rows.Length} tracked groups · {rows.Count(r => r.Row.Status == "Installed")} installed · " +
                $"{rows.Count(r => r.Row.Status is not ("Installed" or "Archived"))} need review · " +
                $"{results.Sum(r => r.Report.LegacyBackups)} unverified legacy backup bundle(s) (may include OF). " +
                "New replacements track hashes only; no artwork copy. Refresh after edits or a game patch.";
        }
        catch (Exception ex)
        {
            if (epoch == _integrityEpoch) ToolsModIntegrityStatus.Text = "Integrity check unavailable: " + ex.Message;
            if(sync)throw;
        }
    }
    private async void ToolsCheckModIntegrity_Click(object sender, RoutedEventArgs e)
    {
        if (_uiBusyDepth == 0 && !_accessoryEditing) await RefreshModIntegrityAsync();
    }
    private async void ToolsUnlinkModIntegrity_Click(object sender, RoutedEventArgs e)
    {
        if (_uiBusyDepth != 0 || _accessoryEditing || ToolsModIntegrityList.SelectedItem is not IntegrityItem item) return;
        if (MessageBox.Show(this, "Archive this fully displaced mod record? Installed game files, backups and saved images will not be changed. Partial and installed groups are blocked.",
            "Unlink stale record", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        string player = GamePathBox.Text;
        SetUiBusy(true);
        try
        {
            if (!string.Equals(player, GamePathBox.Text, StringComparison.OrdinalIgnoreCase)) return;
            await Task.Run(() => item.Registry.Unlink(item.Row.Category, item.Row.Id));
            Status("Stale record archived. No game files changed.");
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Unlink blocked", MessageBoxButton.OK, MessageBoxImage.Warning); }
        finally { SetUiBusy(false); await RefreshModIntegrityAsync(); }
    }
    private async void ToolsCompactIntegritySources_Click(object sender,RoutedEventArgs e)
    {
        if(_uiBusyDepth!=0||_accessoryEditing||string.IsNullOrWhiteSpace(GamePathBox.Text))return;
        if(MessageBox.Show(this,"Delete generated copies of modified cards, accessories and Overframes, including saved editable layers? Export any artwork you want to keep first. Original backups, themes, manual projects, exports and installed game files remain unchanged. Automatic re-apply after a game patch may no longer be possible.",
            "Keep original backups only",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
        string player=GamePathBox.Text;
        SetUiBusy(true);
        try
        {
            var database=_database??throw new InvalidOperationException("Open the card catalog first.");
            var names=database.ListCardNamesForBackupCleanup();
            var result=await Task.Run(()=>
            {
                int copies=IntegrityRegistries(player).Sum(r=>r.CompactSavedSources());
                var of=new BackupService(_backupRoot).RemoveGeneratedOverframeCopies(names);
                return (copies,of.Applied,of.Stages);
            });
            int layers=database.ClearAllOfEditLayers();
            Status($"Removed {result.copies+result.Applied:N0} artwork copies, {result.Stages:N0} stage folders, {layers:N0} database layers.");
            MessageBox.Show(this,$"Removed {result.copies+result.Applied:N0} artwork copies, {result.Stages:N0} legacy stage folders and {layers:N0} database layers. Original backups and unknown files retained. Database free pages can be reused.",
                "Saved artwork cleanup",MessageBoxButton.OK,MessageBoxImage.Information);
        }
        catch(Exception ex){MessageBox.Show(this,ex.Message,"Cleanup unavailable",MessageBoxButton.OK,MessageBoxImage.Warning);}
        finally{SetUiBusy(false);}
    }

    private void ToolsOpenIntegritySources_Click(object sender, RoutedEventArgs e)
    {
        if (ToolsModIntegrityList.SelectedItem is not IntegrityItem item) return;
        string folder = item.Registry.SavedFolder;
        if (Directory.Exists(folder)) OpenPathInExplorer(folder);
    }
}
