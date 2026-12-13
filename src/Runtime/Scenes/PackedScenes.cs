using Godot;
using NetDot2D.Pack;

namespace NetDot2D.Runtime;

internal sealed partial class SceneBinder
{
    private readonly ScenePack _pack;
    private readonly Assets _assets;
    private readonly Func<ScriptBinding,Node>? _bindScript;
    private readonly PackedNodeProfile _nodes;
    private readonly Action<TileMapLayer,TileAtlas> _registerTiles;
#if NETDOT2D_AUDIO
    private readonly AudioHost? _audio;
#endif
#if NETDOT2D_TEXT
    private readonly TextHost? _text;
#endif

    internal SceneBinder(ScenePack pack,Assets assets,Action<TileMapLayer,TileAtlas> registerTiles,PackedNodeProfile nodes,Func<ScriptBinding,Node>? bindScript
#if NETDOT2D_AUDIO
        ,AudioHost? audio
#endif
#if NETDOT2D_TEXT
        ,TextHost? text
#endif
        )
    {
        _pack=pack;
        _assets=assets;
        _bindScript=bindScript;
        _nodes=nodes;
        _registerTiles=registerTiles;
#if NETDOT2D_AUDIO
        _audio=audio;
#endif
#if NETDOT2D_TEXT
        _text=text;
#endif
    }

    internal SceneTree CreateTree(Vector2 viewportSize)=>new(LoadScene,LoadTexture,LoadShader)
    {
        ViewportSize=viewportSize,
        ResolveAnimationLibrary=LoadAnimation,ResolveVideoStream=LoadVideo,
        MountAssetPack=Mount,
        IsPackResource=ContainsResource,
    };
    internal Node CreateEntry()=>BuildNodes(_pack.Nodes);

    private PackedScene? LoadScene(string path)
    {
        if(path==_pack.EntryScene)return new PackedScene(CreateEntry);
        return _pack.Scenes?.TryGetValue(path,out var nodes)==true?new PackedScene(()=>BuildNodes(nodes)):null;
    }
    private Texture2D? LoadTexture(string path)=>_assets.LoadNamed(_pack.Textures,path);
    private Shader? LoadShader(string path)=>_assets.LoadNamedShader(_pack.Shaders,path);
    private AnimationLibrary? LoadAnimation(string path)=>_assets.LoadNamedAnimation(_pack.AnimationLibraries,path);
    private readonly Dictionary<string,VideoStreamTheora> _videos=new(StringComparer.Ordinal);
    private VideoStreamTheora? LoadVideo(string path)
    {
        if(_pack.Videos is not {} index||!index.TryGetValue(path,out var key))return null;
        if(!PackResourcePath.IsVideo(path)||key.Length!=68||!key.EndsWith(".ogv",StringComparison.Ordinal)||
            key[..64].Any(c=>!char.IsAsciiHexDigitLower(c)))
            throw new InvalidDataException("invalid packed video reference");
        if(!_videos.TryGetValue(path,out var video)||video.Disposed)
            _videos[path]=video=new(){File=path,ResourcePath=path,PackedFile="res://videos/"+key};
        return video;
    }
    private bool Mount(string path,bool replace)=>_assets.MountModAssetPack(path,replace,_pack.Textures,_pack.AnimationLibraries);
    private bool ContainsResource(string path)=>
        path==_pack.EntryScene||_pack.Scenes?.ContainsKey(path)==true||_pack.Textures?.ContainsKey(path)==true||
        _pack.Shaders?.ContainsKey(path)==true||_pack.Videos?.ContainsKey(path)==true||_pack.AnimationLibraries?.ContainsKey(path)==true||_assets.HasModAsset(path);

    private Node CreateScriptedNode(NodeRecord record)
    {
        if(_bindScript is {} bind)return bind(new(record,_assets));
#if NETDOT2D_BOUND_GAME
        return Bindings.Create(record,_assets);
#else
        throw new InvalidDataException($"{record.Name}: script {record.Script} is not bound. Publish the game with its exported pack and C# sources.");
#endif
    }

