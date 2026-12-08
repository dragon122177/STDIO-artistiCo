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
                // Exercise the actual runtime XAML templates in the packaged WPF process.
                var theme=VCVH.Core.Services.PersonalTheme.NeonIdol();theme.Validate();
                var visuals=new PersonalThemeVisuals();
                var tab=new System.Windows.Controls.TabItem{Header="Preview",Tag=visuals.For(theme,"CardArtTab","Card Art"),Template=PersonalThemeVisuals.ButtonTemplate};
                tab.ApplyTemplate();tab.Measure(new Size(400,300));tab.Arrange(new Rect(0,0,400,300));
                if(tab.Template.FindName("Frame",tab) is null||tab.Template.FindName("Ornaments",tab) is null||tab.Template.FindName("AnimatedIcon",tab) is not System.Windows.Controls.Image||tab.Template.FindName("AnimatedPopIcon",tab) is not System.Windows.Controls.Image)throw new InvalidDataException("Theme template failed to instantiate.");
                _=PersonalThemeVisuals.NavigationTemplate;
                Localization.Loc.Initialize(Localization.Loc.CreateDefault());
                if(!Localization.Loc.AvailableCultures.Contains("es-MX"))throw new InvalidDataException("Spanish locale missing.");
                var originalCulture=Localization.Loc.Culture;
                Localization.Loc.SetCulture("es-MX");
                if(Localization.Loc.T("options.language")!="Idioma"||!Localization.Loc.T("guide.anim_body").Contains("256"))throw new InvalidDataException("Spanish help locale invalid.");
                Localization.Loc.SetCulture(originalCulture);
                var layoutWindow=new MainWindow();
                layoutWindow.VerifyPersonalThemeLayout();
                DeckCaseStudioWindow.VerifyRendering(layoutWindow);
                File.WriteAllText(e.Args[1], $"PASS: {result.Cards} cards, {result.Frames} frames, read-only catalog and class database; full theme layout, navigation, selected editor, updater and classic recovery verified.");
                Shutdown(0);
            }
            catch (Exception ex)
            {
                try { File.WriteAllText(e.Args[1], ex.ToString()); } catch (IOException) { }
                Shutdown(1);
            }
            return;
        }
        // Log unexpected dispatcher/process failures without marking them handled.
        // Continuing after an unknown failure could corrupt an active edit.
        DispatcherUnhandledException+=(_,args)=>StartupDiagnostic.Save(args.Exception,"runtime");
        AppDomain.CurrentDomain.UnhandledException+=(_,args)=>
        {
            if(args.ExceptionObject is Exception ex)StartupDiagnostic.Save(ex,"fatal");
        };
        try
        {
            _session = StudioUpdater.Lock(AppContext.BaseDirectory);
            StudioUpdater.Recover(AppContext.BaseDirectory);
            PortableStorage.InitializeProcess(AppContext.BaseDirectory);
            try{TemporaryPreviewCleanup.Clean(PortableStorage.TempDirectory,DateTime.UtcNow);}
            catch(IOException ex){StartupDiagnostic.Save(ex,"cleanup");}
            catch(UnauthorizedAccessException ex){StartupDiagnostic.Save(ex,"cleanup");}
            try{PortableStorage.EnsureLauncher(AppContext.BaseDirectory);}
            catch(IOException ex){StartupDiagnostic.Save(ex,"portable");}
            catch(UnauthorizedAccessException ex){StartupDiagnostic.Save(ex,"portable");}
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
