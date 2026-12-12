using System.Text;
using System.IO.Compression;
using System.Security.Cryptography;

namespace NetDot2D.Pack;

// Optional outer container: the individual scene, texture, shader and audio formats do not change.
internal sealed class PackArchive
{
    internal const string DefaultFileName = "pack.ndpack";
    internal const string NoticeFileName = "THIRD-PARTY-NOTICES.txt";
    private const uint Magic = 0x4b50444e; // NDPK
    private const int Version = 1, HeaderBytes = 20, MaxEntries = 250_000, MaxNameBytes = 1024;
    // [ELF apphost][unchanged ndpack][Brotli bridge][three LE64 lengths][SHA-256][signature]
    private static ReadOnlySpan<byte> ExecutableFooter=>"NetDot2D-ExePack2"u8;
    private const int BridgeHashBytes=32;
    private const long MaxBridgeBytes=128*1024*1024;
    private static int TrailerBytes=>ExecutableFooter.Length+3*sizeof(long)+BridgeHashBytes;
    private readonly record struct EmbeddedLayout(long PackOffset,long PackLength,long BridgeOffset,long StoredLength,long BridgeLength,byte[] Hash);
    internal readonly record struct EmbeddedBridge(string Path,long Offset,long StoredLength,long Length,byte[] Hash)
    {
        public Stream OpenCompressed()=>new SliceStream(Path,Offset,StoredLength);
    }
    private const uint ElfMagic=0x464c457f;
    private const long MaxIndexBytes = 64 * 1024 * 1024;
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private readonly Dictionary<string, (long Offset, long Length)> _entries;
    public string Path { get; }

    private PackArchive(string path, Dictionary<string, (long, long)> entries)
    { Path = path; _entries = entries; }

    internal static PackArchive Read(string path)
    {
        path = System.IO.Path.GetFullPath(path);
        using var file=File.OpenRead(path);
        if(!HasExecutableFooter(file))return ReadIndex(path,file,0);
        var layout=ReadExecutableLayout(file);
        using var part=new SliceStream(path,layout.PackOffset,layout.PackLength);
        return ReadIndex(path,part,layout.PackOffset);
    }

    // Native code is loaded only from the running host, never an external pack.
    internal static EmbeddedBridge? ReadExecutableBridge(string? executable)
    {
        if(!HasExecutablePack(executable))return null;
        using var file=File.OpenRead(executable!);
        var layout=ReadExecutableLayout(file);
        return new(executable!,layout.BridgeOffset,layout.StoredLength,layout.BridgeLength,layout.Hash);
    }

    private static EmbeddedLayout ReadExecutableLayout(FileStream file)
    {
        long end=file.Length-TrailerBytes;
        if(end<4)throw new InvalidDataException("invalid NetDot2D executable trailer");
        file.Position=end;
        using var trailer=new BinaryReader(file,Utf8,leaveOpen:true);
        long pack=trailer.ReadInt64(),stored=trailer.ReadInt64(),bridge=trailer.ReadInt64();
        if(pack<HeaderBytes||pack>end-4||stored<1||stored>end-4-pack||
           stored>MaxBridgeBytes||bridge<4||bridge>MaxBridgeBytes)
            throw new InvalidDataException("invalid embedded NetDot2D payload length");
        var hash=trailer.ReadBytes(BridgeHashBytes);
        if(hash.Length!=BridgeHashBytes)throw new EndOfStreamException("truncated embedded bridge checksum");
        return new(end-stored-pack,pack,end-stored,stored,bridge,hash);
    }