    private Node BuildNodes(NodeRecord[] records)
    {
        var nodes=new List<Node>();
        for(int i=0;i<records.Length;i++)
        {
            var r=records[i];
            if((i==0&&r.Parent!=-1)||(i>0&&(r.Parent<0||r.Parent>=i)))throw new InvalidDataException("bad parent index");
            Node n=r.Script!=null?CreateScriptedNode(r):_nodes.Create(r.Kind,r.Name);
            n.Attach(r.Name,i==0?null:nodes[r.Parent]);
            if(r.ProcessMode is <0 or >4)throw new InvalidDataException("invalid node process mode");
            n.ProcessMode=(Node.ProcessModeEnum)r.ProcessMode;
            if(r.Owner>=i||r.Owner< -1)throw new InvalidDataException("invalid scene owner");
            if(r.Owner>=0)n.Owner=nodes[r.Owner];
            n.UniqueNameInOwner=r.Unique;
            if(r.Groups is {} groups)
                foreach(var group in groups)n.AddToGroup(group,persistent:true);
            ApplyProperties(n,r);
            nodes.Add(n);
        }
        // These need the full detached tree and run in this order before _Ready.
        BindViewportTextures(records,nodes);
        BindTabTitles(records,nodes);
        ConnectPressedSignals(records,nodes);
        BindAuthoredSignals(records,nodes);
        return nodes[0];
    }

