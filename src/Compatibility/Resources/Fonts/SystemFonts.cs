using System.Diagnostics;
using System.Globalization;

namespace Godot;

internal static partial class SystemFontCatalog
{
    internal sealed record Face(string Path,int Index,int Weight,int Slant,int Width);
    private static readonly Lazy<Dictionary<string,List<Face>>> Faces=new(Discover);
    internal static string[] Families()=>Faces.Value.Keys.Order(StringComparer.OrdinalIgnoreCase).ToArray();
    internal static Face? Find(string family,bool bold=false,bool italic=false,int weight=400,int stretch=100)
    {
        if(!Faces.Value.TryGetValue(family,out var faces))return null;
        int expectedWeight=bold||weight>=700?200:weight<=300?50:80;
        long expectedSlant=italic?100:0;
        return faces.OrderBy(f=>Math.Abs(f.Slant-expectedSlant)*10+Math.Abs(f.Weight-expectedWeight)
                                +Math.Abs(f.Width-(long)stretch)*2)
            .ThenBy(f=>f.Path,StringComparer.Ordinal).ThenBy(f=>f.Index).FirstOrDefault();
    }
    private static Dictionary<string,List<Face>> Discover()
    {
        var result=new Dictionary<string,List<Face>>(StringComparer.OrdinalIgnoreCase);
        if(OperatingSystem.IsWindows())
        {
            DiscoverWindows(result);
            return result;
        }
        if(!OperatingSystem.IsLinux())return result;
        try
        {
            var start=new ProcessStartInfo("fc-list")
            {
                RedirectStandardOutput=true,RedirectStandardError=true,UseShellExecute=false,CreateNoWindow=true
            };
            start.ArgumentList.Add("--format");
            start.ArgumentList.Add("%{family}\u001f%{file}\u001f%{index}\u001f%{weight}\u001f%{slant}\u001f%{width}\n");
            using var process=Process.Start(start);
            if(process is null)return result;
            var output=process.StandardOutput.ReadToEndAsync();
            var errors=process.StandardError.ReadToEndAsync();
            if(!Task.WhenAll(output,errors,process.WaitForExitAsync()).Wait(TimeSpan.FromSeconds(3)))
            {
                try{process.Kill(entireProcessTree:true);}catch(InvalidOperationException){}
                return result;
            }
            if(process.ExitCode!=0||output.Result.Length>4*1024*1024)return result;
            foreach(string row in output.Result.Split('\n',StringSplitOptions.RemoveEmptyEntries))
            {
                var f=row.Split('\u001f');
                if(f.Length!=6||!Path.IsPathFullyQualified(f[1])||!File.Exists(f[1])||
                   Path.GetExtension(f[1]).ToLowerInvariant() is not (".ttf" or ".otf" or ".ttc" or ".otc")||
                   !int.TryParse(f[2],NumberStyles.None,CultureInfo.InvariantCulture,out int index))continue;
                var face=new Face(f[1],index,Number(f[3],80),Number(f[4],0),Number(f[5],100));
                foreach(var family in f[0].Split(',',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries))
                {
                    if(!result.TryGetValue(family,out var list))result.Add(family,list=[]);
                    if(!list.Contains(face))list.Add(face);
                }
            }
        }
        catch(Exception ex) when(ex is System.ComponentModel.Win32Exception or IOException or InvalidOperationException or AggregateException)
        { return new(StringComparer.OrdinalIgnoreCase); }
        return result;
        static int Number(string raw,int fallback)=>int.TryParse(raw.Split(',')[0],NumberStyles.Integer,CultureInfo.InvariantCulture,out int n)
            ?Math.Clamp(n,0,1000):fallback;
    }
}

/// <summary>Installed font families followed by explicit application font fallbacks.</summary>
public sealed class SystemFont():Font("")
{
    private string[] _names=[];
    private Font[] _fallbacks=[];
    private bool _allowSystemFallback=true;
    private int _weight=400;
    public int FontWeight
    {
        get=>_weight;
        set{if(value is <100 or >999)throw new ArgumentOutOfRangeException(nameof(value));if(_weight!=value){_weight=value;Revision++;}}
    }
    private bool _disableEmbeddedBitmaps;
    public bool DisableEmbeddedBitmaps
    {get=>_disableEmbeddedBitmaps;set{if(_disableEmbeddedBitmaps!=value){_disableEmbeddedBitmaps=value;Revision++;}}}
    private TextServer.SubpixelPositioning _subpixel=TextServer.SubpixelPositioning.Auto;
    public TextServer.SubpixelPositioning SubpixelPositioning
    {
        get=>_subpixel;
        set
        {
            if(value is < TextServer.SubpixelPositioning.Disabled or > TextServer.SubpixelPositioning.OneQuarter)
                throw new ArgumentOutOfRangeException(nameof(value));
            if(value!=_subpixel){_subpixel=value;Revision++;Theme.Invalidate();}
        }
    }
    internal int Revision {get;private set;}
    internal static Func<SystemFont,Font?>? ResolveBackend {get;set;}
    internal static Func<SystemFont,Font?>? ExplicitCharacterBackend {get;set;}
    public override bool HasChar(long @char)=>!Disposed&&
        (ExplicitCharacterBackend is {} explicitFonts?explicitFonts(this):Resolve())?.HasChar(@char)==true;
    public string[] FontNames {get=>_names.ToArray();set{_names=value?.ToArray()??[];Revision++;}}
    public Font[] Fallbacks {get=>_fallbacks.ToArray();set{_fallbacks=value?.ToArray()??[];Revision++;}}
    public bool AllowSystemFallback
    {
        get=>_allowSystemFallback;
        set{if(_allowSystemFallback!=value){_allowSystemFallback=value;Revision++;Theme.Invalidate();}}
    }
    internal string[] Names=>_names;
    internal Font[] ExplicitFallbacks=>_fallbacks;
    private Font? Resolve()=>ResolveBackend?.Invoke(this)??_fallbacks.FirstOrDefault(f=>f is FontFile);
    public override float GetAscent(int fontSize=16)=>Resolve()?.GetAscent(fontSize)??0;
    public override float GetDescent(int fontSize=16)=>Resolve()?.GetDescent(fontSize)??0;
    protected override float Measure(string text,int fontSize,float width)=>Resolve()?.GetStringSize(text,width:width,fontSize:fontSize).X??0;
}
