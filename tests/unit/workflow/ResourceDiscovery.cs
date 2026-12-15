using NetDot2D.Cli.Authoring;
using NetDot2D.Pack;

internal static partial class UnitChecks
{
    private static void ResourceDiscovery()
    {
        var temp = Directory.CreateTempSubdirectory("netdot-includes-");
        try
        {
            var project = temp.CreateSubdirectory("Game").FullName;
            var settings = Path.Combine(project, "project.godot");
            var script = Path.Combine(project, "Main.cs");
            var shader = Path.Combine(project, "effect.gdshader");
            const string config = """
                [application]
                run/main_scene="res://Main.tscn"
                [netdot2d]
                include=PackedStringArray("res://Dynamic.tscn", "res://Main.tscn", "res://Dynamic.tscn")
                """;
            const string main = """
                public partial class Main : Godot.Node
                {
                    void LoadRoom()
                    {
                        Godot.GD.Load<Godot.PackedScene>("res://Side.tscn");
                        ResourceLoader.Load<Shader>("res://effect.gdshader");
                        GD.Load<PackedScene>("res://optional/Maybe.tscn");
                        // GD.Load<PackedScene>("res://Unused.tscn");
                        Other.Load<PackedScene>("res://Unused.tscn");
                        GD.Print("res://Unused.tscn");
                        GD.Load<PackedScene>("res://Unused.tscn" + suffix);
                    }
                }
                """;
            File.WriteAllText(settings, config);
            File.WriteAllText(script, main);
            File.WriteAllText(shader, "shader_type canvas_item;");
            File.WriteAllText(Path.Combine(project, "Side.cs"), """
                public partial class Side : Godot.Node
                {
                    void Next()
                    {
                        GetTree()?.ChangeSceneToFile("res://Main.tscn");
                        GetTree()!.ChangeSceneToFile("res://Last.tscn");
                    }
                }
                """);
            foreach (string name in new[] { "Main", "Side", "Last", "Dynamic", "Unused" })
            {
                string ext = name is "Main" or "Side" ? $"[ext_resource type=\"Script\" path=\"res://{name}.cs\" id=\"1\"]\n" : "";
                File.WriteAllText(Path.Combine(project, name + ".tscn"),
                    $"[gd_scene format=3]\n{ext}[node name=\"{name}\" type=\"Node\"]\n" +
                    (ext.Length == 0 ? "" : "script = ExtResource(\"1\")\n"));
            }

            var inputs = new PackInputs();
            inputs.Track(settings);
            var output = temp.CreateSubdirectory("prepared").FullName;
            var loose = temp.CreateSubdirectory("export").FullName;
            new SourceExporter(project, loose, inputs).Export(null, "res://Dynamic.tscn");
            using (var file = File.OpenRead(Path.Combine(loose, PackBinary.SceneFileName)))
            {
                var pack = PackBinary.ReadScene(file);
                Check(pack.Scenes?.Keys.Order().SequenceEqual(["res://Dynamic.tscn", "res://Last.tscn", "res://Side.tscn"]) == true &&
                    pack.Shaders?.ContainsKey("res://effect.gdshader") == true, "automatic, recursive and explicit resources share one index");
            }
            File.Move(Path.Combine(loose, PackInputs.Bindings), Path.Combine(output, PackInputs.Bindings));
            Directory.CreateDirectory(Path.Combine(output, "payload"));
            PackArchive.Write(loose, Path.Combine(output, PackInputs.Archive));
            inputs.Save(output);
            bool Current() => PackInputs.IsCurrent(project, output, []);
            File.WriteAllText(script, main.Replace("Unused", "Noise"));
            Check(Current(), "unrelated string literals do not invalidate the pack");
            File.WriteAllText(script, main.Replace("Side.tscn", "Unused.tscn"));
            Check(!Current(), "changing a literal load invalidates the pack");
            File.WriteAllText(script, main);
            Check(Current(), "restoring resource references reuses the pack");
            Directory.CreateDirectory(Path.Combine(project, "optional"));
            File.Copy(Path.Combine(project, "Last.tscn"), Path.Combine(project, "optional", "Maybe.tscn"));
            Check(!Current(), "a previously missing optional resource now exists");
            foreach (var invalid in new[] { "\"res://Last.tscn\"", "[\"res://../escape.png\"]", "[\"res://file.txt\"]" })
            {
                File.WriteAllText(settings, config[..config.IndexOf("PackedStringArray", StringComparison.Ordinal)] + invalid);
                Reject(() => new SourceExporter(project, loose).Export(null), "invalid project include " + invalid);
            }
            Console.WriteLine("PASS project includes, script resource discovery, scene cycles and incremental changes");
        }
        finally { temp.Delete(recursive: true); }
    }
}
