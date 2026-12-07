using System.Text.Json.Serialization;
namespace Slim2D.Pack;
public sealed record ScenePack(int Version,int Width,int Height,NodeRecord[] Nodes,ActionRecord[]? Actions=null,int PhysicsHz=60);
public sealed record NodeRecord(int Parent,string Name,string Kind,string? Script,float X,float Y,
    float Width,float Height,int Layer,string? Texture,bool Centered,Dictionary<string,ExportField> Fields,MaterialRecord? Material = null,AudioRecord? Audio = null,UiRecord? Ui=null,LabelRecord? Label=null);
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
