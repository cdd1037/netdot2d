#if NETDOT2D_TEXT
using Godot;
using System.Runtime.CompilerServices;

namespace NetDot2D.Runtime;

internal sealed unsafe partial class TextHost
{
    private const int MaxSystemFaces=64,MaxSystemFile=32*1024*1024,MaxSystemBytes=128*1024*1024;
    private int _installedBytes;
    private readonly Dictionary<(string Path,int Index,bool NoBitmaps,TextServer.SubpixelPositioning Subpixel),nint> _installed=[];
    private readonly Dictionary<(string Chain,bool Fallback),FontFile> _fontChains=[];
    private readonly List<nint> _systemHandles=[];
    private sealed record Resolution(int Revision,FontFile? Font);
    private readonly ConditionalWeakTable<SystemFont,Resolution> _systemResolved=new();
    private Func<SystemFont,Font?>? _systemResolver;
    private readonly Dictionary<nint,nint> _systemFallbackWrappers=[];
    private bool _hasSystemFallbackExport=true;

    private nint WithSystemFallback(nint native)
    {
        if(native==0||!_hasSystemFallbackExport)return native;
        if(_systemFallbackWrappers.TryGetValue(native,out var result))return result;
        if(_systemFallbackWrappers.Count>=128)return native;
        try
        {
            var wrapped=FontNative.s2_font_with_system_fallback(native,System.Globalization.CultureInfo.CurrentUICulture.Name);
            return _systemFallbackWrappers[native]=wrapped!=0?wrapped:native;
        }
        catch(EntryPointNotFoundException)
        {
            // Source builds can still use the last published native pack.
            _hasSystemFallbackExport=false;
            return native;
        }
    }
    private nint OpenInstalled(SystemFontCatalog.Face face,SystemFont font)
    {
        var key=(face.Path,face.Index,font.DisableEmbeddedBitmaps,font.SubpixelPositioning);
        if(_installed.TryGetValue(key,out var handle))return handle;
        if(_installed.Count>=MaxSystemFaces||_installedBytes>=MaxSystemBytes)return 0;
        handle=FontNative.s2_font_open_file(face.Path,16,face.Index,
            Math.Min(MaxSystemFile,MaxSystemBytes-_installedBytes),out int bytesRead);
        if(handle!=0)
        {
            FontNative.s2_font_system_profile(handle,font.DisableEmbeddedBitmaps?1:0,(int)font.SubpixelPositioning);
            _systemHandles.Add(handle);_installedBytes+=bytesRead;
        }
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
    private FontFile? BuildSystemFont(SystemFont font,bool explicitOnly=false)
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
                        if(name is not null&&SystemFontCatalog.Find(name,weight:system.FontWeight) is {} face)Add(OpenInstalled(face,system));
                    foreach(var fallback in system.ExplicitFallbacks.Take(32))
                        if(fallback is not null)Visit(fallback,depth+1);
                    if(!explicitOnly&&system.AllowSystemFallback&&_projectFace is not null)Visit(_projectFace,depth+1);
                    break;
            }
            path.Remove(node);
        }
        Visit(font,0);
        if(handles.Count==0)return null;
        var key=(string.Join(',',handles),font.AllowSystemFallback);
        if(_fontChains.TryGetValue(key,out var cached))return cached;
        if(_fontChains.Count>=128)return explicitOnly?null:_projectFace;
        nint native=handles[0];
        if(handles.Count>1)
        {
            Span<nint> chain=stackalloc nint[handles.Count];
            for(int i=0;i<handles.Count;i++)chain[i]=handles[i];
            fixed(nint* p=chain)native=FontNative.s2_font_chain(p,chain.Length);
            if(native==0)return explicitOnly?null:_projectFace;
            _systemHandles.Add(native);
        }
        return _fontChains[key]=CreateFace("",native,size=>
        {
            Size(native,size);
            FontNative.s2_font_metrics(native,out int asc,out int desc);
            return (asc,desc);
        },font.AllowSystemFallback);
    }
}
#endif
