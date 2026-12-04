using System.IO;
using System.Windows.Threading;
using VCVH.Core.Game;

namespace VCVH.Desktop;

public partial class MainWindow
{
    private readonly List<FileSystemWatcher> _resourceWatchers=new();
    private DispatcherTimer? _resourceChangeTimer;
    private int _resourceChanged;
    private void StartResourceChangeWatch(string path)
    {
        StopResourceChangeWatch();
        if(string.IsNullOrWhiteSpace(path))return;
        try
        {
            WatchResourceFolder(BundlePathResolver.GetLocalDataRoot(path),"*",true);
            WatchResourceFolder(BundlePathResolver.GetStreamingAssetsRoot(path),"*",true);
            var atlas=GamePathLocator.ResolveUnity3dPath(path);
            WatchResourceFolder(Path.GetDirectoryName(atlas)!,Path.GetFileName(atlas),false);
            _resourceChangeTimer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(3)};
            _resourceChangeTimer.Tick+=(_,_)=>{
                if(Interlocked.Exchange(ref _resourceChanged,0)==0)return;
                // Observe only: writes can also be local edits or a download still in progress.
                if(_accessoryScan is null&&!_accessoryEditing&&AccessoryStatusText is not null)
                    AccessoryStatusText.Text="Resource files changed. Click Find new resources when the game update finishes.";
                if(!_cardSymbolLoading&&CardSymbolStatus is not null)
                    CardSymbolStatus.Text="Resource files changed. Find new resources, or reopen this tab to check the atlas.";
                if(ToolsUpdateDbStatusText is not null&&_uiBusyDepth==0)
                    ToolsUpdateDbStatusText.Text="Resource files changed. Refresh the card catalog after the update finishes.";
            };
            _resourceChangeTimer.Start();
        }
        catch { StopResourceChangeWatch(); } // manual and on-open scanning remain available
    }
    private void WatchResourceFolder(string directory,string filter,bool recursive)
    {
        if(!Directory.Exists(directory))return;
        var watcher=new FileSystemWatcher(directory,filter){IncludeSubdirectories=recursive,
            NotifyFilter=NotifyFilters.FileName|NotifyFilters.DirectoryName|NotifyFilters.LastWrite|NotifyFilters.Size};
        void Mark(object? sender,FileSystemEventArgs e)=>Interlocked.Exchange(ref _resourceChanged,1);
        watcher.Changed+=Mark;watcher.Created+=Mark;watcher.Deleted+=Mark;watcher.Renamed+=Mark;
        watcher.Error+=(_,_)=>Interlocked.Exchange(ref _resourceChanged,1);
        _resourceWatchers.Add(watcher);watcher.EnableRaisingEvents=true;
    }
    private void StopResourceChangeWatch()
    {
        _resourceChangeTimer?.Stop();_resourceChangeTimer=null;
        foreach(var watcher in _resourceWatchers)watcher.Dispose();
        _resourceWatchers.Clear();Interlocked.Exchange(ref _resourceChanged,0);
    }
}
