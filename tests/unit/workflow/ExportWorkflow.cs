using System.Reflection.PortableExecutable;
using NetDot2D.Cli.Authoring;
using NetDot2D.Pack;

internal static partial class UnitChecks
{
    // The exporter ships in a single package for all build hosts. Roslyn
    // binaries copied from an SDK can be specific to its OS and architecture.
    private static void PortableExporter()
    {
        foreach (var file in new[] { "Microsoft.CodeAnalysis.dll", "Microsoft.CodeAnalysis.CSharp.dll" })
        {
            using var stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, file));
            using var image = new PEReader(stream);
            var header = image.PEHeaders.CorHeader;
            Check(header is not null && (header.Flags & (CorFlags.ILOnly | CorFlags.Requires32Bit)) == CorFlags.ILOnly &&
                  header.ManagedNativeHeaderDirectory.Size == 0,
                $"{file} must contain portable IL for Windows, Linux and macOS build hosts");
        }
        Console.WriteLine("PASS exporter ships portable Roslyn assemblies");
    }

    private static void ExportWorkflow()
    {
        var temp = Directory.CreateTempSubdirectory("netdot-export-");
        try
        {
            string project = temp.CreateSubdirectory("Game With Spaces").FullName;
            string settings = Path.Combine(project, "project.godot");
            string scene = Path.Combine(project, "Entry.tscn");
            string script = Path.Combine(project, "Entry.cs");
            string output = Path.Combine(temp.FullName, "prepared");
            string bindings = Path.Combine(output, PackInputs.Bindings);
            string archive = Path.Combine(output, PackInputs.Archive);
            string receipt = Path.Combine(output, PackInputs.Name);
            File.WriteAllText(settings, """
                config_version=5
                [application]
                run/main_scene="res://Entry.tscn"
                """);
            File.WriteAllText(scene, """
                [gd_scene format=3]
                [ext_resource type="Script" path="res://Entry.cs" id="1"]
                [node name="Entry" type="Node"]
                script = ExtResource("1")
                Lives = 3
                [node name="Clock" type="Timer" parent="."]
                wait_time = 0.25
                [connection signal="timeout" from="Clock" to="." method="Next"]
                """);
            const string source = """
                using Godot;
                namespace Demo;
                public partial class Entry : Node
                {
                    [Export] public int Lives { get; set; }
                    private void Next() { Lives--; }
                }
                """;
            File.WriteAllText(script, source);
            string[] options = ["test", "vulkan"];

            void Export()
            {
                var inputs = new PackInputs { Options = options };
                inputs.Track(settings);
                string stage = temp.CreateSubdirectory(Guid.NewGuid().ToString("N")).FullName;
                string loose = temp.CreateSubdirectory(Guid.NewGuid().ToString("N")).FullName;
                new SourceExporter(project, loose, inputs).Export(null, []);
                File.Move(Path.Combine(loose, PackInputs.Bindings), Path.Combine(stage, PackInputs.Bindings));
                Directory.CreateDirectory(Path.Combine(stage, "payload"));
                PackArchive.Write(loose, Path.Combine(stage, PackInputs.Archive));
                PreparedPack.Publish(stage, output, inputs);
            }

            bool Current() => PackInputs.IsCurrent(project, output, options);
            Export();
            Check(Current() && !PackInputs.IsCurrent(project, output, ["other"]), "cache tracks exporter options");
            using (var stream = PackArchive.Read(archive).Open(PackBinary.SceneFileName))
            {
                var nodes = PackBinary.ReadScene(stream).Nodes;
                Check(nodes[0].Fields["Lives"] is { Kind: ExportFieldKind.Number, Number: 3 } &&
                    nodes[1].Connections is [{ Target: 0, Signal: SceneSignal.Timeout, Method: "Next" }],
                    "source scene loads through the generated binary reader");
                var inconsistent = nodes[0] with
                {
                    Fields = new() { ["Lives"] = new(ExportFieldKind.String, Text: "three") }
                };
                Reject(() => GameBindings.Write(temp.FullName, new ScenePack(ScenePack.CurrentVersion, 1, 1,
                    nodes, Scenes: new() { ["res://Other.tscn"] = [inconsistent] })),
                    "inconsistent script fields across scenes");
            }
            string original = File.ReadAllText(bindings);
            Check(original.Contains("TryGetNumber") && original.Contains("SceneSignal.Timeout"),
                "generated script fields and signal receivers");
            var stamp = File.GetLastWriteTimeUtc(scene);
            File.SetLastWriteTimeUtc(scene, stamp.AddHours(-1));
            Check(Current(), "touching an unchanged dependency keeps the pack");
            File.WriteAllText(script, source.Replace("Lives--", "Lives++"));
            Check(Current() && Current(), "method-only edit updates the cached script fingerprint");
            File.WriteAllText(script, source.Replace("Demo", "Other"));
            Check(!Current(), "script namespace changes invalidate bindings");
            File.WriteAllText(script, source);
            File.WriteAllText(scene, File.ReadAllText(scene).Replace("Lives = 3", "Lives = 4"));
            File.SetLastWriteTimeUtc(scene, stamp);
            Check(!Current(), "same size and timestamp cannot hide a changed asset");
            var ownedByCaller = Path.Combine(output, "keep.txt");
            File.WriteAllText(ownedByCaller, "keep");
            var bindingStamp = File.GetLastWriteTimeUtc(bindings);
            Export();
            Check(Current() && File.ReadAllText(ownedByCaller) == "keep" &&
                File.GetLastWriteTimeUtc(bindings) == bindingStamp, "publish preserves unrelated and unchanged files");

            // Make the second install fail after replacing the first. Both the old
            // binding and receipt must survive on platforms with different file locks.
            string priorReceipt = File.ReadAllText(receipt);
            File.Move(archive, archive + ".saved");
            Directory.CreateDirectory(archive);
            File.WriteAllText(script, source.Replace("Demo", "Other"));
            try { Export(); throw new InvalidOperationException("expected publication failure"); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            Check(File.ReadAllText(bindings) == original && File.ReadAllText(receipt) == priorReceipt &&
                File.Exists(ownedByCaller), "failed publish restores the last successful files");
            Directory.Delete(archive);
            File.Move(archive + ".saved", archive);
            File.WriteAllText(script, source);
            Check(Current(), "rolled back cache remains usable");
            File.WriteAllText(receipt, """{"Files":null}""");
            Check(!Current(), "incomplete cache is treated as a miss");
            // Exercise lookup in a project with editor caches and ignored folders.
            // Rechecking a receipt must use the same traversal as the exporter.
            File.WriteAllText(settings, File.ReadAllText(settings).Replace("res://Entry.tscn", "uid://entry"));
            File.WriteAllText(scene, File.ReadAllText(scene).Replace("[gd_scene format=3]", "[gd_scene format=3 uid=\"uid://entry\"]"));
            string hidden = Directory.CreateDirectory(Path.Combine(project, ".godot", "editor")).FullName;
            string excluded = Directory.CreateDirectory(Path.Combine(project, "fixtures")).FullName;
            string marker = Path.Combine(excluded, ".gdignore");
            File.WriteAllText(marker, "");
            File.Copy(scene, Path.Combine(hidden, "Backup.tscn"));
            File.Copy(scene, Path.Combine(project, ".Draft.tscn"));
            File.Copy(scene, Path.Combine(excluded, "Other.tscn"));
            Export();
            Check(Current() && SourceExporter.MainSceneCandidates(project).SequenceEqual([scene]),
                "UID search skips dot paths and .gdignore on every platform");
            File.Delete(marker);
            Check(!Current(), "newly visible UID candidate invalidates the cache");
            try { Export(); throw new Exception("duplicate scene UID was accepted"); }
            catch (NetDot2D.Cli.UsageException error) when (error.Message.Contains("uid://entry matches")) { }
            File.WriteAllText(marker, "");
            Check(Current(), "hiding a duplicate restores the previous receipt");
            Console.WriteLine("PASS source export, typed bindings, UID discovery, cache invalidation and publication rollback");
        }
        finally { temp.Delete(recursive: true); }
    }
}
