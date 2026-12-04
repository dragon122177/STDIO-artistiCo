using System.Collections.Concurrent;
using System.Text.Json;

namespace VCVH.Core.Data;

public sealed record CardBundleIndexEntry(long Length,long Modified,int[] ArtIds,
    byte[]? Indx=null,byte[]? Name=null,byte[]? Desc=null,byte[]? Prop=null);
public static class CardBundleIndex
{
    public static bool Matches(CardBundleIndexEntry? entry,long length,long modified)=>
        entry is not null&&entry.Length==length&&entry.Modified==modified&&entry.ArtIds is not null&&
        entry.ArtIds.All(id=>id>0);
    public static Dictionary<string,CardBundleIndexEntry> Load(string path)
    {
        try
        {
            if(File.Exists(path))
            {
                using var stream=File.OpenRead(path);
                if(stream.Length>256L*1024*1024)throw new InvalidDataException("Card index exceeds limit.");
                var saved=JsonSerializer.Deserialize<Dictionary<string,CardBundleIndexEntry>>(stream);
                if(saved is not null)return new(saved,StringComparer.OrdinalIgnoreCase);
            }
        }
        catch(IOException){}
        catch(JsonException){}
        catch(UnauthorizedAccessException){}
        return new(StringComparer.OrdinalIgnoreCase);
    }
    public static void Save(string path,Dictionary<string,CardBundleIndexEntry> entries)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            using(var stream=new FileStream(temp,FileMode.CreateNew))JsonSerializer.Serialize(stream,entries);
            File.Move(temp,path,true);
        }
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
}
public sealed partial class CardCatalogExtractor
{
    private (Dictionary<string,CardBundleIndexEntry> Entries,int Scanned,int Cached) ScanCardIndex(
        IReadOnlyList<string> files,string cache,IProgress<string>? progress,CancellationToken token)
    {
        var old=CardBundleIndex.Load(cache);
        var next=new ConcurrentDictionary<string,CardBundleIndexEntry>(StringComparer.OrdinalIgnoreCase);
        int scanned=0,cached=0,checkedCount=0,unreadable=0;
        Parallel.ForEach(files,new ParallelOptions{CancellationToken=token,MaxDegreeOfParallelism=Math.Clamp(Environment.ProcessorCount/2,1,4)},
            ()=>new ScanWorker(_classDataPath),(path,_,worker)=>
            {
                try
                {
                    var stamp=new FileInfo(path);long length=stamp.Length,modified=stamp.LastWriteTimeUtc.Ticks;
                    if(old.TryGetValue(path,out var prior)&&CardBundleIndex.Matches(prior,length,modified))
                    {next[path]=prior;Interlocked.Increment(ref cached);}
                    else
                    {
                        var payload=new CardDataPayloads();
                        var arts=new ConcurrentDictionary<int,string>();var artPaths=new ConcurrentDictionary<int,string>();
                        bool data=IsCardDataSizeCandidate(length),illust=IsIllustrationSizeCandidate(length);
                        if(data||illust)TryCollectFromBundle(worker,path,data,illust,payload,arts,artPaths,null);
                        stamp.Refresh();
                        if(stamp.Length!=length||stamp.LastWriteTimeUtc.Ticks!=modified)throw new IOException("Bundle changed during inspection.");
                        next[path]=new(length,modified,arts.Keys.Order().ToArray(),payload.Indx,payload.Name,payload.Desc,payload.Prop);
                        Interlocked.Increment(ref scanned);
                    }
                }
                catch(Exception ex) when(ex is not OperationCanceledException and not OutOfMemoryException)
                {
                    Interlocked.Increment(ref unreadable);
                    // Do not remove an existing card or data table merely because a changed
                    // bundle temporarily failed to read. Keep the old stamp so it is retried.
                    if(old.TryGetValue(path,out var previous)&&previous is not null&&previous.ArtIds is not null)next[path]=previous;
                }
                int n=Interlocked.Increment(ref checkedCount);
                if(n%2000==0||n==files.Count)progress?.Report($"Checking card index {n:N0}/{files.Count:N0}: {scanned:N0} new/changed, {cached:N0} reused, {unreadable:N0} unreadable.");
                return worker;
            },worker=>worker.Dispose());
        token.ThrowIfCancellationRequested();
        // A previously recognized data table failing a changed read must not be
        // mixed with new encrypted tables from a different game build.
        foreach(var pair in next)
        {
            var entry=pair.Value;
            if(entry.Indx is null&&entry.Name is null&&entry.Desc is null&&entry.Prop is null)continue;
            var file=new FileInfo(pair.Key);
            if(!CardBundleIndex.Matches(entry,file.Length,file.LastWriteTimeUtc.Ticks))
                throw new IOException("A card data table changed but could not be read. Existing catalog preserved.");
        }
        return (new Dictionary<string,CardBundleIndexEntry>(next,StringComparer.OrdinalIgnoreCase),scanned,cached);
    }
}
