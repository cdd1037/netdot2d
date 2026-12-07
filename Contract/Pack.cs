using System.Text.Json.Serialization;
namespace Slim2D.Pack;
public sealed record ScenePack(int Version,int Width,int Height,NodeRecord[] Nodes,ActionRecord[]? Actions=null,int PhysicsHz=60,Dictionary<string,NodeRecord[]>? Scenes=null,CanvasRecord? Canvas=null);
public sealed record CanvasRecord(bool KeepAspect);
public sealed record NodeRecord(int Parent,string Name,string Kind,string? Script,float X,float Y,
    float Width,float Height,int Layer,string? Texture,bool Centered,Dictionary<string,ExportField> Fields,MaterialRecord? Material = null,AudioRecord? Audio = null,UiRecord? Ui=null,LabelRecord? Label=null,
    TransformRecord? Transform=null,CameraRecord? Camera=null,TileMapRecord? Tiles=null,TimerRecord? Timer=null,SpriteAnimationRecord? Animation=null,AnimationPlayerRecord? AnimationPlayer=null);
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
public sealed record ExportField(string Kind,int Number,string? Asset);
[JsonSerializable(typeof(ScenePack))]
[JsonSerializable(typeof(ShaderDescriptor))]
public partial class PackJson : JsonSerializerContext;

public sealed record MaterialRecord(string Shader,Dictionary<string,float> Params);
public sealed record ShaderDescriptor(int Blend,string[] Names,float[] Defaults);

public sealed record AudioRecord(string? Asset,string? Codec,int Rate,int Channels,bool Loop,int LoopBegin,int LoopEnd,double LoopOffset,float VolumeDb);

public sealed record UiRecord(float[] Anchors,float[] Offsets,float MinWidth,float MinHeight,int Horizontal,int Vertical,float Stretch,int FocusMode,int Separation);

public sealed record LabelRecord(string Text,string Font,int Size,int Spacing,int Wrap,int Horizontal,int Vertical,float[] Color);

public sealed record ActionRecord(string Name,float Deadzone,InputBinding[] Bindings);
public sealed record InputBinding(int Kind,int Code);
