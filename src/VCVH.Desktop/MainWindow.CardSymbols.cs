using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Png;
using VCVH.Core.Assets;
using VCVH.Core.Imaging;
using VCVH.Core.Game;
using VCVH.Core.Data;

namespace VCVH.Desktop;

public partial class MainWindow
{
    private CardSymbolAtlas? _cardSymbols;
    private bool _cardSymbolLoading;
    private int _cardSymbolGeneration;
    private byte[]? _cardSymbolPng;
    private (long Length,long Modified)? _cardAtlasStamp;
    private void InvalidateCardSymbols()
    {
        ++_cardSymbolGeneration;
        _cardSymbols?.Dispose();_cardSymbols=null;_cardSymbolPng=null;_cardAtlasStamp=null;
        if(CardSymbolList is not null)CardSymbolList.ItemsSource=null;
        if(CardSymbolPreview is not null)CardSymbolPreview.Source=null;
    }
    private async Task LoadCardSymbolsAsync(bool refresh=false,bool sync=false)
    {
        if(_cardSymbolLoading)return;
        if(string.IsNullOrWhiteSpace(GamePathBox.Text))
        {CardSymbolStatus.Text="Select an installation first.";return;}
        string path=GamePathBox.Text;
        int generation=++_cardSymbolGeneration;
        _cardSymbolLoading=true;
        CardSymbolStatus.Text="Reading the local sprite atlas…";
        try
        {
            var file=new FileInfo(GamePathLocator.ResolveUnity3dPath(path));
            var stamp=(file.Length,file.LastWriteTimeUtc.Ticks);
            if(!refresh&&_cardSymbols is not null&&_cardAtlasStamp==stamp)
            {
                CardSymbolStatus.Text=$"No atlas changes • {_cardSymbols.Symbols.Count:N0} symbols • {_cardSymbols.SkippedSymbols.Count:N0} skipped • Checked {DateTime.Now:g}.";
                CardSymbolStatus.ToolTip=string.Join(Environment.NewLine,_cardSymbols.SkippedSymbols.Take(20));
                return;
            }
            var atlas=await Task.Run(()=>CardSymbolAtlas.Load(path));
            if(generation!=_cardSymbolGeneration){atlas.Dispose();return;}
            file.Refresh();
            if(stamp!=(file.Length,file.LastWriteTimeUtc.Ticks))
            {atlas.Dispose();throw new IOException("Atlas changed during discovery. Retry after the update finishes.");}
            var previous=_cardSymbols;
            var delta=ResourceCatalogDelta.Compare(
                previous?.Symbols.Select(x=>("Symbol",x.Key))??Enumerable.Empty<(string,string)>(),
                atlas.Symbols.Select(x=>("Symbol",x.Key)));
            string summary=previous is null?"Initial atlas":$"+{delta.Added.Count:N0} new • {delta.Removed.Count:N0} removed";
            _cardSymbols=atlas;_cardAtlasStamp=stamp;previous?.Dispose();
            FilterCardSymbols();
            CardSymbolStatus.Text=$"{summary} | {atlas.Symbols.Count:N0} symbols • {atlas.SkippedSymbols.Count:N0} skipped • Checked {DateTime.Now:g}. Read-only.";
            CardSymbolStatus.ToolTip=string.Join(Environment.NewLine,atlas.SkippedSymbols.Take(20));
        }
        catch(Exception ex)
        {if(generation==_cardSymbolGeneration)CardSymbolStatus.Text="Atlas discovery failed: "+ex.Message;if(sync)throw;}
        finally{_cardSymbolLoading=false;}
    }
    private async void CardSymbolsRefresh_Click(object sender,RoutedEventArgs e)=>await LoadCardSymbolsAsync();
    private async void CardSymbolsFullScan_Click(object sender,RoutedEventArgs e)=>await LoadCardSymbolsAsync(true);
    private void CardSymbolFilter_Changed(object sender,TextChangedEventArgs e)=>FilterCardSymbols();
    private void FilterCardSymbols()
    {
        if(CardSymbolList is null||CardSymbolSearch is null)return;
        CardSymbolList.ItemsSource=_cardSymbols?.Symbols.Where(x=>x.Matches(CardSymbolSearch.Text.Trim())).ToArray();
    }
    private void CardSymbolSelection_Changed(object sender,SelectionChangedEventArgs e)
    {
        _cardSymbolPng=null;
        if(CardSymbolPreview is null||CardSymbolDetail is null)return;
        CardSymbolPreview.Source=null;
        if(_cardSymbols is null||CardSymbolList.SelectedItem is not CardSymbol symbol)return;
        try
        {
            using var pixels=_cardSymbols.Extract(symbol);
            using var stream=new MemoryStream();pixels.Save(stream,new PngEncoder());
            _cardSymbolPng=stream.ToArray();
            using var source=new MemoryStream(_cardSymbolPng);
            var bitmap=new BitmapImage();bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;
            bitmap.StreamSource=source;bitmap.EndInit();bitmap.Freeze();
            CardSymbolPreview.Source=bitmap;
            CardSymbolDetail.Text=$"{symbol.Label}\n{symbol.Key}\n{symbol.Size} · X {symbol.X}, Y {symbol.Y}";
        }
        catch(Exception ex){CardSymbolDetail.Text="Preview failed: "+ex.Message;}
    }
    private void CardSymbolExport_Click(object sender,RoutedEventArgs e)
    {
        if(_cardSymbolPng is null||CardSymbolList.SelectedItem is not CardSymbol symbol)return;
        var dialog=new SaveFileDialog{Filter="PNG (*.png)|*.png",FileName=ImagePreparation.Slugify(symbol.Key)+".png"};
        if(dialog.ShowDialog(this)!=true)return;
        try{File.WriteAllBytes(dialog.FileName,_cardSymbolPng);}
        catch(Exception ex){CardSymbolStatus.Text="Export failed: "+ex.Message;}
    }
}
