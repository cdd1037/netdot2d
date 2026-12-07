using System.Text.Json.Serialization;
namespace Slim2D.Pack;
public sealed record ScenePack(int Version,int Width,int Height,NodeRecord[] Nodes,ActionRecord[]? Actions=null,int PhysicsHz=60,Dictionary<string,NodeRecord[]>? Scenes=null,CanvasRecord? Canvas=null,string? UserData=null,string? EntryScene=null,ProjectFontRecord? ProjectFont=null,Dictionary<string,string>? Textures=null,Dictionary<string,string>? Shaders=null);
public static class PackResourcePath
{
    public static bool IsTexture(string path)=>Canonical(path)&&
        (path.EndsWith(".svg",StringComparison.OrdinalIgnoreCase)||path.EndsWith(".png",StringComparison.OrdinalIgnoreCase));
    public static bool IsShader(string path)=>Canonical(path)&&path.EndsWith(".gdshader",StringComparison.Ordinal);
    private static bool Canonical(string path)=>path.StartsWith("res://",StringComparison.Ordinal)&&
        !path.Contains('\\')&&!path.AsSpan(6).Contains(':')&&path[6..].Split('/').All(p=>p is not ("" or "." or ".."));
}
public sealed record ProjectFontRecord(string ResourcePath,string BasePath,string Asset,bool Variation,float[] Ascent,float[] Descent);
public sealed record CanvasRecord(bool KeepAspect,bool Expand=false);
public sealed record NodeRecord(int Parent,string Name,string Kind,string? Script,float X,float Y,
    float Width,float Height,int Layer,string? Texture,bool Centered,Dictionary<string,ExportField> Fields,MaterialRecord? Material = null,AudioRecord? Audio = null,UiRecord? Ui=null,LabelRecord? Label=null,
    TransformRecord? Transform=null,CameraRecord? Camera=null,TileMapRecord? Tiles=null,TimerRecord? Timer=null,SpriteAnimationRecord? Animation=null,AnimationPlayerRecord? AnimationPlayer=null,int ProcessMode=0,int Owner=-1,bool Unique=false,int Z=0,int TextureFilter=0,bool BehindParent=false,bool ZRelative=true,int Hframes=1,int Vframes=1,int Frame=0);
public sealed record AnimationPlayerRecord(string Root,string Autoplay,float Speed,int Process,TrackClipRecord[] Clips);
public sealed record TrackClipRecord(string Name,double Length,int Loop,ValueTrackRecord[] Tracks);
public sealed record ValueTrackRecord(string Target,string Property,bool Nearest,bool Vector,TrackKeyRecord[] Keys);
public sealed record TrackKeyRecord(double Time,float X,float Y);
public sealed record SpriteAnimationRecord(string Animation,string Autoplay,int Frame,float Progress,float Speed,bool Centered,
    float OffsetX,float OffsetY,bool FlipX,bool FlipY,bool Visible,AnimationClipRecord[] Clips);
public sealed record AnimationClipRecord(string Name,double Fps,int Loop,AnimationFrameRecord[] Frames);
public sealed record AnimationFrameRecord(string? Texture,float Duration);
public sealed record TimerRecord(double Wait,int Process,bool OneShot,bool Autostart,bool IgnoreTimeScale);
public sealed record TileMapRecord(int Width,int Height,bool Enabled,bool Visible,TileRecord[] Definitions,int[] Cells);
public sealed record TileRecord(string Texture,int Source,int AtlasX,int AtlasY,int Alternate,int U,int V,bool FlipX,bool FlipY);
public sealed record TransformRecord(float Rotation,float ScaleX,float ScaleY,float Skew);
public sealed record CameraRecord(bool Enabled,float ZoomX,float ZoomY,float OffsetX,float OffsetY,int Anchor,bool IgnoreRotation);
public sealed record ExportField(string Kind,int Number,string? Asset,string? Text=null);
[JsonSerializable(typeof(ScenePack))]
[JsonSerializable(typeof(ShaderDescriptor))]
public partial class PackJson : JsonSerializerContext;

public sealed record MaterialRecord(string Shader,Dictionary<string,float> Params,string? SourcePath=null,Dictionary<string,float[]>? VectorParams=null,Dictionary<string,string>? SamplerParams=null);
public sealed record ShaderDescriptor(int Blend,string[] Names,float[] Defaults,string[]? VectorNames=null,string[]? VectorKinds=null,float[]? VectorDefaults=null,string[]? SamplerNames=null,bool[]? SamplerLinear=null);

public sealed record AudioRecord(string? Asset,string? Codec,int Rate,int Channels,bool Loop,int LoopBegin,int LoopEnd,double LoopOffset,float VolumeDb);

public sealed record UiRecord(float[] Anchors,float[] Offsets,float MinWidth,float MinHeight,int Horizontal,int Vertical,float Stretch,int FocusMode,int Separation,
    bool Visible=true,int Mouse=0,CommonUiRecord? Common=null,bool Clip=false,bool PassScroll=true,int GrowX=1,int GrowY=1,int BoxAlignment=0,float Rotation=0,float ScaleX=1,float ScaleY=1,float PivotX=0,float PivotY=0);
public sealed record CommonUiRecord(float[]? Color=null,ImageUiRecord? Image=null,
    ContainerUiRecord? Container=null,ButtonUiRecord? Button=null,RangeUiRecord? Range=null,LabelRecord? Caption=null,ScrollUiRecord? Scroll=null,PanelUiRecord? Panel=null);
public sealed record PanelUiRecord(float[] Color,float[] Margins);
public sealed record ScrollUiRecord(int X,int Y,int Horizontal,int Vertical,bool Follow,bool HorizontalDefault,float HThickness,float VThickness,int HSeparation,int VSeparation,double HStep,double VStep);
public sealed record ImageUiRecord(string? Asset,int Expand,int Stretch,bool FlipH,bool FlipV);
public sealed record ContainerUiRecord(int[]? Margins=null,bool TopLeft=false,int Columns=1,int HSeparation=4,int VSeparation=4);
public sealed record ButtonUiRecord(string Text,int Alignment,bool Flat,bool Disabled,bool Toggle,bool Pressed,int Action);
public sealed record RangeUiRecord(double Min,double Max,double Step,double Page,double Value,bool Rounded,bool AllowGreater,
    bool AllowLesser,bool Editable=true,bool Scrollable=true,int Ticks=0,bool TicksOnBorders=false,bool CenterGrabber=false,
    int Grabber=12,bool Percentage=true,int Fill=0,bool Indeterminate=false);

public sealed record LabelRecord(string Text,string Font,int Size,int Spacing,int Wrap,int Horizontal,int Vertical,float[] Color,string? ResourcePath=null,bool ProjectDefault=false,bool ClipText=false,int Overrun=0,int MaxLines=-1);

public sealed record ActionRecord(string Name,float Deadzone,InputBinding[] Bindings);
public sealed record InputBinding(int Kind,int Code);
