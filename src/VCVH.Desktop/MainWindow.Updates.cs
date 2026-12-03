using System.Windows;

namespace VCVH.Desktop;

public partial class MainWindow
{
    private bool _checkingUpdates, _installingUpdate;
    private void InitializeUpdates()
    {
        Closing += (_, e) => { if (_installingUpdate) e.Cancel = true; };
        Loaded += async (_, _) => { await Task.Delay(1500); await CheckUpdate(false); };
    }

    private async void Update_Click(object sender, RoutedEventArgs e) => await CheckUpdate(true);

    private async Task CheckUpdate(bool manual)
    {
        if (_checkingUpdates || _installingUpdate || !IsLoaded || _uiBusyDepth != 0) return;
        _checkingUpdates = true;
        UpdateButton.IsEnabled = false;
        try
        {
            var candidate = await StudioUpdater.Find();
            UpdateButton.Content = candidate == null ? "Check for updates" : $"Update to {candidate.Version}";
            if (!manual) return;
            if (candidate == null) { MessageBox.Show(this, "No newer verified release is available.", "VCVH Studio Art"); return; }
            if (_uiBusyDepth != 0 || OwnedWindows.Count > 0) return;
            if (MessageBox.Show(this, $"Install version {candidate.Version} from GitHub? Save your work first. The studio will restart. Existing catalog, user data, frames and backups are preserved.",
                "VCVH Studio Art", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            _installingUpdate = true;
            SetUiBusy(true);
            Status("Downloading update … 0%");
            var work = await StudioUpdater.Stage(candidate, new Progress<int>(p => Status($"Downloading update … {p}%")));
            Status("Verifying update and preparing restart …");
            await StudioUpdater.StartInstaller(work);
            _installingUpdate = false;
            Application.Current.Shutdown();
        }
        catch (Exception ex) { if (manual) MessageBox.Show(this, ex.Message, "Update unavailable", MessageBoxButton.OK, MessageBoxImage.Warning); }
        finally
        {
            if (_installingUpdate) { _installingUpdate = false; SetUiBusy(false); }
            _checkingUpdates = false;
            UpdateButton.IsEnabled = true;
        }
    }
}
