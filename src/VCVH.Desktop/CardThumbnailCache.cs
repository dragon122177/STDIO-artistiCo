using SixLabors.ImageSharp.Processing;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VCVH.Core.Assets;
using VCVH.Core.Game;
using VCVH.Core.Imaging;
using VCVH.Core.Models;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.PixelFormats;
using ImageSharpImage = SixLabors.ImageSharp.Image;

namespace VCVH.Desktop;

/// <summary>
/// Loads and caches small card-art previews for thumbnail list views.
/// Over-frame (704×1024 / <see cref="CardRecord.IsOverframe"/>) thumbs show the full
/// foil-flattened canvas so overflow outside the art hole is visible.
/// Missing/unreadable bundles resolve to <see cref="Placeholder"/> without throwing.
/// </summary>
internal sealed class CardThumbnailCache : IDisposable
{
    private readonly CardArtBundleService _bundles = new();
    private const int MaxEntries=384;
    private readonly object _cacheLock=new();
    private readonly Dictionary<string,(ImageSource Image,LinkedListNode<string> Node)> _cache=new(StringComparer.Ordinal);
    private readonly LinkedList<string> _order=new();
    private long _epoch;
    private int _active,_disposed;
    private long _hits,_misses;
    public (int Count,int Active,long Hits,long Misses) Metrics
    {
        get{lock(_cacheLock)return (_cache.Count,Volatile.Read(ref _active),_hits,_misses);}
    }
    public void Clear(){lock(_cacheLock){_epoch++;_cache.Clear();_order.Clear();}}
    private bool Lookup(string key,out ImageSource image)
    {
        lock(_cacheLock)
        {
            if(_cache.TryGetValue(key,out var entry))
            {
                _order.Remove(entry.Node);_order.AddLast(entry.Node);_hits++;
                image=entry.Image;return true;
            }
            image=_placeholder;return false;
        }
    }
    private void Remove(string key)
    {
        if(_cache.Remove(key,out var entry))_order.Remove(entry.Node);
    }
    private readonly SemaphoreSlim _gate = new(3);
    private readonly ImageSource _placeholder;

    public CardThumbnailCache()
    {
        _placeholder = CreatePlaceholder();
    }

    public ImageSource Placeholder => _placeholder;

    /// <summary>
    /// Cache key includes an OF marker so normal illustration thumbs and full-canvas
    /// OF thumbs never collide when a card's over-frame state changes.
    /// </summary>
    public static string CacheKey(CardRecord card) =>
        $"{card.Id}\u001f{card.Bundle}\u001f{(card.IsOverframe ? "of" : "n")}";

    public bool TryGet(CardRecord card, out ImageSource image)
    {
        if (Lookup(CacheKey(card), out var hit))
        {
            image = hit;
            return true;
        }

        image = _placeholder;
        return false;
    }

    public void Invalidate(CardRecord card)
    {
        // Drop both OF and normal keys — apply/restore may flip IsOverframe.
        lock(_cacheLock){_epoch++;Remove($"{card.Id}\u001f{card.Bundle}\u001fof");Remove($"{card.Id}\u001f{card.Bundle}\u001fn");}
    }

    public async Task<ImageSource> GetOrLoadAsync(string? gamePath,CardRecord card,CancellationToken cancellationToken=default)
    {
        if(Volatile.Read(ref _disposed)!=0)return _placeholder;
        var key=CacheKey(card);
        long epoch;lock(_cacheLock)epoch=_epoch;
        if(Lookup(key,out var hit))return hit;
        if(string.IsNullOrWhiteSpace(gamePath)||string.IsNullOrWhiteSpace(card.Bundle))return _placeholder;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        Interlocked.Increment(ref _active);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if(Volatile.Read(ref _disposed)!=0)return _placeholder;
            if(Lookup(key,out hit))return hit;
            lock(_cacheLock)_misses++;
            var bmp=await Task.Run(()=>
            {
                var path=BundlePathResolver.ResolveExistingBundlePath(gamePath,card.Bundle);
                using var source=_bundles.DecodeCardArtPreview(path);
                cancellationToken.ThrowIfCancellationRequested();
                bool of=card.IsOverframe||OverFrameAutoArtComposer.IsOverFrameTextureSize(source.Width,source.Height);
                using var image=of?OverFrameAutoArtComposer.FlattenFoilMaskForPreview(source):source.Clone();
                int width=!of&&CardArtTextureSizes.Classify(image.Width,image.Height)==CardArtSizeKind.Pendulum?72:96;
                int height=Math.Max(1,(int)Math.Round(image.Height*(double)width/image.Width));
                image.Mutate(ctx=>ctx.Resize(width,height,KnownResamplers.Lanczos3));
                return PreviewBitmap.FromRgba(image);
            },cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            lock(_cacheLock)
            {
                if(epoch==_epoch&&_disposed==0)
                {
                    Remove(key);_cache[key]=(bmp,_order.AddLast(key));
                    while(_cache.Count>MaxEntries)Remove(_order.First!.Value);
                }
            }
            return bmp;
        }
        catch(OperationCanceledException){throw;}
        catch{return _placeholder;}
        finally{Interlocked.Decrement(ref _active);_gate.Release();}
    }

    private static ImageSource CreatePlaceholder()
    {
        const int w = 72;
        const int h = 104;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(
                new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x12, 0x16, 0x1A)),
                new Pen(new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x3A, 0x46, 0x52)), 1),
                new System.Windows.Rect(0.5, 0.5, w - 1, h - 1));
        }

        var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(visual);
        bmp.Freeze();
        return bmp;
    }

    public void Dispose()
    {
        Interlocked.Exchange(ref _disposed,1);Clear();
        // In-flight reads own independent bundle sessions. Do not dispose a semaphore
        // while an already running worker may still release it.
        _bundles.Dispose();
    }
}
