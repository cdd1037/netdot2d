#if NETDOT2D_TEXT
using Godot;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace NetDot2D.Runtime;
internal static unsafe partial class FontNative
{
    [LibraryImport(Lib)] internal static partial nint s2_font_open_index(byte* source,int bytes,int point,int index);
    [LibraryImport(Lib)] internal static partial void s2_font_disable_bitmaps(nint face);
    [LibraryImport(Lib)] internal static partial nint s2_font_chain(nint* faces,int count);
}

internal sealed unsafe partial class TextHost
{
    private const int MaxSystemFaces=64,MaxSystemFile=32*1024*1024,MaxSystemBytes=128*1024*1024;
    private int _installedBytes;
    private readonly Dictionary<(string Path,int Index,bool NoBitmaps),nint> _installed=[];
    private readonly Dictionary<string,FontFile> _fontChains=new(StringComparer.Ordinal);
    private readonly List<nint> _systemHandles=[];
    private sealed record Resolution(int Revision,FontFile? Font);
    private readonly ConditionalWeakTable<SystemFont,Resolution> _systemResolved=new();
    private Func<SystemFont,Font?>? _systemResolver;
    private nint OpenInstalled(SystemFontCatalog.Face face,bool noBitmaps)
    {
        var key=(face.Path,face.Index,noBitmaps);
        if(_installed.TryGetValue(key,out var handle))return handle;
        if(_installed.Count>=MaxSystemFaces||_installedBytes>=MaxSystemBytes)return 0;
        int bytesRead=0;
        try
        {
            using var stream=File.OpenRead(face.Path);
            if(stream.Length is >0 and <=MaxSystemFile&&stream.Length<=MaxSystemBytes-_installedBytes)
            {
                bytesRead=(int)stream.Length;
                var bytes=GC.AllocateUninitializedArray<byte>(bytesRead);
                stream.ReadExactly(bytes);
                fixed(byte* p=bytes)handle=FontNative.s2_font_open_index(p,bytes.Length,16,face.Index);
            }
        }
        catch(Exception error) when(error is IOException or UnauthorizedAccessException){}
        if(handle!=0){if(noBitmaps)FontNative.s2_font_disable_bitmaps(handle);_systemHandles.Add(handle);_installedBytes+=bytesRead;}
        return _installed[key]=handle;
    }
    private FontFile? ResolveSystem(SystemFont font)
    {
        if(_systemResolved.TryGetValue(font,out var cached)&&cached.Revision==font.Revision)return cached.Font;
        var result=BuildSystemFont(font);
        // Only cache when no nested mutable variation or system font can affect this result.
        if(Array.TrueForAll(font.ExplicitFallbacks,f=>f is FontFile))
        {
            _systemResolved.Remove(font);
            _systemResolved.Add(font,new(font.Revision,result));
        }
        return result;
    }
    private FontFile? BuildSystemFont(SystemFont font)
    {
        List<nint> handles=[];
        HashSet<Font> path=[];
        void Add(nint handle)
        {
            if(handle!=0&&handles.Count<32&&!handles.Contains(handle))handles.Add(handle);
        }
        void Visit(Font node,int depth)
        {
            if(depth>=16||handles.Count>=32||!path.Add(node))return;
            switch(node)
            {
                case FontVariation variation:Visit(variation.BaseFont,depth+1);break;
                case FontFile file:if(_nativeFaces.TryGetValue(file,out var handle))Add(handle);break;
                case SystemFont system:
                    foreach(var name in system.Names.Take(32))
                        if(name is not null&&SystemFontCatalog.Find(name,weight:system.FontWeight) is {} face)Add(OpenInstalled(face,system.DisableEmbeddedBitmaps));
                    foreach(var fallback in system.ExplicitFallbacks.Take(32))
                        if(fallback is not null)Visit(fallback,depth+1);
                    if(system.AllowSystemFallback&&_projectFace is not null)Visit(_projectFace,depth+1);
                    break;
            }
            path.Remove(node);
        }
        Visit(font,0);
        if(handles.Count==0)return null;
        string key=string.Join(',',handles);
        if(_fontChains.TryGetValue(key,out var cached))return cached;
        if(_fontChains.Count>=128)return _projectFace;
        nint native=handles[0];
        if(handles.Count>1)
        {
            Span<nint> chain=stackalloc nint[handles.Count];
            for(int i=0;i<handles.Count;i++)chain[i]=handles[i];
            fixed(nint* p=chain)native=FontNative.s2_font_chain(p,chain.Length);
            if(native==0)return _projectFace;
            _systemHandles.Add(native);
        }
        return _fontChains[key]=CreateFace("",native,size=>
        {
            Size(native,size);
            FontNative.s2_font_metrics(native,out int asc,out int desc);
            return (asc,desc);
        });
    }
}
#endif
