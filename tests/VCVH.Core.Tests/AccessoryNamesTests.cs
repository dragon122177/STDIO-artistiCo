using System.IO.Compression;
using System.Text;
using VCVH.Core.Data;

namespace VCVH.Core.Tests;

public class AccessoryNamesTests
{
    [Theory]
    [InlineData("1072008","a98dfbef")]
    [InlineData("1000001","c87857d0")]
    public void ItemHashMatchesKnownKeys(string id,string key)=>Assert.Equal(key,AccessoryNames.ItemKey(id));

    [Fact]
    public void ReadsRawAndCompressedNameTable()
    {
        var data=new byte[]{0x82,0xa8}.Concat(Encoding.UTF8.GetBytes("a98dfbef"))
            .Concat(new byte[]{0xa5}).Concat(Encoding.UTF8.GetBytes("Yummy"))
            .Concat(new byte[]{0xa5}).Concat(Encoding.UTF8.GetBytes("_meta"))
            .Concat(new byte[]{0x91,0x01}).ToArray();
        Assert.Equal("Yummy",Assert.Single(AccessoryNames.Decode(data)).Value);
        using var wrapped=new MemoryStream();
        wrapped.Write("YDLZ"u8);wrapped.Write(new byte[4]);
        using(var z=new ZLibStream(wrapped,CompressionMode.Compress,true))z.Write(data);
        Assert.Equal("Yummy",Assert.Single(AccessoryNames.Decode(wrapped.ToArray())).Value);
    }

    [Fact]
    public void SearchUsesTranslatedNamesAndIdsWithEnglishFallback()
    {
        var group=new AccessoryGroup("Sleeve TCG","1072008",Array.Empty<AccessoryTexture>())
        { Names=new Dictionary<string,string>{{"en-us","Yummy"},{"ja-jp","ヤミー"}} };
        Assert.True(group.Matches("yUm"));
        Assert.True(group.Matches("ヤミ"));
        Assert.True(group.Matches("1072008"));
        Assert.Equal("ヤミー",group.InLanguage("ja-jp").Label);
        Assert.Equal("Yummy",group.InLanguage("es-es").Label);
        Assert.Equal("Sleeve TCG 1072008",(group with { Names=new Dictionary<string,string>() }).InLanguage("en-us").Label);
    }
}
