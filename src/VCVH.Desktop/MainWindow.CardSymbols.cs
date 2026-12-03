using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Png;
using VCVH.Core.Assets;
using VCVH.Core.Imaging;

namespace VCVH.Desktop;

public partial class MainWindow
{
    private CardSymbolAtlas? _cardSymbols;
    private bool _cardSymbolLoading;
    private int _cardSymbolGeneration;
    private byte[]? _cardSymbolPng;
    private void InvalidateCardSymbols()
    {
        ++_cardSymbolGeneration;
        _cardSymbols?.Dispose();_cardSymbols=null;_cardSymbolPng=null;
        if(CardSymbolList is not null)CardSymbolList.ItemsSource=null;
        if(CardSymbolPreview is not null)CardSymbolPreview.Source=null;
    }
    private async Task LoadCardSymbolsAsync(bool refresh=false)
    {
        if(_cardSymbolLoading||(!refresh&&_cardSymbols is not null))return;
        if(string.IsNullOrWhiteSpace(GamePathBox.Text))
        {CardSymbolStatus.Text="Select an installation first.";return;}
        string path=GamePathBox.Text;
        int generation=++_cardSymbolGeneration;
        _cardSymbolLoading=true;
        CardSymbolStatus.Text="Reading the local sprite atlas…";
        try
        {
            var atlas=await Task.Run(()=>CardSymbolAtlas.Load(path));
            if(generation!=_cardSymbolGeneration){atlas.Dispose();return;}
            _cardSymbols?.Dispose();_cardSymbols=atlas;
            FilterCardSymbols();
            CardSymbolStatus.Text=$"{atlas.Symbols.Count:N0} symbols detected. Read-only.";
        }
        catch(Exception ex)
        {if(generation==_cardSymbolGeneration)CardSymbolStatus.Text="Atlas discovery failed: "+ex.Message;}
        finally{_cardSymbolLoading=false;}
    }
    private async void CardSymbolsRefresh_Click(object sender,RoutedEventArgs e)=>await LoadCardSymbolsAsync(true);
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
