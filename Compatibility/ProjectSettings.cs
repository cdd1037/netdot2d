namespace Godot;

public static class ProjectSettings
{
    private static string _userPath=Path.Combine("godot","app_userdata","Slim2D");
    public static void ConfigureUserData(string path)
    {
        if(string.IsNullOrWhiteSpace(path)||Path.IsPathRooted(path)||path.Split('/').Any(p=>p is "." or ".."))
            throw new InvalidDataException("invalid exported user data directory");
        _userPath=path;
    }
    public static string GlobalizePath(string path)
    {
        if(!path.StartsWith("user://",StringComparison.Ordinal))
        {
            if(path.StartsWith("res://",StringComparison.Ordinal))
                throw new NotSupportedException("res:// resources in an export pack are not ordinary files");
            return path;
        }
        string? data=Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        if(string.IsNullOrWhiteSpace(data)||!Path.IsPathRooted(data))
            data=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".local","share");
        string root=Path.GetFullPath(Path.Combine(data,_userPath));
        string file=Path.GetFullPath(path[7..],root);
        string rel=Path.GetRelativePath(root,file);
        if(Path.IsPathRooted(rel)||rel==".."||rel.StartsWith("../",StringComparison.Ordinal))
            throw new ArgumentException("path leaves user://");
        return file;
    }
}
