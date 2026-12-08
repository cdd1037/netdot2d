using Godot;
using NetDot2D.Pack;
using System.Security.Cryptography;

public partial class Export
{
    private string? Asset(Texture2D? t,string here,bool frameAtlas=false)
    {
        if(t is null)return null;
        if(t is ViewportTexture)throw new InvalidDataException($"{here}: ViewportTexture requires a Sprite2D or TextureRect");
        if(t is AtlasTexture atlas)
        {
            if(!frameAtlas)throw new InvalidDataException($"{here}: AtlasTexture requires a static sprite or animation frame");
            if(atlas.Atlas is not { } sheet || sheet is AtlasTexture || atlas.Margin!=new Rect2())
                throw new InvalidDataException($"{here}: atlas needs a PNG source without margin");
            using var source=DecodePng(sheet,here);
            var r=new Rect2I((Vector2I)atlas.Region.Position,(Vector2I)atlas.Region.Size);
            if((Vector2)r.Position!=atlas.Region.Position||(Vector2)r.Size!=atlas.Region.Size||
                r.Size.X<1||r.Size.Y<1||!new Rect2I(0,0,source.GetWidth(),source.GetHeight()).Encloses(r))
                throw new InvalidDataException($"{here}: atlas region must be integer pixels inside the source");
            using var cropped=source.GetRegion(r);
            return StoreTexture(cropped);
        }
        if(t.ResourcePath.EndsWith(".svg",StringComparison.OrdinalIgnoreCase))return RasterSvg(t,t.ResourcePath);
        using var image=DecodeImage(t,here);
        return StoreTexture(image);
    }
    private string ExportNamedTexture(string path)
    {
        if(!PackResourcePath.IsTexture(path))
            throw new InvalidDataException($"--texture: expected a canonical res:// PNG or SVG path: {path}");
        using var texture=ResourceLoader.Load<Texture2D>(path)
            ??throw new InvalidDataException($"--texture: texture must be imported by Godot: {path}");
        if(path.EndsWith(".png",StringComparison.OrdinalIgnoreCase))
            return Asset(texture,path)!;
        return RasterSvg(texture,path);
    }
    private string RasterSvg(Texture2D texture,string path)
    {
        // Headless Godot cannot read back a GPU texture. Rasterize the same SVG at its imported
        // scale with the editor's CPU decoder; package only the base image, not the mip chain.
        using var options=new ConfigFile();
        if(options.Load(path+".import")!=Error.Ok||options.GetValue("remap","importer","").AsString()!="texture")
            throw new InvalidDataException($"--texture: missing texture import metadata: {path}");
        foreach(var (key,expected) in TextureImportProfile.Concat(SvgImportProfile))
            if(key!="mipmaps/generate"&&options.GetValue("params",key).ToString()!=expected)
                throw new InvalidDataException($"--texture: unsupported import setting {path}:{key}");
        float scale=(float)options.GetValue("params","svg/scale",1f).AsDouble();
        if(!float.IsFinite(scale)||scale is <=0 or >16||texture.GetWidth() is <1 or >4096||texture.GetHeight() is <1 or >4096)
            throw new InvalidDataException($"--texture: unsupported scale or dimensions: {path}");
        using var image=new Image();
        if(image.LoadSvgFromBuffer(Godot.FileAccess.GetFileAsBytes(path),scale)!=Error.Ok||
            image.GetWidth()!=texture.GetWidth()||image.GetHeight()!=texture.GetHeight())
            throw new InvalidDataException($"--texture: unable to reproduce imported dimensions: {path}");
        if(options.GetValue("params","process/fix_alpha_border",true).AsBool())image.FixAlphaEdges();
        return StoreTexture(image);
    }
    private static Image DecodePng(Texture2D t,string here)=>DecodeImage(t,here,true);
    private static Image DecodeImage(Texture2D t,string here,bool onlyPng=false)
    {
        string p=t.ResourcePath;
        string ext=Path.GetExtension(p).ToLowerInvariant();
        if(!p.StartsWith("res://",StringComparison.Ordinal)||ext is not (".png" or ".jpg" or ".jpeg" or ".webp")||onlyPng&&ext!=".png")
            throw new InvalidDataException($"{here}: texture must be an external PNG, JPEG or WebP: {p}");
        // CPU decode via Godot. The narrow profile does not reproduce arbitrary texture import transformations.
        using var options=new ConfigFile();
        if(options.Load(p+".import")!=Error.Ok || options.GetValue("remap","importer","").AsString()!="texture")
            throw new InvalidDataException($"{here}: missing texture import metadata for {p}");
        foreach(var (key,expected) in TextureImportProfile)
            if(options.GetValue("params",key).ToString()!=expected)
                throw new InvalidDataException($"{here}: unsupported import setting {p}:{key}");
        var image=new Image();
        byte[] data=Godot.FileAccess.GetFileAsBytes(p);
        var err=ext switch {".png"=>image.LoadPngFromBuffer(data),".webp"=>image.LoadWebpFromBuffer(data),_=>image.LoadJpgFromBuffer(data)};
        if(err!=Error.Ok || image.IsEmpty() || image.GetWidth()!=t.GetWidth() || image.GetHeight()!=t.GetHeight())
        {
            image.Dispose();
            throw new InvalidDataException($"{here}: unsupported imported texture dimensions: {p}");
        }
        return image;
    }
    private string StoreTexture(Image image)
    {
        image.Convert(Image.Format.Rgba8);
        byte[] pixels=image.GetData();
        byte[] rgba=new byte[8+pixels.Length];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(rgba,image.GetWidth());
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(rgba.AsSpan(4),image.GetHeight());
        pixels.CopyTo(rgba,8);
        string name=Convert.ToHexString(SHA256.HashData(rgba)).ToLowerInvariant()+".rgba";
        string d=Path.Combine(_out,"textures"); Directory.CreateDirectory(d);
        File.WriteAllBytes(Path.Combine(d,name),rgba);
        return name;
    }
    private static readonly (string,string)[] TextureImportProfile = [
        ("compress/mode","0"), ("compress/normal_map","0"), ("compress/channel_pack","0"),
        ("mipmaps/generate","false"), ("roughness/mode","0"), ("process/premult_alpha","false"),
        ("process/normal_map_invert_y","false"), ("process/size_limit","0"),
        ("process/channel_remap/red","0"), ("process/channel_remap/green","1"),
        ("process/channel_remap/blue","2"), ("process/channel_remap/alpha","3")];
    private static readonly (string,string)[] SvgImportProfile = [
        ("editor/scale_with_editor_scale","false"),("editor/convert_colors_with_editor_theme","false"),
        ("process/hdr_as_srgb","false"),("process/hdr_clamp_exposure","false")];
}
