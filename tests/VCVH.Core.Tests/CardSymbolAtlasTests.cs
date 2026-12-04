using VCVH.Core.Assets;
using SixLabors.ImageSharp;

namespace VCVH.Core.Tests;

public class CardSymbolAtlasTests
{
    [Fact]
    public void CoordinatesUseActualTextureHeight()
    {
        Assert.Equal(new Rectangle(40,1900,50,48),CardSymbolAtlas.ConvertRectangle(40,100,50,48,2048,2048));
        Assert.Throws<InvalidDataException>(()=>CardSymbolAtlas.ConvertRectangle(1000,100,50,48,1024,1024));
        Assert.Equal(new Rectangle(1,876,50,48),CardSymbolAtlas.ConvertRectangle(0.5f,100,50,48,1024,1024));
        Assert.Equal(new Rectangle(10,994,21,20),CardSymbolAtlas.ConvertRectangle(10.4f,10.4f,20.4f,20.0f,1024,1024));
        Assert.Equal(new Rectangle(0,1004,20,20),CardSymbolAtlas.ConvertRectangle(-0.0001f,0,20,20,1024,1024));
        Assert.Throws<InvalidDataException>(()=>CardSymbolAtlas.ConvertRectangle(float.NaN,0,20,20,1024,1024));
        Assert.Throws<InvalidDataException>(()=>CardSymbolAtlas.ConvertRectangle(-1,0,20,20,1024,1024));
        Assert.Throws<InvalidDataException>(()=>CardSymbolAtlas.ConvertRectangle(0,0,0,20,1024,1024));
    }
    [Theory]
    [InlineData("GUI_T_Icon1_Attr01","LIGHT","Attribute")]
    [InlineData("GUI_T_Icon1_Type18","Spellcaster","Monster type")]
    [InlineData("GUI_T_Icon1_Icon05","Quick-Play","Spell / Trap")]
    [InlineData("GUI_Icon_Rarity3","Ultra Rare","Rarity")]
    [InlineData("GUI_CardPicture_MarkerLinkOn_UR","Link arrow Up-Right (Active)","Link")]
    [InlineData("unknown","unknown","Other")]
    public void LabelsKnownSymbolsAndKeepsUnrecognizedKeys(string key,string label,string category)
    {
        Assert.Equal((label,category),CardSymbolAtlas.Describe(key));
    }
}
