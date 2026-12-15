namespace NetDot2D.Pack;

public sealed record AnimationPlayerRecord(
    string Root,
    string Autoplay,
    float Speed,
    int Process,
    TrackClipRecord[] Clips,
    AnimationLibraryBinding[]? Libraries = null);

public sealed record TrackClipRecord(string Name, double Length, int Loop, ValueTrackRecord[] Tracks);

public sealed record ValueTrackRecord(
    string Target,
    string Property,
    bool Nearest,
    bool Vector,
    TrackKeyRecord[] Keys,
    int Kind = 0,
    bool Wrap = false);

public sealed record TrackKeyRecord(
    double Time,
    float X,
    float Y,
    float Z = 0,
    float W = 0,
    float Ease = 1,
    string? Texture = null);

public sealed record SpriteAnimationRecord(
    string Animation,
    string Autoplay,
    int Frame,
    float Progress,
    float Speed,
    bool Centered,
    float OffsetX,
    float OffsetY,
    bool FlipX,
    bool FlipY,
    bool Visible,
    AnimationClipRecord[] Clips,
    string? FrameSetId = null);

public sealed record AnimationClipRecord(
    string Name,
    double Fps,
    int Loop,
    AnimationFrameRecord[] Frames);

public sealed record AnimationFrameRecord(
    string? Texture,
    float Duration,
    float[]? Region = null,
    float[]? Margin = null,
    bool FilterClip = false)
{
    internal void Validate()
    {
        if (Region is { Length: not 4 } || Margin is { Length: not 4 })
            throw new InvalidDataException("Animation frame rectangles require four coordinates.");
    }
}

public sealed record AnimationLibraryRecord(TrackClipRecord[] Clips);

public sealed record AnimationLibraryBinding(
    string Name,
    string? Path,
    AnimationLibraryRecord? Inline = null);

public sealed record AnimationTreeRecord(
    string Root,
    string Player,
    bool Active,
    int Process,
    AnimationStateRecord[] States,
    AnimationTransitionRecord[] Transitions,
    float StartX = 0,
    float StartY = 0,
    float EndX = 0,
    float EndY = 0);

public sealed record AnimationStateRecord(string Name, string Clip, float X = 0, float Y = 0);

public sealed record AnimationTransitionRecord(
    string From,
    string To,
    int Switch,
    int Advance,
    bool Reset,
    int Priority);
