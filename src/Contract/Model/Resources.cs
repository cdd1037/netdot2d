namespace NetDot2D.Pack;

public sealed record MaterialRecord(
    string Shader,
    Dictionary<string, float> Params,
    string? SourcePath = null,
    Dictionary<string, float[]>? VectorParams = null,
    Dictionary<string, string>? SamplerParams = null,
    Dictionary<string, int>? IntParams = null,
    Dictionary<string, bool>? BoolParams = null);

public sealed record ShaderDescriptor(
    int Blend,
    string[] Names,
    float[] Defaults,
    string[]? VectorNames = null,
    string[]? VectorKinds = null,
    float[]? VectorDefaults = null,
    string[]? SamplerNames = null,
    bool[]? SamplerLinear = null,
    bool CanvasBuiltins = false,
    int ScreenSampler = -1,
    bool ScreenMipmaps = false);

public sealed record AudioRecord(
    string? Asset,
    string? Codec,
    int Rate,
    int Channels,
    bool Loop,
    int LoopBegin,
    int LoopEnd,
    double LoopOffset,
    float VolumeDb,
    string Bus = "Master",
    int Polyphony = 0);

public sealed record AudioBusRecord(string Name, float VolumeDb, bool Muted);

public sealed record VideoRecord(
    string? Stream,
    bool Autoplay,
    bool Loop,
    bool Paused,
    bool Expand,
    float VolumeDb,
    string Bus,
    int BufferingMsec = 500,
    float SpeedScale = 1);

public sealed record ProjectFontRecord(
    string ResourcePath,
    string BasePath,
    string Asset,
    bool Variation,
    float[] Ascent,
    float[] Descent);
