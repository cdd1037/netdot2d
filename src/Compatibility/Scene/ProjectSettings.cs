namespace Godot;

public static class ProjectSettings
{
    private const string DefaultUserPath="godot/app_userdata/NetDot2D";
    private static string _userPath=DefaultUserPath;
    private static string? _projectRoot,_developmentRoot;
    internal static bool IsDevelopment=>_developmentRoot is not null;
    private static string? _name,_version;
    private static Func<string,Stream>? _openPacked;
    private static Func<string,bool>? _existsPacked;
    private static Func<string,(string Path,long Offset,long Length)?>? _findPacked;
    internal static void ConfigureApplication(string name,string? version)=>(_name,_version)=(name,version);
    public static Variant GetSetting(string name,Variant defaultValue=default)=>name switch
    {
        "application/config/name" when _name is {} value=>value,
        "application/config/version" when _version is {} value=>value,
        _=>defaultValue,
    };


    public static bool LoadResourcePack(string pack,bool replaceFiles=true,int offset=0)=>
        offset==0&&SceneTree.Active?.MountAssetPack?.Invoke(pack,replaceFiles)==true;

    public static void ConfigurePaths(string packDirectory,string? userData)=>
        ConfigurePaths(packDirectory,userData,null);

    internal static void ConfigurePaths(string packDirectory,string? userData,string? developmentRoot)
    {
        _developmentRoot=developmentRoot;
        ConfigureUserData(userData??DefaultUserPath);
        _projectRoot=Path.GetFullPath(packDirectory);
        _openPacked=null;
        _existsPacked=null;
        _findPacked=null;
    }

    internal static void ConfigurePackedResources(Func<string,Stream> open, Func<string,bool> exists, Func<string,(string Path,long Offset,long Length)?> find)
    {
        _openPacked=open;
        _existsPacked=exists;
        _findPacked=find;
    }

    internal static Stream? OpenPackedResource(string path)=>
        _openPacked is {} open && path?.StartsWith("res://",StringComparison.Ordinal)==true?open(PackKey(path)):null;

    internal static (string Path,long Offset,long Length)? PackedResourceSlice(string path)
    {
        if (_findPacked is not {} find || path?.StartsWith("res://",StringComparison.Ordinal) != true) return null;
        var key = PackKey(path);
        if (_existsPacked?.Invoke(key) == false) throw new FileNotFoundException("resource is not in the archive: "+path);
        return find(key);
    }

    internal static bool? PackedResourceExists(string path)=>
        _existsPacked is {} exists && path?.StartsWith("res://",StringComparison.Ordinal)==true?exists(PackKey(path)):null;

    private static string PackKey(string path)=>
        Path.GetRelativePath(_projectRoot!,ResolveProjectPath(_projectRoot!,path,"res://")).Replace(Path.DirectorySeparatorChar,'/');

    public static void ConfigureUserData(string path)
    {
        if(string.IsNullOrWhiteSpace(path)||!IsRelative(path)||path.Split('/').Any(p=>p is "" or "." or ".."))
            throw new InvalidDataException("invalid exported user data directory");
        _userPath=path;
    }

    public static string GlobalizePath(string path)
    {
        if(path.StartsWith("res://",StringComparison.Ordinal))
            return ResolveProjectPath(_developmentRoot??_projectRoot??throw new InvalidOperationException("no resource pack configured"),path,"res://");
        if(path.StartsWith("user://",StringComparison.Ordinal))
            return ResolveProjectPath(Path.Combine(DataDirectory(),_userPath),path,"user://");
        return path;
    }

    private static bool IsRelative(string path)=>!Path.IsPathRooted(path)&&!path.Contains('\\')&&!path.Contains(':');

    // Resolve virtual paths lexically. This does not unpack assets or sandbox game code.
    private static string ResolveProjectPath(string root,string path,string prefix)
    {
        var relative=path[prefix.Length..];
        if(!IsRelative(relative))
            throw new ArgumentException($"path leaves {prefix}",nameof(path));
        string absolute=Path.GetFullPath(relative,Path.GetFullPath(root));
        var inside=Path.GetRelativePath(root,absolute);
        if(Path.IsPathRooted(inside)||inside.Split(Path.DirectorySeparatorChar)[0]=="..")
            throw new ArgumentException($"path leaves {prefix}",nameof(path));
        return absolute;
    }

    private static string DataDirectory()
    {
        if(OperatingSystem.IsWindows())
            return Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if(OperatingSystem.IsMacOS())
            return Path.Combine(home,"Library","Application Support");
        var data=Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        return !string.IsNullOrWhiteSpace(data)&&Path.IsPathFullyQualified(data)?data:
            Path.Combine(home,".local","share");
    }
}
