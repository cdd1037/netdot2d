using System.Text;

namespace Godot;

// Local paths plus lexically rooted res:// and user:// mappings. No network I/O.
internal static class LocalPath
{
    public static string Resolve(string path,bool write=false)
    {
        if(string.IsNullOrWhiteSpace(path)||path.Contains('\0'))throw new ArgumentException("invalid local path",nameof(path));
        bool resource=path.StartsWith("res://",StringComparison.Ordinal), user=path.StartsWith("user://",StringComparison.Ordinal);
        if(path.Contains("://",StringComparison.Ordinal)&&!resource&&!user)throw new ArgumentException("unsupported local URI",nameof(path));
        if(write&&resource)throw new UnauthorizedAccessException("res:// is read-only");
        return Path.GetFullPath(ProjectSettings.GlobalizePath(path));
    }
    public static Error Failure(Exception error)=>error switch
    {
        FileNotFoundException or DirectoryNotFoundException=>Error.FileNotFound,
        UnauthorizedAccessException=>Error.FileNoPermission,
        ArgumentException or InvalidOperationException or NotSupportedException=>Error.FileBadPath,
        _=>Error.FileCantOpen
    };
    public static bool Expected(Exception error)=>error is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException;
}

public sealed class FileAccess : GodotObject,IDisposable
{
    public enum ModeFlags { Read=1,Write=2,ReadWrite=3,WriteRead=7 }
    private const int MaxBuffer=64*1024*1024;
    [ThreadStatic] private static Error _openError;
    private readonly Stream _file;
    private Error _error;
    private FileAccess(Stream file)=>_file=file;
    public static FileAccess? Open(string path,ModeFlags flags)
    {
        try
        {
            var (mode,access)=flags switch
            {
                ModeFlags.Read=>(FileMode.Open,System.IO.FileAccess.Read),
                ModeFlags.Write=>(FileMode.Create,System.IO.FileAccess.Write),
                ModeFlags.ReadWrite=>(FileMode.Open,System.IO.FileAccess.ReadWrite),
                ModeFlags.WriteRead=>(FileMode.Create,System.IO.FileAccess.ReadWrite),
                _=>throw new ArgumentOutOfRangeException(nameof(flags))
            };
            Stream stream=(flags==ModeFlags.Read?ProjectSettings.OpenPackedResource(path):null)
                ??new FileStream(LocalPath.Resolve(path,flags!=ModeFlags.Read),mode,access,FileShare.Read);
            _openError=Error.Ok;return new(stream);
        }
        catch(Exception error) when(LocalPath.Expected(error))
        {_openError=LocalPath.Failure(error);return null;}
    }
    public static Error GetOpenError()=>_openError;
    public static bool FileExists(string path)
    {try{return ProjectSettings.PackedResourceSlice(path) is not null||File.Exists(LocalPath.Resolve(path));}catch(Exception error) when(LocalPath.Expected(error)){return false;}}
    public Error GetError()=>_error;
    public ulong GetLength()=>(ulong)_file.Length;
    public ulong GetPosition()=>(ulong)_file.Position;
    public bool EofReached()=>_error==Error.FileEof;
    public void Seek(ulong position)
    {
        if(position>long.MaxValue)throw new ArgumentOutOfRangeException(nameof(position));
        try{_file.Seek((long)position,SeekOrigin.Begin);_error=Error.Ok;}
        catch(IOException){_error=Error.FileCantRead;}
    }
    public byte[] GetBuffer(long length)
    {
        if(length is <0 or >MaxBuffer)throw new ArgumentOutOfRangeException(nameof(length));
        if(length==0)return [];
        if(!_file.CanRead){_error=Error.FileCantRead;return [];}
        int count=(int)Math.Min(length,Math.Max(0,_file.Length-_file.Position));
        var buffer=new byte[count];
        try
        {
            int n=_file.ReadAtLeast(buffer,count,throwOnEndOfStream:false);
            _error=n==length?Error.Ok:Error.FileEof;
            return n==count?buffer:buffer[..n];
        }
        catch(IOException){_error=Error.FileCantRead;return [];}
    }
    public bool StoreBuffer(byte[] buffer)
    {
        if(!_file.CanWrite){_error=Error.FileCantWrite;return false;}
        try{_file.Write(buffer);_error=Error.Ok;return true;}
        catch(IOException){_error=Error.FileCantWrite;return false;}
    }
    public static byte[] GetFileAsBytes(string path)
    {
        using var handle=Open(path,ModeFlags.Read);
        if(handle is null)return [];
        ulong size=handle.GetLength();
        if(size>MaxBuffer){_openError=Error.FileCantRead;return [];}
        return handle.GetBuffer((long)size);
    }
    public static string GetFileAsString(string path)
    {
        var data=GetFileAsBytes(path);
        var bytes=data.AsSpan();
        if(bytes.StartsWith(Encoding.UTF8.Preamble))bytes=bytes[Encoding.UTF8.Preamble.Length..];
        return Encoding.UTF8.GetString(bytes);
    }
    public void Close()=>Dispose();
    public void Dispose()=>_file.Dispose();
}

public sealed class DirAccess : GodotObject,IDisposable
{
    [ThreadStatic] private static Error _openError;
    private readonly string _directory;
    private DirAccess(string directory)=>_directory=directory;
    public static DirAccess? Open(string path)
    {
        try
        {
            string directory=LocalPath.Resolve(path);
            if(!Directory.Exists(directory)){_openError=Error.FileNotFound;return null;}
            _openError=Error.Ok;return new(directory);
        }
        catch(Exception error) when(LocalPath.Expected(error)){_openError=LocalPath.Failure(error);return null;}
    }
    public static Error GetOpenError()=>_openError;
    public static bool DirExistsAbsolute(string path){using var d=Open(path);return d is not null;}
    public static Error MakeDirRecursiveAbsolute(string path)
    {
        try{Directory.CreateDirectory(LocalPath.Resolve(path,write:true));return Error.Ok;}
        catch(Exception error) when(LocalPath.Expected(error)){return LocalPath.Failure(error);}
    }
    public static string[] GetFilesAt(string path){using var d=Open(path);return d?.GetFiles()??[];}
    public static string[] GetDirectoriesAt(string path){using var d=Open(path);return d?.GetDirectories()??[];}
    public string[] GetFiles()=>Entries(directories:false);
    public string[] GetDirectories()=>Entries(directories:true);
    private string[] Entries(bool directories)
    {
        try
        {
            var entries=directories?Directory.EnumerateDirectories(_directory):Directory.EnumerateFiles(_directory);
            return entries.Select(path=>Path.GetFileName(path)!).Order(StringComparer.Ordinal).ToArray();
        }
        catch(Exception error) when(LocalPath.Expected(error)){return [];}
    }
    public void Dispose(){}
}
