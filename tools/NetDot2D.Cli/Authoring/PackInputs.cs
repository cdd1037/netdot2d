using System.Security.Cryptography;
using System.Text.Json;
using NetDot2D.Pack;

namespace NetDot2D.Cli.Authoring;

// A successful export records what it actually read, including optional sidecars that did not exist.
internal sealed class PackInputs
{
    internal const string Name = "pack-inputs.json";
    internal const string Bindings = "Bindings.g.cs";
    internal const string Archive = "payload/" + PackArchive.DefaultFileName;

    // Sync tools may preserve timestamps while overwriting a file, or touch a
    // file without changing it. Cache identity is the content, including absence.
    public static string? Digest(string path)
    {
        if (!File.Exists(path)) return null;
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    public sealed record ScriptInput(string? Stamp, string Shape);

    public string[] Options { get; init; } = [];
    public Dictionary<string, string?> Files { get; init; } = new(StringComparer.Ordinal);
    public Dictionary<string, ScriptInput> Scripts { get; init; } = new(StringComparer.Ordinal);
    public string[]? UidCandidates { get; set; }
    public Dictionary<string, string?> Outputs { get; set; } = new(StringComparer.Ordinal);

    public void Track(string file)
    {
        if (!Files.ContainsKey(file)) Files.Add(file, Digest(file));
    }
    public void TrackScript(string file, string? stamp, string shape) => Scripts.TryAdd(file, new(stamp, shape));

    public static bool IsCurrent(string project, string output, string[] options)
    {
        var path = Path.Combine(output, Name);
        if (!File.Exists(path)) return false;
        PackInputs? previous;
        try { previous = JsonSerializer.Deserialize<PackInputs>(File.ReadAllText(path)); }
        catch (JsonException) { return false; }
        if (previous is not { Options: not null, Files: not null, Outputs: not null, Scripts: not null } ||
            !previous.Options.SequenceEqual(options) ||
            !previous.Files.ContainsKey(Path.Combine(project, "project.godot")) ||
            previous.Files.Any(input => Digest(input.Key) != input.Value) ||
            previous.Outputs.Count != 2 ||
            !MatchesOutput(Bindings) || !MatchesOutput(Archive) ||
            previous.UidCandidates is { } candidates &&
                !candidates.SequenceEqual(SourceExporter.MainSceneCandidates(project)))
            return false;

        bool MatchesOutput(string key) => previous.Outputs.TryGetValue(key, out var expected) &&
            expected is not null && Digest(Path.Combine(output, key)) == expected;

        bool changed = false;
        foreach (var (file, script) in previous.Scripts)
        {
            if (script is null) return false;
            var stamp = Digest(file);
            if (stamp == script.Stamp) continue;
            if (stamp is null || SourceExporter.ScriptShape(file) != script.Shape) return false;
            previous.Scripts[file] = script with { Stamp = stamp };
            changed = true;
        }
        if (changed) previous.Write(path);
        return true;
    }

    internal void Save(string output)
    {
        foreach (var key in new[] { Bindings, Archive })
            Outputs[key] = Digest(Path.Combine(output, key)) ?? throw new FileNotFoundException("Missing prepared file", key);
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
