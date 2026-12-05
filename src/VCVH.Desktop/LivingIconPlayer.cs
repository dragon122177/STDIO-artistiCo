using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using VCVH.Core.Services;
using VCVH.Core.Imaging;

namespace VCVH.Desktop;

// One dispatcher per active themed window, never one per icon. At most one
// sequence plays; at most two decoded sequences are retained (12 MiB pixels).
internal sealed class LivingIconPlayer : IDisposable
{
    private readonly Window _owner;
    private readonly TabItem[] _tabs;
    private readonly DispatcherTimer _timer;
    private readonly Stopwatch _clock=Stopwatch.StartNew();
    private readonly Dictionary<string,BitmapSource[]> _cache=new();
    private TabItem? _active;
    private string? _key;
    private Image? _overlay,_original;
    private BitmapSource[]? _frames;
    private long _start,_nextIdle;
    private int _round,_last=-1,_epoch;
    private bool _loading,_disposed,_hover;
    public LivingIconPlayer(Window owner,IEnumerable<TabItem> tabs)
    {
        _owner=owner;_tabs=tabs.ToArray();
        _timer=new DispatcherTimer(DispatcherPriority.Background,owner.Dispatcher){Interval=TimeSpan.FromMilliseconds(66)};
        _timer.Tick+=Tick;
        owner.Activated+=Activated;owner.Deactivated+=Deactivated;owner.Closed+=Closed;owner.StateChanged+=Activated;owner.IsVisibleChanged+=VisibilityChanged;
        foreach(var tab in _tabs){tab.PreviewMouseLeftButtonDown+=Click;tab.MouseEnter+=PointerChanged;tab.MouseLeave+=PointerChanged;}
        Refresh();
    }
    public void Refresh()
    {
        if(_disposed)return;
        if(_owner.IsActive&&_owner.IsVisible&&_owner.WindowState!=WindowState.Minimized&&
            _tabs.Any(t=>t.Tag is PersonalThemeVisuals.Visual v&&(v.IdleFrames.Length>0||v.HoverFrames.Length>0)))
        {if(!_timer.IsEnabled){_nextIdle=_clock.ElapsedMilliseconds+1000;_timer.Start();}}
        else{_timer.Stop();Reset();}
    }
    private void Activated(object? sender,EventArgs e)=>Refresh();
    private void VisibilityChanged(object sender,DependencyPropertyChangedEventArgs e)=>Refresh();
    private void PointerChanged(object sender,MouseEventArgs e){if(_timer.IsEnabled)_timer.Interval=TimeSpan.FromMilliseconds(66);}
    private void Deactivated(object? sender,EventArgs e){_timer.Stop();Reset();_cache.Clear();}
    private void Closed(object? sender,EventArgs e)=>Dispose();
    private void Click(object sender,MouseButtonEventArgs e)
    {
        if(sender is TabItem t&&t.IsEnabled&&t.Tag is PersonalThemeVisuals.Visual{ClickFeedback:true}&&t.Template?.FindName("Frame",t) is Border frame)
            frame.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(.78,1,TimeSpan.FromMilliseconds(110)){FillBehavior=FillBehavior.Stop});
    }
    private bool Visible(TabItem tab)
    {
        if(!tab.IsVisible||!tab.IsEnabled||tab.ActualWidth<=1||tab.ActualHeight<=1)return false;
        try
        {
            for(DependencyObject? parent=VisualTreeHelper.GetParent(tab);parent is not null;parent=VisualTreeHelper.GetParent(parent))
                if(parent is ScrollContentPresenter viewport)
                {
                    var bounds=tab.TransformToAncestor(viewport).TransformBounds(new Rect(0,0,tab.ActualWidth,tab.ActualHeight));
                    if(!bounds.IntersectsWith(new Rect(0,0,viewport.ActualWidth,viewport.ActualHeight)))return false;
                }
            return true;
        }
        catch(InvalidOperationException){return false;}
    }
    private void Reset()
    {
        _epoch++;_active=null;_key=null;_frames=null;_last=-1;
        if(_overlay is not null){_overlay.Source=null;_overlay.Visibility=Visibility.Collapsed;}
        _original?.ClearValue(UIElement.OpacityProperty);_overlay=null;_original=null;
    }
    private static BitmapSource[] Decode(string[] files)
    {
        if(files.Length is <2 or >24)throw new InvalidDataException("Invalid icon sequence.");
        var frames=new BitmapSource[files.Length];
        for(int i=0;i<files.Length;i++)
        {
            if(!PersonalTheme.ValidAsset(files[i]))throw new InvalidDataException("Invalid icon frame.");
            string path=Path.Combine(PersonalThemeVisuals.Assets,files[i]);
            if(new FileInfo(path).Length>2*1024*1024)throw new InvalidDataException("Icon frame too large.");
            var info=SafeImage.Identify(path);
            if(info.Width>256||info.Height>256||info.Width<1||info.Height<1)throw new InvalidDataException("Icon frame exceeds 256 pixels.");
            var bmp=new BitmapImage();bmp.BeginInit();bmp.CacheOption=BitmapCacheOption.OnLoad;
            using(var stream=File.OpenRead(path)){bmp.StreamSource=stream;bmp.EndInit();}
            bmp.Freeze();frames[i]=bmp;
        }
        return frames;
    }
    private async void Tick(object? sender,EventArgs e)
    {
        if(_disposed)return;
        if(!_owner.IsActive||!_owner.IsVisible||_owner.WindowState==WindowState.Minimized){_timer.Stop();Reset();return;}
        try
        {
            long now=_clock.ElapsedMilliseconds;
            var pointed=_tabs.FirstOrDefault(t=>t.IsMouseOver&&Visible(t));
            TabItem? target=null;bool hover=false;
            if(pointed is not null)
            {
                if(pointed.Tag is PersonalThemeVisuals.Visual pv&&pv.HoverFrames.Length>0){target=pointed;hover=true;}
            }
            else if(_active is not null&&!_hover&&Visible(_active)&&_active.Tag is PersonalThemeVisuals.Visual idleVisual&&(!(_active.IsSelected&&idleVisual.HasSelectedArt))&&(_loading||now-_start<Math.Ceiling(idleVisual.IdleFrames.Length*1000d/idleVisual.IdleFps)))target=_active;
            else if(now>=_nextIdle)
            {
                var candidates=_tabs.Where(t=>Visible(t)&&t.Tag is PersonalThemeVisuals.Visual v&&v.IdleFrames.Length>0&&!(t.IsSelected&&v.HasSelectedArt)).ToArray();
                if(candidates.Length>0)target=candidates[(_round++&int.MaxValue)%candidates.Length];
                _nextIdle=now+6000;
            }
            if(target?.Tag is not PersonalThemeVisuals.Visual visual){if(_active is not null){Reset();_nextIdle=now+5000;}_timer.Interval=TimeSpan.FromMilliseconds(250);return;}
            _timer.Interval=TimeSpan.FromMilliseconds(66);
            string[] files=hover?visual.HoverFrames:visual.IdleFrames;
            string key=string.Join("|",files);
            if(files.Length==0){Reset();return;}
            if(target!=_active||key!=_key||hover!=_hover)
            {
                if(_loading)return;
                Reset();_active=target;_key=key;_hover=hover;_start=now;
                if(!_cache.TryGetValue(key,out _frames))
                {
                    int epoch=_epoch;_loading=true;
                    try
                    {
                        var decoded=await Task.Run(()=>Decode(files));
                        if(_disposed||epoch!=_epoch||!_owner.IsActive||!Visible(target)||(hover&&!target.IsMouseOver)){if(epoch==_epoch)Reset();return;}
                        if(_cache.Count>=2)_cache.Remove(_cache.Keys.First());
                        _cache[key]=decoded;_frames=decoded;_start=_clock.ElapsedMilliseconds;
                    }
                    catch{if(epoch==_epoch){_frames=null;_nextIdle=_clock.ElapsedMilliseconds+6000;}return;}
                    finally{_loading=false;}
                }
            }
            if(_frames is null||_active is null)return;
            // An idle sequence is preemptible; hover stays on its last frame unless loop is enabled.
            int fps=hover?visual.HoverFps:visual.IdleFps;
            long index=Math.Max(0,(_clock.ElapsedMilliseconds-_start)*fps/1000);
            int n=(!hover||!visual.HoverLoop)?(int)Math.Min(index,_frames.Length-1):(int)(index%_frames.Length);
            if(hover&&!visual.HoverLoop&&index>=_frames.Length)_timer.Interval=TimeSpan.FromMilliseconds(250);
            string overlayName=visual.PopOut?"AnimatedPopIcon":"AnimatedIcon",originalName=visual.PopOut?"PopIcon":"Icon";
            var overlay=target.Template?.FindName(overlayName,target) as Image;
            var original=target.Template?.FindName(originalName,target) as Image;
            if(overlay is null||original is null)return;
            if(_overlay!=overlay){if(_overlay is not null){_overlay.Source=null;_overlay.Visibility=Visibility.Collapsed;}_original?.ClearValue(UIElement.OpacityProperty);_overlay=overlay;_original=original;_last=-1;}
            if(n!=_last){overlay.Source=_frames[n];overlay.Visibility=Visibility.Visible;original.Opacity=0;_last=n;}
        }
        catch{Reset();_nextIdle=_clock.ElapsedMilliseconds+6000;}
    }
    public void Dispose()
    {
        if(_disposed)return;_disposed=true;_timer.Stop();_timer.Tick-=Tick;Reset();_cache.Clear();
        _owner.Activated-=Activated;_owner.Deactivated-=Deactivated;_owner.Closed-=Closed;_owner.StateChanged-=Activated;_owner.IsVisibleChanged-=VisibilityChanged;
        foreach(var tab in _tabs){tab.PreviewMouseLeftButtonDown-=Click;tab.MouseEnter-=PointerChanged;tab.MouseLeave-=PointerChanged;}
    }
}
