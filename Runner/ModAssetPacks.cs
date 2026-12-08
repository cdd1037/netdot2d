using Godot;
using Slim2D.Pack;
using System.Security.Cryptography;
using System.Text.Json;

namespace Slim2D.Runner;

// Resource overlays are baked by the authoring tool. They can replace named
// assets, but never supply scenes, scripts, or an executable entry point.
internal sealed unsafe partial class Assets
{
    private readonly Dictionary<string,string> _overlayTextureNames=new(StringComparer.Ordinal);
    private readonly Dictionary<string,AnimationLibraryRecord> _overlayAnimationNames=new(StringComparer.Ordinal);
    private readonly Dictionary<string,string> _overlayTextureFiles=new(StringComparer.Ordinal);

    public bool HasModAsset(string path)=>_overlayTextureNames.ContainsKey(path)||_overlayAnimationNames.ContainsKey(path);
    private static bool ValidTextureKey(string key)=>key.Length==69&&key.EndsWith(".rgba",StringComparison.Ordinal)&&IsHex(key.AsSpan(0,64));

    public bool MountModAssetPack(string path,bool replace,IReadOnlyDictionary<string,string>? textures,
        IReadOnlyDictionary<string,AnimationLibraryRecord>? animations)
    {
        try
        {
            var supplied=Path.GetFullPath(ProjectSettings.GlobalizePath(path));
            // JYXR validates the original .pck path in its manifest. A matching
            // offline-converted sidecar preserves the same mod selection and IDs.
            var root=Directory.Exists(supplied)?supplied:
                File.Exists(supplied)&&supplied.EndsWith(".pck",StringComparison.OrdinalIgnoreCase)?supplied+".slim2d":null;
            if(root is null)return false;
            var manifest=new FileInfo(Path.Combine(root,"scene.json"));
            if(!manifest.Exists||manifest.Length>32*1024*1024)return false;
            using var input=manifest.OpenRead();
            var pack=JsonSerializer.Deserialize(input,PackJson.Default.ScenePack);
            if(pack is null||pack.Version!=7||((pack.Textures?.Count??0)+(pack.AnimationLibraries?.Count??0)) is <1 or >65536)
                return false;
            var files=new Dictionary<string,string>(StringComparer.Ordinal);
            void CheckTexture(string key)
            {
                if(key is null||!ValidTextureKey(key))throw new InvalidDataException("invalid overlay texture key");
                if(files.ContainsKey(key))return;
                var source=Path.Combine(root,"textures",key);
                using var stream=File.OpenRead(source);
                if(stream.Length is <8 or >67108872||
                    !Convert.ToHexString(SHA256.HashData(stream)).Equals(key[..64],StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("overlay texture does not match its content hash");
                files.Add(key,source);
            }
            if(pack.Textures is {} names)
                foreach(var (name,key) in names)
                {
                    if(!PackResourcePath.IsTexture(name))return false;
                    CheckTexture(key);
                }
            if(pack.AnimationLibraries is {} libs)
                foreach(var (name,lib) in libs)
                {
                    if(!PackResourcePath.IsAnimationLibrary(name)||lib?.Clips is null)return false;
                    foreach(var clip in lib.Clips)
                    {
                        if(clip?.Tracks is null)return false;
                        foreach(var track in clip.Tracks)
                        {
                            if(track?.Keys is null)return false;
                            foreach(var key in track.Keys)
                            {
                                if(key is null)return false;
                                if(key.Texture is {} frame)CheckTexture(frame);
                            }
                        }
                    }
                }
            // Publish the indexes only after every referenced blob was checked.
            foreach(var (key,file) in files)_overlayTextureFiles.TryAdd(key,file);
            if(pack.Textures is {} t)
                foreach(var (name,key) in t)
                    if(replace||!(_overlayTextureNames.ContainsKey(name)||textures?.ContainsKey(name)==true))
                    {_overlayTextureNames[name]=key;_namedTextures.Remove(name);SceneTree.Active?.InvalidateCachedResource(name);}
            if(pack.AnimationLibraries is {} a)
                foreach(var (name,lib) in a)
                    if(replace||!(_overlayAnimationNames.ContainsKey(name)||animations?.ContainsKey(name)==true))
                    {_overlayAnimationNames[name]=lib;_namedAnimations.Remove(name);SceneTree.Active?.InvalidateCachedResource(name);}
            return true;
        }
        catch(Exception error) when(error is IOException or UnauthorizedAccessException or ArgumentException or JsonException or InvalidDataException)
        {
            GD.PushWarning("Could not mount converted MOD assets: "+error.Message);
            return false;
        }
    }
}
