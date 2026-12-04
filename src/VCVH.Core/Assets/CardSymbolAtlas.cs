using System.Text.RegularExpressions;
using AssetsTools.NET;
using AssetsTools.NET.Extra;
using AssetsTools.NET.Texture;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using VCVH.Core.Game;

namespace VCVH.Core.Assets;

public sealed record CardSymbol(string Key,string Label,string Category,int X,int Y,int Width,int Height)
{
    public string Size=>$"{Width}×{Height}";
    public bool Matches(string query)=>string.IsNullOrWhiteSpace(query)||
        Key.Contains(query,StringComparison.OrdinalIgnoreCase)||
        Label.Contains(query,StringComparison.OrdinalIgnoreCase)||
        Category.Contains(query,StringComparison.OrdinalIgnoreCase);
}

public sealed class CardSymbolAtlas : IDisposable
{
    public IReadOnlyList<CardSymbol> Symbols { get; }
    private readonly Image<Rgba32> _pixels;
    public IReadOnlyList<string> SkippedSymbols { get; }
    private CardSymbolAtlas(Image<Rgba32> pixels,IReadOnlyList<CardSymbol> symbols,IReadOnlyList<string> skipped)
    { _pixels=pixels;Symbols=symbols;SkippedSymbols=skipped; }

    public static Rectangle ConvertRectangle(float x,float y,float width,float height,int atlasWidth,int atlasHeight)
    {
        // Unity's Rect uses floats. Round the two edges, not the origin and
        // width independently, to avoid accumulating a one-pixel offset.
        // Only tolerate tiny float noise at the atlas boundary.
        const double epsilon=0.01;
        double right=(double)x+width,top=(double)y+height;
        if(atlasWidth<=0||atlasHeight<=0||!float.IsFinite(x)||!float.IsFinite(y)||
            !float.IsFinite(width)||!float.IsFinite(height)||width<=0||height<=0||
            x< -epsilon||y< -epsilon||right>atlasWidth+epsilon||top>atlasHeight+epsilon)
            throw new InvalidDataException($"Invalid atlas rectangle ({x:R}, {y:R}, {width:R}, {height:R}) on {atlasWidth}×{atlasHeight}.");
        int left=(int)Math.Round(Math.Clamp((double)x,0,atlasWidth),MidpointRounding.AwayFromZero);
        int bottom=(int)Math.Round(Math.Clamp((double)y,0,atlasHeight),MidpointRounding.AwayFromZero);
        int endX=(int)Math.Round(Math.Clamp(right,0,atlasWidth),MidpointRounding.AwayFromZero);
        int endY=(int)Math.Round(Math.Clamp(top,0,atlasHeight),MidpointRounding.AwayFromZero);
        if(endX<=left||endY<=bottom)throw new InvalidDataException("Atlas rectangle rounds to an empty pixel region.");
        return new(left,atlasHeight-endY,endX-left,endY-bottom);
    }

    public static (string Label,string Category) Describe(string key)
    {
        var match=Regex.Match(key,@"^GUI_T_Icon1_(Attr|Type|Icon)(\d+)(_Ruby)?$");
        if(match.Success&&int.TryParse(match.Groups[2].Value,out int i))
        {
            string[] attributes=["","LIGHT","DARK","WATER","FIRE","EARTH","WIND","DIVINE","Spell","Trap"];
            string[] types=["","Dragon","Zombie","Fiend","Pyro","Sea Serpent","Rock","Machine","Fish","Dinosaur","Insect","Beast","Beast-Warrior","Plant","Aqua","Warrior","Winged Beast","Fairy","Spellcaster","Thunder","Reptile","Psychic","Wyrm","Cyberse","Divine-Beast","Illusion","Creator God"];
            string[] spells=["Normal","Counter","Field","Equip","Continuous","Quick-Play","Ritual","Ritual (Rush Duel)"];
            var (labels,category)=match.Groups[1].Value switch
            {
                "Attr"=>(attributes,"Attribute"),"Type"=>(types,"Monster type"),_=>(spells,"Spell / Trap")
            };
            if(i>=0&&i<labels.Length&&labels[i].Length>0)
                return (labels[i]+(match.Groups[3].Success?" (Ruby)":""),category);
            return (key,category);
        }
        match=Regex.Match(key,@"^GUI_Icon_Rarity(_Deck)?([0-3])$");
        if(match.Success)
        {
            string[] rarity=["Normal","Rare","Super Rare","Ultra Rare"];
            return (rarity[int.Parse(match.Groups[2].Value)]+(match.Groups[1].Success?" (Deck)":""),"Rarity");
        }
        match=Regex.Match(key,@"^GUI_T_Icon1_Link_Num_([1-8])$");
        if(match.Success)return ("Link-"+match.Groups[1].Value,"Link");
        match=Regex.Match(key,@"^GUI_CardPicture_MarkerLink(On|Off)_(U|D|L|R|UL|UR|DL|DR)$");
        if(match.Success)
        {
            string direction=match.Groups[2].Value switch
            {"U"=>"Up","D"=>"Down","L"=>"Left","R"=>"Right","UL"=>"Up-Left","UR"=>"Up-Right","DL"=>"Down-Left",_=>"Down-Right"};
            return ($"Link arrow {direction} ({(match.Groups[1].Value=="On"?"Active":"Inactive")})","Link");
        }
        return key switch
        {
            "GUI_T_Icon1_Limit00"=>("Forbidden","Limit"),
            "GUI_T_Icon1_Limit01"=>("Limited","Limit"),
            "GUI_T_Icon1_Limit02"=>("Semi-Limited","Limit"),
            "GUI_T_Icon1_LimitNone"=>("Unlimited","Limit"),
            "GUI_T_Icon1_Mask_Level"=>("Level mask","Other"),
            "GUI_Icon_TurnCounter"=>("Turn counter","Other"),
            _=>(key,"Other")
        };
    }

