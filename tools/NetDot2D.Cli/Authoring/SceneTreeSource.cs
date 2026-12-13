namespace NetDot2D.Cli.Authoring;

internal sealed record AuthoredValue(Value Value, TextScene Document, AuthoredNode? SceneRoot = null);
internal sealed record TextScene(string Path, Section[] Sections)
{
    public Section Lookup(string kind, string id, Value at) => Sections.FirstOrDefault(s =>
        s.Kind == kind && s.Header.GetValueOrDefault("id")?.Data is string sId && sId == id)
        ?? throw at.Error($"missing {kind} id {id}");
}
internal sealed class AuthoredNode(string name, string kind, string at)
{
    public string Name { get; set; } = name;
    public string Kind { get; } = kind;
    public string At { get; } = at;
    public AuthoredNode? Owner { get; set; }
    public Dictionary<string,AuthoredValue> Properties { get; } = new(StringComparer.Ordinal);
    public List<AuthoredNode> Children { get; } = [];
    public HashSet<string> Groups { get; } = new(StringComparer.Ordinal);
    public List<AuthoredConnection>? Connections { get; set; }

    public AuthoredNode Find(string path, Value at)
    {
        var node = this;
        if (path == ".") return node;
        foreach (var part in path.Split('/'))
            node = node.Children.Find(c => c.Name == part) ?? throw at.Error($"node path not found: {path}");
        return node;
    }
}

internal sealed partial class SourceExporter
{
    private readonly Dictionary<string,TextScene> _documents = new(StringComparer.Ordinal);
    private readonly HashSet<string> _opening = new(StringComparer.Ordinal);
    private TextScene Open(string path)
    {
        if (!_documents.TryGetValue(path, out var doc))
            _documents[path] = doc = new(path, GodotText.Read(FilePath(path), path));
        return doc;
    }

    private string External(AuthoredValue value)
    {
        string id = value.Value.AsCall("ExtResource", 1).Args[0].Text();
        return value.Document.Lookup("ext_resource", id, value.Value).Need("path").Text();
    }

    private (Section Resource, TextScene Document) Resource(AuthoredValue value, string type)
    {
        var (resource, document, actual) = ReadResource(value);
        if (actual != type) throw value.Value.Error($"expected a {type} resource, got {actual}");
        return (resource, document);
    }

    private (Section Resource, TextScene Document, string Type) ReadResource(AuthoredValue value)
    {
        if (value.Value.Data is Call { Name: "SubResource" })
        {
            string id = value.Value.AsCall("SubResource", 1).Args[0].Text();
            var resource = value.Document.Lookup("sub_resource", id, value.Value);
            return (resource, value.Document, resource.Need("type").Text());
        }
        return ReadTextResource(External(value), value.Value);
    }

    private (Section Resource, TextScene Document, string Type) ReadTextResource(string path, Value at)
    {
        if (!path.EndsWith(".tres", StringComparison.OrdinalIgnoreCase))
            throw at.Error($"only text .tres resources are supported: {path}");
        var doc = Open(path);
        var header = doc.Sections.SingleOrDefault(s => s.Kind == "gd_resource");
        var body = doc.Sections.SingleOrDefault(s => s.Kind == "resource");
        if (header is null || body is null) throw at.Error($"invalid text resource: {path}");
        return (body, doc, header.Need("type").Text());
    }

    private AuthoredNode ReadScene(string path)
    {
        if (!path.EndsWith(".tscn", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Only text .tscn scenes can be exported: {path}");
        if (_opening.Count >= 64 || !_opening.Add(path))
            throw new InvalidDataException($"Scene nesting is too deep or cyclic: {path}");
        try
        {
            var doc = Open(path);
            var header = doc.Sections.FirstOrDefault(s => s.Kind == "gd_scene");
            if (header?.Need("format").Int() != 3) throw new InvalidDataException($"{path}: expected Godot 4 scene format 3");
            AuthoredNode? root = null;
            foreach (var section in doc.Sections)
            {
                if (section.Kind is "" or "gd_scene" or "ext_resource" or "sub_resource" or "connection" or "editable") continue;
                if (section.Kind != "node") throw new InvalidDataException($"{section.At}: unsupported [{section.Kind}]");
                foreach (var attr in section.Header.Keys)
                    if (attr is not ("name" or "type" or "parent" or "owner" or "instance" or "index" or "unique_id" or "groups"))
                        throw new InvalidDataException($"{section.At}: unsupported node attribute {attr}");

                var nameValue = section.Need("name");
                string name = nameValue.Text();
                if (name.Length == 0 || name.IndexOfAny(['/', ':', '@', '\\', '"', '%']) >= 0 || name is "." or "..")
                    throw nameValue.Error($"invalid node name {name}");
                var instance = section.Header.GetValueOrDefault("instance");
                var type = section.Header.GetValueOrDefault("type");
                var parentPath = section.Header.GetValueOrDefault("parent");
                AuthoredNode node;
                if (parentPath is null)
                {
                    if (root is not null) throw nameValue.Error("a scene must have one root");
                    node = instance is null ? new(name, type?.Text() ?? throw nameValue.Error("missing root type"), section.At)
                        : ReadScene(External(new(instance, doc)));
                    node.Name = name;
                    root = node;
                }
                else
                {
                    if (root is null) throw nameValue.Error("child before root");
                    var parent = root.Find(parentPath.Text(), parentPath);
                    var inherited = parent.Children.Find(n => n.Name == name);
                    if (instance is null && type is null)
                        node = inherited ?? throw nameValue.Error($"cannot override missing node {name}");
                    else
                    {
                        if (inherited is not null) throw nameValue.Error($"duplicate child {name}");
                        node = instance is null ? new(name, type!.Text(), section.At) : ReadScene(External(new(instance, doc)));
                        node.Name = name;
                        node.Owner = section.Header.TryGetValue("owner", out var owner) ? root.Find(owner.Text(), owner) : root;
                        if (section.Header.TryGetValue("index", out var index))
                        {
                            int i = index.Data is string t && int.TryParse(t, out int parsed) ? parsed : index.Int();
                            if (i < 0 || i > parent.Children.Count) throw index.Error("invalid sibling index");
                            parent.Children.Insert(i, node);
                        }
                        else parent.Children.Add(node);
                    }
                }
                if (section.Header.GetValueOrDefault("groups") is { } groups)
                {
                    if (groups.Data is not Value[] names) throw groups.Error("expected a group name array");
                    foreach (var value in names)
                    {
                        string group = value.Text();
                        if (group.Length == 0) throw value.Error("empty group name");
                        node.Groups.Add(group);
                    }
                }
                foreach (var (key,value) in section.Properties) node.Properties[key] = new(value, doc, root);
            }
            if (root is null) throw new InvalidDataException($"{path}: empty scene");
            foreach (var section in doc.Sections)
            {
                if (section.Kind == "connection") ReadConnection(root, section);
                else if (section.Kind == "editable")
                {
                    // This is editor metadata; the source loader already applies instance overrides.
                    if (section.Header.Count != 1 || section.Properties.Count != 0)
                        throw new InvalidDataException($"{section.At}: invalid editable instance");
                    var instancePath = section.Need("path");
                    root.Find(instancePath.Text(), instancePath);
                }
            }
            return root;
        }
        finally { _opening.Remove(path); }
    }
}
