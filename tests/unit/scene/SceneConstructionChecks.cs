using Godot;
using NetDot2D.Pack;
using NetDot2D.Runtime;

internal static partial class UnitChecks
{
    private static NodeRecord PackedNode(string kind, string name, int parent = -1) =>
        new(parent, name, kind, null, 0, 0, 100, 60, 0, null, true, new());

    private static void SceneConstruction()
    {
        using var assets = new Assets(0, new PackFiles(AppContext.BaseDirectory));
        var geometry = new UiRecord([0, 0, 1, 1], [10, 20, -10, -20], 0, 0, 1, 1, 1, 0, 4);
        var root = PackedNode("Control", "Root") with { Ui = geometry, Script = "Receiver" };
        var binding = new ScriptBinding(root with
        {
            Fields = new()
            {
                ["Points"] = new(ExportFieldKind.Number, 42),
                ["Title"] = new(ExportFieldKind.String, Text: "Test"),
                ["Target"] = new(ExportFieldKind.NodePath, Text: "../Other"),
                ["Skin"] = new(ExportFieldKind.Texture),
                ["Next"] = new(ExportFieldKind.Scene)
            }
        }, assets);
        Check(binding.TryGetNumber("Points", out var points) && points == 42 &&
              binding.TryGetString("Title", out var title) && title == "Test" &&
              binding.TryGetNodePath("Target", out var target) && target.ToString() == "../Other" &&
              binding.TryGetTexture("Skin", out var skin) && skin is null &&
              binding.TryGetScene("Next", out var next) && next is null &&
              !binding.TryGetNumber("Missing", out _), "typed script properties distinguish omission and null");
        Reject(() => binding.TryGetString("Points", out _), "incorrect script property type");
        var button = PackedNode("Button", "Go", 0) with
        {
            Owner = 0,
            Unique = true,
            Groups = ["actions"],
            Connections = [new(0, SceneSignal.Pressed, "OnPressed")]
        };
        var created = new List<Node>();
        var profile = new PackedNodeProfile((kind, name) =>
        {
            Node node = kind switch
            {
                "Button" => new Button(),
                "Control" => new Control(),
                _ => throw new InvalidDataException("Unknown test node.")
            };
            created.Add(node);
            return node;
        }, static _ => { });
        SceneBinder Binder(params NodeRecord[] records) =>
            new(new(ScenePack.CurrentVersion, 100, 60, records), assets, static (_, _) => { }, profile, _ =>
            {
                var receiver = new SceneReceiver();
                created.Add(receiver);
                return receiver;
            });

        var binder = Binder(root, button);
        var a = (SceneReceiver)binder.CreateEntry();
        var b = (SceneReceiver)binder.CreateEntry();
        a.AnchorLeft = .25f;
        a.OffsetTop = 75;
        Check(b.AnchorLeft == 0 && b.OffsetTop == 20 && geometry.Anchors[0] == 0 && geometry.Offsets[1] == 20,
            "instances own their anchor and offset arrays");
        var go = a.GetNode<Button>("%Go");
        Check(go.Owner == a && go.IsInGroup("actions"), "owner and group bound while detached");
        go.Press();
        Check(a.Presses == 1 && b.Presses == 0, "scene handlers resolve within one instance");
        a.RemoveChild(go);
        a.Free();
        go.Press();
        Check(a.Presses == 1, "detached signal source disconnects on target release");
        go.Free();
        b.Free();
        created.Clear();

        Reject(() => Binder().CreateEntry(), "empty packed scene");
        Reject(() => Binder(root, button with { Parent = 3 }).CreateEntry(), "invalid parent");
        Reject(() => Binder(root, button, button with { Name = "Next", Owner = 1 }).CreateEntry(),
            "sibling cannot be an owner");
        Check(created.Count == 0, "malformed topology is rejected before calling script constructors");
        Reject(() => Binder(root, button, button with { Name = "Next", Connections = [new(0, SceneSignal.Pressed, "Missing")] })
            .CreateEntry(), "missing authored handler");
        Check(created.Count == 3 && created.All(n => n.IsFreed), "failed fixup frees partially built nodes");
        created.Clear();
        Reject(() => Binder(root, button with { Ui = geometry with { Offsets = [] } }).CreateEntry(),
            "invalid control geometry");
        Check(created.All(n => n.IsFreed), "failed property binding frees partially built nodes");
        Console.WriteLine("PASS detached scene construction, per-instance geometry, owner validation and failed binding cleanup");
    }

    private sealed class SceneReceiver : Control, IAuthoredSignalTarget
    {
        public int Presses;
        public Delegate? GetHandler(SceneSignal signal, string method) =>
            (signal, method) == (SceneSignal.Pressed, "OnPressed") ? (Action)(() => Presses++) : null;
    }
}
