using Godot;
using NetDot2D.Pack;

namespace NetDot2D.Runtime;

internal sealed partial class SceneBinder
{
    private readonly ScenePack _pack;
    private readonly Assets _assets;
    private readonly Func<ScriptBinding, Node>? _bindScript;
    private readonly PackedNodeProfile _nodes;
    private readonly Action<TileMapLayer, TileAtlas> _registerTiles;
#if NETDOT2D_AUDIO
    private readonly AudioHost? _audio;
#endif
#if NETDOT2D_TEXT
    private readonly TextHost? _text;
#endif

    internal SceneBinder(ScenePack pack, Assets assets, Action<TileMapLayer, TileAtlas> registerTiles, PackedNodeProfile nodes, Func<ScriptBinding, Node>? bindScript
#if NETDOT2D_AUDIO
        ,AudioHost? audio = null
#endif
#if NETDOT2D_TEXT
        ,TextHost? text = null
#endif
        )
    {
        _pack = pack;
        _assets = assets;
        _bindScript = bindScript;
        _nodes = nodes;
        _registerTiles = registerTiles;
#if NETDOT2D_AUDIO
        _audio=audio;
#endif
#if NETDOT2D_TEXT
        _text=text;
#endif
    }

    internal SceneTree CreateTree(Vector2 viewportSize) => new(LoadScene, LoadTexture, LoadShader)
    {
        ViewportSize = viewportSize,
        ResolveAnimationLibrary = LoadAnimation,
        ResolveVideoStream = LoadVideo,
        MountAssetPack = Mount,
        IsPackResource = ContainsResource,
    };
    internal Node CreateEntry() => BuildNodes(_pack.Nodes);

    private PackedScene? LoadScene(string path)
    {
        if (path == _pack.EntryScene) return new PackedScene(CreateEntry);
        return _pack.Scenes?.TryGetValue(path, out var nodes) == true ? new PackedScene(() => BuildNodes(nodes)) : null;
    }
    private Texture2D? LoadTexture(string path) => _assets.LoadNamed(_pack.Textures, path);
    private Shader? LoadShader(string path) => _assets.LoadNamedShader(_pack.Shaders, path);
    private AnimationLibrary? LoadAnimation(string path) => _assets.LoadNamedAnimation(_pack.AnimationLibraries, path);
    private readonly Dictionary<string, VideoStreamTheora> _videos = new(StringComparer.Ordinal);
    private VideoStreamTheora? LoadVideo(string path)
    {
        if (_pack.Videos is not { } index || !index.TryGetValue(path, out var key)) return null;
        if (!PackResourcePath.IsVideo(path) || key.Length != 68 || !key.EndsWith(".ogv", StringComparison.Ordinal) ||
            key[..64].Any(c => !char.IsAsciiHexDigitLower(c)))
            throw new InvalidDataException("invalid packed video reference");
        if (!_videos.TryGetValue(path, out var video) || video.Disposed)
            _videos[path] = video = new() { File = path, ResourcePath = path, PackedFile = "res://videos/" + key };
        return video;
    }
    private bool Mount(string path, bool replace) => _assets.MountModAssetPack(path, replace, _pack.Textures, _pack.AnimationLibraries);
    private bool ContainsResource(string path) =>
        path == _pack.EntryScene || _pack.Scenes?.ContainsKey(path) == true || _pack.Textures?.ContainsKey(path) == true ||
        _pack.Shaders?.ContainsKey(path) == true || _pack.Videos?.ContainsKey(path) == true || _pack.AnimationLibraries?.ContainsKey(path) == true || _assets.HasModAsset(path);

    private Node CreateScriptedNode(NodeRecord record)
    {
        if (_bindScript is { } bind) return bind(new(record, _assets));
#if NETDOT2D_BOUND_GAME
        return Bindings.Create(record,_assets);
#else
        throw new InvalidDataException($"{record.Name}: script {record.Script} is not bound. Publish the game with its exported pack and C# sources.");
#endif
    }