    private static AssetTypeValueField ArrayField(AssetTypeValueField field)
    {
        var a=field["Array"];
        return a.IsDummy?field:a;
    }

    public static CardSymbolAtlas Load(string playerPath)
    {
        string path=GamePathLocator.ResolveUnity3dPath(playerPath);
        var am=new AssetsManager();
        Image<Rgba32>? pixels=null;
        try
        {
            am.LoadClassPackage(ClassDataLocator.FindClassDataPath());
            var bundle=am.LoadBundleFile(path,unpackIfPacked:true);
            var loaded=new List<AssetsFileInstance>();
            for(int i=0;i<bundle.file.BlockAndDirInfo.DirectoryInfos.Count;i++)
            {
                if(!bundle.file.IsAssetsFile(i))continue;
                var file=am.LoadAssetsFileFromBundle(bundle,i,false);
                if(file?.file is not null)loaded.Add(file);
            }
            var atlasFields=new List<(AssetsFileInstance File,AssetTypeValueField Field)>();
            foreach(var file in loaded)
            {
                am.LoadClassDatabaseFromPackage(file.file.Metadata.UnityVersion);
                foreach(var info in file.file.GetAssetsOfType(AssetClassID.SpriteAtlas))
                {
                    var f=am.GetBaseField(file,info);
                    if(f["m_Name"].AsString=="CardSpriteAtlas")atlasFields.Add((file,f));
                }
            }
            if(atlasFields.Count!=1)throw new InvalidDataException("Expected one local CardSpriteAtlas.");
            var (atlasFile,atlas)=atlasFields[0];
            var names=ArrayField(atlas["m_PackedSpriteNamesToIndex"]);
            var entries=ArrayField(atlas["m_RenderDataMap"]);
            if(names.IsDummy||entries.IsDummy||names.Children.Count==0||names.Children.Count!=entries.Children.Count)
                throw new InvalidDataException("Atlas sprite names and render entries do not match.");
            // Only support a single local texture page. Never guess which page an icon occupies.
            long? pageId=null;
            var rectangles=new List<(string Key,float X,float Y,float W,float H)>();
            var seen=new HashSet<string>(StringComparer.Ordinal);
            for(int i=0;i<entries.Children.Count;i++)
            {
                var entry=entries.Children[i];
                var data=entry["second"];
                if(data.IsDummy&&entry.Children.Count==2)data=entry.Children[1];
                var ptr=data["texture"];
                if(ptr.IsDummy||ptr["m_FileID"].AsInt!=0)
                    throw new InvalidDataException("External atlas texture references are not supported yet.");
                long id=ptr["m_PathID"].AsLong;
                if(id==0||(pageId.HasValue&&pageId.Value!=id))
                    throw new InvalidDataException("Multiple atlas texture pages are not supported yet.");
                pageId=id;
                var key=names.Children[i].AsString;
                if(string.IsNullOrWhiteSpace(key)||!seen.Add(key))
                    throw new InvalidDataException("Ambiguous atlas sprite names.");
                var rect=data["textureRect"];
                rectangles.Add((key,rect["x"].AsFloat,rect["y"].AsFloat,rect["width"].AsFloat,rect["height"].AsFloat));
            }
            am.LoadClassDatabaseFromPackage(atlasFile.file.Metadata.UnityVersion);
            var textures=atlasFile.file.GetAssetsOfType(AssetClassID.Texture2D)
                .Where(t=>t.PathId==pageId).ToArray();
            if(textures.Length!=1)throw new InvalidDataException("Atlas texture reference not found.");
            var texture=TextureFile.ReadTextureFile(am.GetBaseField(atlasFile,textures[0]));
            if(texture.m_Width<=0||texture.m_Height<=0||texture.m_Width>8192||texture.m_Height>8192)
                throw new InvalidDataException("Unexpected atlas texture dimensions.");
            texture.FillPictureData(atlasFile);
            var decoded=texture.DecodeTextureRaw(texture.pictureData)??throw new InvalidDataException("Cannot decode atlas texture.");
            using(var bgra=Image.LoadPixelData<Bgra32>(decoded,texture.m_Width,texture.m_Height))
                pixels=bgra.CloneAs<Rgba32>();
            pixels.Mutate(ctx=>ctx.Flip(FlipMode.Vertical));
            var valid=new List<CardSymbol>();
            var skipped=new List<string>();
            foreach(var r in rectangles)
            {
                try
                {
                    var rect=ConvertRectangle(r.X,r.Y,r.W,r.H,pixels.Width,pixels.Height);
                    var (label,category)=Describe(r.Key);
                    valid.Add(new CardSymbol(r.Key,label,category,rect.X,rect.Y,rect.Width,rect.Height));
                }
                catch(InvalidDataException ex){skipped.Add(r.Key+": "+ex.Message);}
            }
            if(valid.Count==0)throw new InvalidDataException("No usable atlas rectangles. "+string.Join("; ",skipped.Take(3)));
            var symbols=valid.OrderBy(s=>s.Category).ThenBy(s=>s.Label).ToArray();
            var result=new CardSymbolAtlas(pixels,symbols,skipped.ToArray());pixels=null;return result;
        }
        finally{pixels?.Dispose();am.UnloadAll();}
    }
    public Image<Rgba32> Extract(CardSymbol symbol)
    {
        if(!Symbols.Contains(symbol))throw new InvalidDataException("Unknown atlas sprite.");
        return _pixels.Clone(ctx=>ctx.Crop(new Rectangle(symbol.X,symbol.Y,symbol.Width,symbol.Height)));
    }
    public void Dispose()=>_pixels.Dispose();
}
