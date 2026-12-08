using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

string[] excluded = ["FileDialog", "SpinBox"];
string[] included = ["LineEdit", "OptionButton"];
foreach (var profile in args)
{
    using var reader = new PEReader(File.OpenRead(Path.Combine(profile, "NetDot2D.Compatibility.dll")));
    var md = reader.GetMetadataReader();
    var types = md.TypeDefinitions.Select(md.GetTypeDefinition).Where(t => md.GetString(t.Namespace) == "Godot")
        .Select(t => md.GetString(t.Name)).ToHashSet(StringComparer.Ordinal);
    bool full = Path.GetFileName(profile) == "full";
    if (included.Any(t => !types.Contains(t)) || excluded.Any(t => types.Contains(t) != full))
        throw new InvalidOperationException($"Wrong trim set for {profile}: {string.Join(", ", types.Intersect(included.Concat(excluded)))}");
    long bytes = Directory.EnumerateFiles(profile).Where(f => !f.EndsWith(".pdb", StringComparison.Ordinal))
        .Sum(f => new FileInfo(f).Length);
    Console.WriteLine($"{Path.GetFileName(profile)}: {bytes} bytes; {string.Join(", ", types.Intersect(included.Concat(excluded)).Order())}");
}
