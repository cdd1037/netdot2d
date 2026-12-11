using System.IO.Compression;
using System.Security.Cryptography;
using NetDot2D.Pack;

namespace NetDot2D.Runtime;

internal static class EmbeddedBridgeCache
{
    internal static string Materialize(PackArchive.EmbeddedBridge bridge)
    {
        if(!OperatingSystem.IsLinux())throw new PlatformNotSupportedException("the single-file prototype requires Linux");
        string baseDir=Environment.GetEnvironmentVariable("XDG_CACHE_HOME")??"";
        if(!Path.IsPathFullyQualified(baseDir))
        {
            string home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if(!Path.IsPathFullyQualified(home))throw new IOException("cannot find a writable cache for the embedded native bridge");
            baseDir=Path.Combine(home,".cache");
        }
        string dir=Path.Combine(baseDir,"NetDot2D-single-file");
        Directory.CreateDirectory(dir,UnixFileMode.UserRead|UnixFileMode.UserWrite|UnixFileMode.UserExecute);
        const UnixFileMode otherUsers=UnixFileMode.GroupRead|UnixFileMode.GroupWrite|UnixFileMode.GroupExecute|
            UnixFileMode.OtherRead|UnixFileMode.OtherWrite|UnixFileMode.OtherExecute;
        if(new DirectoryInfo(dir).LinkTarget is not null||(File.GetUnixFileMode(dir)&otherUsers)!=0)
            throw new IOException("embedded native bridge cache must be a private directory");
        string destination=Path.Combine(dir,Convert.ToHexString(bridge.Hash)+".so");
        if(new FileInfo(destination).LinkTarget is not null)
            throw new IOException("embedded native bridge cache entry must not be a symbolic link");
        if(File.Exists(destination)&&Verify(destination,bridge))return destination;

        string temp=destination+"."+Guid.NewGuid().ToString("N")+".tmp";
        bool ownsTemp=false;
        try
        {
            using(var source=bridge.OpenCompressed())
            using(var decoded=new BrotliStream(source,CompressionMode.Decompress))
            using(var target=new FileStream(temp,new FileStreamOptions
            {
                Mode=FileMode.CreateNew,Access=FileAccess.Write,Share=FileShare.None,
                UnixCreateMode=UnixFileMode.UserRead|UnixFileMode.UserWrite
            }))
            {
                ownsTemp=true;
                byte[] buffer=new byte[64*1024];
                long remaining=bridge.Length;
                while(remaining>0)
                {
                    int n=(int)Math.Min(buffer.Length,remaining);
                    decoded.ReadExactly(buffer.AsSpan(0,n));
                    target.Write(buffer,0,n);
                    remaining-=n;
                }
                if(decoded.ReadByte()!=-1)throw new InvalidDataException("embedded native bridge exceeds its recorded length");
            }
            if(!Verify(temp,bridge))throw new InvalidDataException("invalid embedded native bridge checksum");
            File.Move(temp,destination,overwrite:true);
            return destination;
        }
        finally { if(ownsTemp)File.Delete(temp); }
    }

    private static bool Verify(string file,PackArchive.EmbeddedBridge bridge)
    {
        using var stream=File.OpenRead(file);
        return stream.Length==bridge.Length&&SHA256.HashData(stream).AsSpan().SequenceEqual(bridge.Hash);
    }
}
