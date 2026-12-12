using System.Text.Json;
using NetDot2D.Pack;

namespace NetDot2D.Cli.Authoring;

// A successful export records what it actually read, including optional sidecars that did not exist.
internal sealed class PackInputs
{
    private const string Name = "pack-inputs.json";

    public sealed record FileStamp(long Length, long WriteTicks, long CreationTicks, FileAttributes Attributes)
    {
        public static FileStamp? Read(string path)
        {
            var file = new FileInfo(path);
            return file.Exists ? new(file.Length, file.LastWriteTimeUtc.Ticks, file.CreationTimeUtc.Ticks, file.Attributes) : null;
        }
    }

    public sealed record ScriptInput(FileStamp? Stamp, string Shape);

    public string[] Options { get; init; } = [];
    public Dictionary<string, FileStamp?> Files { get; init; } = new(StringComparer.Ordinal);
    public Dictionary<string, ScriptInput> Scripts { get; init; } = new(StringComparer.Ordinal);
    public string[]? UidCandidates { get; set; }
    public Dictionary<string, FileStamp?> Outputs { get; set; } = new(StringComparer.Ordinal);

    public void Track(string file) => Files.TryAdd(file, FileStamp.Read(file));
    public void TrackScript(string file, FileStamp? stamp, string shape) => Scripts.TryAdd(file, new(stamp, shape));

    public static bool IsCurrent(string project, string output, string[] options)
    {
        var path = Path.Combine(output, Name);
        if (!File.Exists(path)) return false;
        PackInputs? previous;
        try { previous = JsonSerializer.Deserialize<PackInputs>(File.ReadAllText(path)); }
        catch (JsonException) { return false; }
        if (previous is null || !previous.Options.SequenceEqual(options) ||
            previous.Files.Any(input => FileStamp.Read(input.Key) != input.Value) ||
            !previous.Outputs.ContainsKey("Bindings.g.cs") ||
            !previous.Outputs.ContainsKey("payload/" + PackArchive.DefaultFileName) ||
            previous.Outputs.Any(file => FileStamp.Read(Path.Combine(output, file.Key)) != file.Value) ||
            previous.UidCandidates is { } candidates &&
                !candidates.SequenceEqual(SourceExporter.MainSceneCandidates(project)))
            return false;

        bool changed = false;
        foreach (var (file, script) in previous.Scripts)
        {
            var stamp = FileStamp.Read(file);
            if (stamp == script.Stamp) continue;
            if (stamp is null || SourceExporter.ScriptShape(file) != script.Shape) return false;
            previous.Scripts[file] = script with { Stamp = stamp };
            changed = true;
        }
        if (changed) previous.Write(path);
        return true;
    }

    public void Save(string output)
    {
        Outputs = Directory.EnumerateFiles(output, "*", SearchOption.AllDirectories)
            .ToDictionary(path => Path.GetRelativePath(output, path).Replace(Path.DirectorySeparatorChar, '/'),
                FileStamp.Read, StringComparer.Ordinal);
        Write(Path.Combine(output, Name));
    }

    private void Write(string path)
    {
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(this));
            File.Move(temp, path, overwrite: true);
        }
        finally { File.Delete(temp); }
    }
}