    // Discovery only checks the marker. Corrupt embedded archives must fail when
    // opened, rather than silently selecting a sibling pack.
    internal static bool HasExecutablePack(string? path)
    {
        if(path is null||!File.Exists(path))return false;
        try { using var file=File.OpenRead(path);return HasExecutableFooter(file); }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException) { return false; }
    }

    private static bool HasExecutableFooter(FileStream file)
    {
        if(file.Length<4+TrailerBytes)return false;
        using var reader=new BinaryReader(file,Utf8,leaveOpen:true);
        uint magic=reader.ReadUInt32();
        bool found=false;
        if(magic==ElfMagic)
        {
            file.Position=file.Length-ExecutableFooter.Length;
            Span<byte> marker=stackalloc byte[ExecutableFooter.Length];
            file.ReadExactly(marker);
            found=marker.SequenceEqual(ExecutableFooter);
        }
        file.Position=0;
        return found;
    }

    internal static void EmbedInExecutable(string executable,string pack,string bridge,string output)
    {
        if(!OperatingSystem.IsLinux())throw new PlatformNotSupportedException("the executable-pack prototype requires Linux ELF");
        using var host=File.OpenRead(executable);
        using var hostReader=new BinaryReader(host,Utf8,leaveOpen:true);
        if(host.Length<4||hostReader.ReadUInt32()!=ElfMagic)
            throw new InvalidDataException("expected a Linux ELF apphost");
        host.Position=0;
        if(HasExecutableFooter(host))throw new InvalidDataException("apphost already contains an embedded resource archive");

        using var source=File.OpenRead(pack);
        _=ReadIndex(pack,source,0);
        source.Position=0;
        using var native=File.OpenRead(bridge);
        using var libraryReader=new BinaryReader(native,Utf8,leaveOpen:true);
        if(native.Length<4||native.Length>MaxBridgeBytes||libraryReader.ReadUInt32()!=ElfMagic)
            throw new InvalidDataException("expected a Linux ELF native bridge");
        native.Position=0;
        byte[] checksum=SHA256.HashData(native);
        native.Position=0;
        output=System.IO.Path.GetFullPath(output);
        if(File.Exists(output))throw new IOException("embedded executable output already exists: "+output);
        var mode=File.GetUnixFileMode(executable)&(UnixFileMode)0x1ff;
        string temp=output+"."+Guid.NewGuid().ToString("N")+".tmp";
        bool ownTemp=false;
        try
        {
            using(var target=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                ownTemp=true;
                host.CopyTo(target);
                source.CopyTo(target);
                long bridgeStart=target.Position;
                using(var compressed=new BrotliStream(target,CompressionLevel.Optimal,leaveOpen:true))
                    native.CopyTo(compressed);
                long stored=target.Position-bridgeStart;
                using var trailer=new BinaryWriter(target,Utf8,leaveOpen:true);
                trailer.Write(source.Length);
                trailer.Write(stored);
                trailer.Write(native.Length);
                trailer.Write(checksum);
                trailer.Write(ExecutableFooter);
            }
            File.SetUnixFileMode(temp,mode);
            File.Move(temp,output);
        }
        finally { if(ownTemp)File.Delete(temp); }
    }

    private static PackArchive ReadIndex(string path,Stream file,long baseOffset)
    {
        using var reader=new BinaryReader(file,Utf8,leaveOpen:true);
        if (reader.ReadUInt32() != Magic || reader.ReadInt32() != Version)
            throw new InvalidDataException("unsupported NetDot2D resource archive");
        int count = reader.ReadInt32();
        long index = reader.ReadInt64(), length = file.Length;
        if (count is < 1 or > MaxEntries || index < HeaderBytes || index > length ||
            length - index > MaxIndexBytes || length - index < 21L * count)
            throw new InvalidDataException("invalid resource archive index");
        file.Position = index;
        var entries = new Dictionary<string, (long, long)>(count, StringComparer.Ordinal);
        long next = HeaderBytes;
        for (int i = 0; i < count; i++)
        {
            int size = reader.ReadInt32();
            long offset = reader.ReadInt64(), bytes = reader.ReadInt64();
            if (size is < 1 or > MaxNameBytes || offset != next || bytes < 0 || bytes > index - offset)
                throw new InvalidDataException("invalid resource archive entry");
            var nameBytes = reader.ReadBytes(size);
            if (nameBytes.Length != size) throw new EndOfStreamException("truncated resource archive name");
            string name = Utf8.GetString(nameBytes);
            if (!IsName(name) || !entries.TryAdd(name, (baseOffset+offset, bytes)))
                throw new InvalidDataException("invalid or duplicate resource archive path");
            next += bytes;
        }
        if (next != index || file.Position != length || !entries.ContainsKey(PackBinary.SceneFileName))
            throw new InvalidDataException("incomplete resource archive");
        return new(path, entries);
    }

    internal bool TryGet(string name, out (long Offset, long Length) entry) => _entries.TryGetValue(name, out entry);

    internal Stream Open(string name)
    {
        if (!_entries.TryGetValue(name, out var entry))
            throw new FileNotFoundException("resource is not in the archive: " + name, name);
        return new SliceStream(Path, entry.Offset, entry.Length);
    }

    internal static void Write(string directory, string output)
    {
        directory = System.IO.Path.GetFullPath(directory);
        output = System.IO.Path.GetFullPath(output);
        if (File.Exists(output)) throw new IOException("resource archive output already exists: " + output);
        if (!File.Exists(System.IO.Path.Combine(directory, PackBinary.SceneFileName)))
            throw new InvalidDataException("input must be an exported NetDot2D pack with scene.ndb");
        var walk = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = false,
            AttributesToSkip = FileAttributes.ReparsePoint };
        var items = Directory.EnumerateFiles(directory, "*", walk)
            .Select(path => (Path: path, Name: System.IO.Path.GetRelativePath(directory, path)
                .Replace(System.IO.Path.DirectorySeparatorChar, '/')))
            .Where(item => item.Name != NoticeFileName)
            .Take(MaxEntries + 1).OrderBy(x => x.Name, StringComparer.Ordinal).ToArray();
        long indexBytes = 0;
        foreach (var item in items)
        {
            int size = Utf8.GetByteCount(item.Name);
            indexBytes += 20 + size;
            if (!IsName(item.Name) || size > MaxNameBytes || indexBytes > MaxIndexBytes)
                throw new InvalidDataException("resource archive path or index exceeds limits");
        }
        if (items.Length > MaxEntries || !items.Any(x => x.Name == PackBinary.SceneFileName))
            throw new InvalidDataException("invalid resource archive input");
        string temp = output + "." + Guid.NewGuid().ToString("N") + ".tmp";
        bool ownTemp = false;
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                ownTemp = true;
                using var writer = new BinaryWriter(stream);
                writer.Write(Magic);
                writer.Write(Version);
                writer.Write(items.Length);
                writer.Write(0L);
                var entries = new (long Offset, long Length)[items.Length];
                for (int i = 0; i < items.Length; i++)
                {
                    using var source = File.OpenRead(items[i].Path);
                    long start = stream.Position;
                    source.CopyTo(stream);
                    entries[i] = (start, stream.Position - start);
                }
                long index = stream.Position;
                for (int i = 0; i < items.Length; i++)
                {
                    byte[] name = Utf8.GetBytes(items[i].Name);
                    writer.Write(name.Length);
                    writer.Write(entries[i].Offset);
                    writer.Write(entries[i].Length);
                    writer.Write(name);
                }
                stream.Position = 12;
                writer.Write(index);
            }
            File.Move(temp, output);
        }
        finally { if (ownTemp) File.Delete(temp); }
    }

    private static bool IsName(string name) =>
        !name.Any(c => c is '\\' or ':' || char.IsControl(c)) &&
        name.Split('/').All(part => part is not ("" or "." or ".."));

    private sealed class SliceStream : Stream
    {
        private readonly FileStream _file;
        private readonly long _offset, _length;
        private long _position;
        internal SliceStream(string path, long offset, long length)
        {
            var file = File.OpenRead(path);
            try
            {
                if (offset > file.Length || length > file.Length - offset)
                    throw new EndOfStreamException("resource archive changed");
                file.Position = offset;
            }
            catch { file.Dispose(); throw; }
            _file = file; _offset = offset; _length = length;
        }
        public override bool CanRead => _file.CanRead;
        public override bool CanSeek => _file.CanSeek;
        public override bool CanWrite => false;
        public override long Length => _length;
        public override long Position { get => _position; set => Seek(value, SeekOrigin.Begin); }
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override int Read(Span<byte> buffer)
        {
            int n = _file.Read(buffer[..(int)Math.Min(buffer.Length, _length - _position)]);
            _position += n;
            return n;
        }
        public override long Seek(long offset, SeekOrigin origin)
        {
            long start = origin switch
            {
                SeekOrigin.Begin => 0, SeekOrigin.Current => _position, SeekOrigin.End => _length,
                _ => throw new ArgumentOutOfRangeException(nameof(origin))
            };
            if (offset < -start || offset > _length - start)
                throw new IOException("seek outside resource archive entry");
            long position = start + offset;
            _file.Position = _offset + position;
            return _position = position;
        }
        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { if (disposing) _file.Dispose(); base.Dispose(disposing); }
    }
}