    private void ApplyProperties(Node n,NodeRecord r)
    {
        if(n is CanvasItem item){item.YSortEnabled=r.YSort;item.ZIndex=r.Z;item.TextureFilter=(CanvasItem.TextureFilterEnum)r.TextureFilter;item.ShowBehindParent=r.BehindParent;item.ZAsRelative=r.ZRelative;item.TextureRepeat=(CanvasItem.TextureRepeatEnum)r.TextureRepeat;if(r.Material is {} m)item.Material=_assets.Material(m);}
        if(n is Node2D d)
        {
            d.Position=new(r.X,r.Y);d.Visible=r.Node2DVisible;
            if(r.Transform is {} t){d.Rotation=t.Rotation;d.Scale=new(t.ScaleX,t.ScaleY);d.Skew=t.Skew;}
        }
        if(r.Shape is {} shape)
        {
            if(shape.Points.Length%2!=0||shape.Points.Length>8192||shape.Color.Length!=4||
                Array.Exists(shape.Color,v=>!float.IsFinite(v)))throw new InvalidDataException("invalid 2D shape");
            var points=new Vector2[shape.Points.Length/2];
            for(int i=0;i<points.Length;i++)points[i]=new(shape.Points[2*i],shape.Points[2*i+1]);
            var tint=new Color(shape.Color[0],shape.Color[1],shape.Color[2],shape.Color[3]);
            switch(n)
            {
                case Line2D line:
                    line.Closed=shape.Closed;line.Points=points;line.Width=shape.Width;
                    line.DefaultColor=tint;line.Antialiased=shape.Antialiased;break;
                case Polygon2D polygon:
                    polygon.Polygon=points;polygon.Offset=new(shape.OffsetX,shape.OffsetY);polygon.Color=tint;break;
                default:throw new InvalidDataException("shape attached to an unsupported node");
            }
        }
        if(n is Path2D curvePath&&r.Path?.Curve is {} curve)curvePath.Curve=_assets.BuildCurve2D(curve);
        if(n is PathFollow2D follow&&r.Path is {} pathSettings)
        {
            follow.Loop=pathSettings.Loop;follow.CubicInterp=pathSettings.Cubic;follow.Rotates=pathSettings.Rotates;
            follow.HOffset=pathSettings.HOffset;follow.VOffset=pathSettings.VOffset;follow.Progress=pathSettings.Progress;
            follow.AuthoredProgressRatio=pathSettings.ProgressRatio;
        }
        if(n is Parallax2D layer&&r.Parallax is {} parallax)
        {
            layer.ScrollScale=new(parallax.ScaleX,parallax.ScaleY);
            layer.ScrollOffset=new(parallax.OffsetX,parallax.OffsetY);
            layer.RepeatSize=new(parallax.RepeatX,parallax.RepeatY);
            layer.RepeatTimes=parallax.RepeatTimes;
        }
        if(n is BackBufferCopy copy&&r.BackBuffer is {} buffer)
        {
            if(buffer.Mode is <0 or >2||!float.IsFinite(buffer.X)||!float.IsFinite(buffer.Y)||
                !float.IsFinite(buffer.Width)||!float.IsFinite(buffer.Height))
                throw new InvalidDataException("invalid BackBufferCopy");
            copy.CopyMode=(BackBufferCopy.CopyModeEnum)buffer.Mode;
            copy.Rect=new(buffer.X,buffer.Y,buffer.Width,buffer.Height);
        }
        if(n is Camera2D camera&&r.Camera is {} v)
        {
            camera.Enabled=v.Enabled;camera.Zoom=new(v.ZoomX,v.ZoomY);
            camera.Offset=new(v.OffsetX,v.OffsetY);camera.AnchorMode=(Camera2D.AnchorModeEnum)v.Anchor;
            camera.IgnoreRotation=v.IgnoreRotation;
            camera.LimitEnabled=v.LimitEnabled;camera.LimitSmoothed=v.LimitSmoothed;
            camera.LimitLeft=v.LimitLeft;camera.LimitTop=v.LimitTop;camera.LimitRight=v.LimitRight;camera.LimitBottom=v.LimitBottom;
            camera.PositionSmoothingSpeed=v.PositionSmoothingSpeed;camera.PositionSmoothingEnabled=v.PositionSmoothingEnabled;
            camera.ProcessCallback=(Camera2D.Camera2DProcessCallback)v.ProcessCallback;
            camera.RotationSmoothingSpeed=v.RotationSmoothingSpeed;camera.RotationSmoothingEnabled=v.RotationSmoothingEnabled;
            camera.DragHorizontalEnabled=v.DragHorizontalEnabled;camera.DragVerticalEnabled=v.DragVerticalEnabled;
            camera.DragHorizontalOffset=v.DragHorizontalOffset;camera.DragVerticalOffset=v.DragVerticalOffset;
            camera.DragLeftMargin=v.DragLeftMargin;camera.DragTopMargin=v.DragTopMargin;
            camera.DragRightMargin=v.DragRightMargin;camera.DragBottomMargin=v.DragBottomMargin;
        }
        if(n is Godot.Timer timer&&r.Timer is {} time)
        {
            if(time.Process is <0 or >1)throw new InvalidDataException("unsupported Timer callback");
            timer.WaitTime=time.Wait;timer.OneShot=time.OneShot;timer.Autostart=time.Autostart;
            timer.ProcessCallback=(Godot.Timer.TimerProcessCallback)time.Process;timer.IgnoreTimeScale=time.IgnoreTimeScale;
        }
        if(n is TileMapLayer map&&r.Tiles is {} tiles)
        {
            map.Enabled=tiles.Enabled;map.Visible=tiles.Visible;
            var atlas=_assets.TileMap(tiles);
            map.Bind(atlas.Size,atlas.Cells,atlas.CellKinds);
            _registerTiles(map,atlas);
        }
        if(n is AnimationPlayer player&&r.AnimationPlayer is {} tracks)_assets.BindAnimationPlayer(player,tracks,_pack.AnimationLibraries);
        if(n is AnimationTree tree&&r.AnimationTree is {} graph)Assets.BindAnimationTree(tree,graph);
        if(n is AnimatedSprite2D animated&&r.Animation is {} animation)
            _assets.BindAnimation(animated,animation);
        if(n is Sprite2D s)
        {
            s.Texture=_assets.Load(r.Texture);s.Centered=r.Centered;s.Hframes=r.Hframes;s.Vframes=r.Vframes;s.Frame=r.Frame;s.Offset=new(r.SpriteOffsetX,r.SpriteOffsetY);
        }
        if(n is CanvasLayer l)l.Layer=r.Layer;
        if(n is Control c)
        {
            if(r.Ui is { } u)
            {
                if(u.Anchors.Length!=4||u.Offsets.Length!=4)throw new InvalidDataException("invalid UI geometry");
                c.Anchors=u.Anchors;c.Offsets=u.Offsets;c.Minimum=new(u.MinWidth,u.MinHeight);
                c.Scale=new(u.ScaleX,u.ScaleY);c.Rotation=u.Rotation;c.PivotOffset=new(u.PivotX,u.PivotY);
                c.HorizontalFlags=u.Horizontal;c.VerticalFlags=u.Vertical;c.Stretch=u.Stretch;
                c.FocusMode=(Control.FocusModeEnum)u.FocusMode;
                if(u.FocusNeighbors is {} neighbors)
                {
                    if(neighbors.Length!=4)throw new InvalidDataException("expected four focus neighbor paths");
                    for(int i=0;i<4;i++)c.SetFocusNeighbor((Side)i,neighbors[i]);
                }
                c.Visible=u.Visible;c.MouseFilter=(Control.MouseFilterEnum)u.Mouse;
                if(u.ThemeType is {} variation)c.ThemeTypeVariation=variation;
                if(u.Tooltip is {} tooltip)c.TooltipText=tooltip;
                c.MouseDefaultCursorShape=(Control.CursorShape)u.Cursor;
                c.ClipContents=u.Clip;c.MouseForcePassScrollEvents=u.PassScroll;
                if(u.ClipChildren is <0 or >2)throw new InvalidDataException("invalid clip_children mode");
                c.ClipChildren=(CanvasItem.ClipChildrenMode)u.ClipChildren;
                c.GrowHorizontal=(Control.GrowDirection)u.GrowX;c.GrowVertical=(Control.GrowDirection)u.GrowY;
                if(u.Common is {} common)BindCommon(c,common);
                if(c is BoxContainer box)
                {
                    if(u.BoxAlignment is <0 or >2)throw new InvalidDataException("invalid box alignment");
                    box.Separation=u.Separation;box.Alignment=(BoxContainer.AlignmentMode)u.BoxAlignment;box.ReverseSort=u.BoxReverseSort;
                }
            }
            else
            {
                c.Offsets=[r.X,r.Y,r.X+r.Width,r.Y+r.Height];
                if(c is Button)c.FocusMode=Control.FocusModeEnum.All;
            }
        }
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
        if(n is Window window&&r.Window is {} embedded)
        {
            window.Title=embedded.Title;window.Position=new(embedded.X,embedded.Y);
            window.Size=new(embedded.Width,embedded.Height);window.Borderless=embedded.Borderless;
            window.Visible=embedded.Visible;
            if(embedded.Theme is {} windowTheme)window.Theme=BindTheme(windowTheme);
            if(embedded.ThemeType is {} windowType)window.ThemeTypeVariation=windowType;
#if NETDOT2D_TEXT
            if(embedded.TitleFont is {} fallback)window.DefaultTitleFont=_text!.SceneFont(fallback,embedded.TitleFontPath);
#endif
        }
        if(n is SubViewport viewport&&r.OffscreenViewport is {} offscreen)
        {
            if(offscreen.UpdateMode is <0 or >4)throw new InvalidDataException("invalid SubViewport update mode");
            viewport.Size=new(offscreen.Width,offscreen.Height);viewport.TransparentBg=offscreen.Transparent;
            viewport.RenderTargetUpdateMode=(SubViewport.UpdateMode)offscreen.UpdateMode;viewport.GuiDisableInput=offscreen.DisableInput;
        }
        if(n is SubViewportContainer screen&&r.ViewportDisplay is {} display)
        {
            screen.Stretch=display.Stretch;screen.StretchShrink=display.Shrink;
        }
        _nodes.Bind(new(this,n,r));
    }