    private Node BuildNodes(NodeRecord[] records)
    {
        ValidateTopology(records);
        var nodes = new Node[records.Length];
        int created = 0;
        try
        {
            for (int i = 0; i < records.Length; i++)
            {
                var record = records[i];
                var node = record.Script is null ? _nodes.Create(record.Kind, record.Name) : CreateScriptedNode(record);
                if (node is null || node.Parent is not null || node.IsInsideTree() || node.IsFreed)
                    throw new InvalidDataException($"{record.Name}: expected a new detached node.");
                nodes[created++] = node;
                node.Attach(record.Name, i == 0 ? null : nodes[record.Parent]);
                node.ProcessMode = (Node.ProcessModeEnum)record.ProcessMode;
                if (record.Owner >= 0) node.Owner = nodes[record.Owner];
                node.UniqueNameInOwner = record.Unique;
                if (record.Groups is { } groups)
                    foreach (string group in groups) node.AddToGroup(group, persistent: true);
                ApplyProperties(node, record);
            }

            // Resolve cross-node references only once the detached tree is complete.
            BindViewportTextures(records, nodes);
            BindTabTitles(records, nodes);
            BindAuthoredSignals(records, nodes);
            return nodes[0];
        }
        catch (Exception failure)
        {
            // A failed Attach may leave the last node outside the root's subtree.
            for (int i = 0; i < created; i++)
            {
                if (nodes[i].IsFreed) continue;
                try { nodes[i].Free(); }
                catch (Exception cleanup) { ResourceCleanup.Record(failure, cleanup); }
            }
            throw;
        }
    }

    private static void ValidateTopology(NodeRecord[] records)
    {
        if (records.Length == 0) throw new InvalidDataException("Cannot instantiate an empty scene.");
        for (int i = 0; i < records.Length; i++)
        {
            var record = records[i];
            if (i == 0 ? record.Parent != -1 : (uint)record.Parent >= (uint)i)
                throw new InvalidDataException($"{record.Name}: invalid parent index {record.Parent}.");
            if (record.ProcessMode is < 0 or > 4)
                throw new InvalidDataException($"{record.Name}: invalid process mode {record.ProcessMode}.");
            if (record.Owner == -1) continue;

            // Records are parent-first. The root is an ancestor of every other node.
            if (record.Owner == 0 && i > 0) continue;
            int ancestor = record.Parent;
            while (ancestor >= 0 && ancestor > record.Owner) ancestor = records[ancestor].Parent;
            if (ancestor < 0 || ancestor != record.Owner)
                throw new InvalidDataException($"{record.Name}: owner {record.Owner} is not an ancestor.");
        }
    }

    private void ApplyProperties(Node n, NodeRecord r)
    {
        if (n is CanvasItem item) BindCanvasItem(item, r);
        if (n is Node2D node) BindNode2D(node, r);
        if (n is Control control) BindControl(control, r);
        if (n is Viewport or SubViewportContainer) BindViewport(n, r);
        if (n is Godot.Timer timer && r.Timer is { } time)
        {
            if (time.Process is < 0 or > 1) throw new InvalidDataException("unsupported Timer callback");
            timer.WaitTime = time.Wait; timer.OneShot = time.OneShot; timer.Autostart = time.Autostart;
            timer.ProcessCallback = (Godot.Timer.TimerProcessCallback)time.Process; timer.IgnoreTimeScale = time.IgnoreTimeScale;
        }
        if (n is AnimationPlayer player && r.AnimationPlayer is { } tracks) _assets.BindAnimationPlayer(player, tracks, _pack.AnimationLibraries);
        if (n is AnimationTree tree && r.AnimationTree is { } graph) Assets.BindAnimationTree(tree, graph);
        if (n is CanvasLayer l) l.Layer = r.Layer;
#if NETDOT2D_AUDIO
        if(n is AudioStreamPlayer a&&r.Audio is {} info)_audio!.Bind(a,info);
        if(n is VideoStreamPlayer video&&r.Ui?.Video is {} settings)
        {
            video.Stream=settings.Stream is {} path?LoadVideo(path)??throw new InvalidDataException("video was not exported: "+path):null;
            video.Autoplay=settings.Autoplay;video.Loop=settings.Loop;video.Paused=settings.Paused;
            video.Expand=settings.Expand;video.VolumeDb=settings.VolumeDb;video.Bus=settings.Bus;video.BufferingMsec=settings.BufferingMsec;video.SpeedScale=settings.SpeedScale;
        }
#endif
#if NETDOT2D_TEXT
        if(n is Label label&&r.Label is {} layout)_text!.Bind(label,layout);
#endif
        _nodes.Bind(new(this, n, r));
    }
}
