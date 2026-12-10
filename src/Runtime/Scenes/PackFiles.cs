using NetDot2D.Pack;

namespace NetDot2D.Runtime;

internal sealed class PackFiles
{
    private readonly PackArchive? _archive;
    public string Directory { get; }

    public PackFiles(string path)
    {
        path = Path.GetFullPath(path);
        if (System.IO.Directory.Exists(path)) Directory = path;
        else
        {
            _archive = PackArchive.Read(path);
            Directory = Path.GetDirectoryName(path)!;
        }
    }

    public bool IsArchive => _archive is not null;
    public string PhysicalPath(string key) => Path.Combine(Directory, key);
    public bool Exists(string key) => _archive is null ? File.Exists(PhysicalPath(key)) : _archive.TryGet(key, out _);
    public Stream Open(string key) => _archive is null ? File.OpenRead(PhysicalPath(key)) : _archive.Open(key);
    public (string Path, long Offset, long Length)? FindSlice(string key) =>
        _archive is not null && _archive.TryGet(key, out var entry) ? (_archive.Path, entry.Offset, entry.Length) : null;

    public byte[] ReadAllBytes(string key)
    {
        if (_archive is null) return File.ReadAllBytes(PhysicalPath(key));
        using var stream = _archive.Open(key);
        if (stream.Length > Array.MaxLength) throw new InvalidDataException("archive entry is too large: " + key);
        byte[] data = GC.AllocateUninitializedArray<byte>((int)stream.Length);
        stream.ReadExactly(data);
        return data;
    }
}
