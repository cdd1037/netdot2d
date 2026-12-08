namespace Godot;

/// <summary>A scene address passed to existing node lookup and exported script properties.</summary>
public sealed record NodePath(string Path)
{
    public bool IsEmpty=>string.IsNullOrEmpty(Path);
    public bool IsAbsolute()=>!IsEmpty&&Path[0]=='/';
    public static implicit operator NodePath(string path)=>new(path);
    public static implicit operator string(NodePath path)=>path.Path;
    public override string ToString()=>Path;
}
