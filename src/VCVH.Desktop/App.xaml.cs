using System.IO;
using System.Windows;
using VCVH.Core.Data;

namespace VCVH.Desktop;

public partial class App : Application
{
    private FileStream? _session;
    protected override void OnExit(ExitEventArgs e)
    {
        _session?.Dispose();
        base.OnExit(e);
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args.Length == 3 && e.Args[0] == "--install-update")
        {
            Shutdown(StudioUpdater.Install(e.Args[1], e.Args[2]));
            return;
        }
        if (e.Args.Length == 2 && e.Args[0] == "--package-check")
        {
            try
            {
                var result = PackageHealth.Check(AppContext.BaseDirectory);
                File.WriteAllText(e.Args[1], $"PASS: {result.Cards} cards, {result.Frames} frames, read-only catalog and class database.");
                Shutdown(0);
            }
            catch (Exception ex)
            {
                try { File.WriteAllText(e.Args[1], ex.ToString()); } catch (IOException) { }
                Shutdown(1);
            }
            return;
        }
        try
        {
            _session = StudioUpdater.Lock(AppContext.BaseDirectory);
            StudioUpdater.Recover(AppContext.BaseDirectory);
            PackageHealth.CheckRequiredFiles(AppContext.BaseDirectory);
            Localization.Loc.Initialize(Localization.Loc.CreateDefault());
            MainWindow = new MainWindow();
            MainWindow.Show();
            // Only normal startup after a successful installation, never package-check.
            try { VCVH.Core.Services.UpdateFiles.CleanupCompletedUpdates(AppContext.BaseDirectory); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        catch (Exception ex)
        {
            var diagnostic = StartupDiagnostic.Save(ex);
            MessageBox.Show("VCVH Studio Art: " + ex.Message + "\n\n" + diagnostic, "VCVH Studio Art", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }
}