    private static void BindViewportTextures(NodeRecord[] records,List<Node> nodes)
    {
        for(int i=0;i<records.Length;i++)
            if(records[i].ViewportTexture is int source)
            {
                if((uint)source>=(uint)nodes.Count||nodes[source] is not SubViewport viewport)
                    throw new InvalidDataException("invalid ViewportTexture source");
                switch(nodes[i])
                {
                    case Sprite2D sprite:sprite.Texture=viewport.GetTexture();break;
                    case TextureRect image:image.Texture=viewport.GetTexture();break;
                    default:throw new InvalidDataException("invalid ViewportTexture consumer");
                }
            }
    }

    private static void BindTabTitles(NodeRecord[] records,List<Node> nodes)
    {
        for(int i=0;i<records.Length;i++)
            if(records[i].Ui?.Common?.Tab is {} tab&&nodes[i] is TabContainer tabs)
            {
                if(tab.Titles.Length!=tabs.GetTabCount()||tab.Disabled.Length!=tab.Titles.Length||(tab.Hidden is {} hidden&&hidden.Length!=tab.Titles.Length)||tab.Current < -1||tab.Current>=tab.Titles.Length)
                    throw new InvalidDataException("invalid scene tabs");
                for(int t=0;t<tab.Titles.Length;t++)
                {
                    tabs.SetTabTitle(t,tab.Titles[t]);
                    tabs.SetTabDisabled(t,tab.Disabled[t]);
                    tabs.SetTabHidden(t,tab.Hidden?[t]??false);
                }
                if(tab.Titles.Length>0)tabs.CurrentTab=tab.Current;
            }
    }

    private static void ConnectPressedSignals(NodeRecord[] records,List<Node> nodes)
    {
        for(int i=0;i<records.Length;i++)
            if(records[i].Pressed is {} connections)
                foreach(var connection in connections)
                {
                    if(nodes[i] is not BaseButton button||(uint)connection.Target>=(uint)nodes.Count)
                        throw new InvalidDataException("invalid authored pressed connection");
                    SceneConnections.Connect(button,nodes[connection.Target],connection.Method);
                }
    }
}
