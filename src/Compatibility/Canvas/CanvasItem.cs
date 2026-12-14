namespace Godot;

public record struct Rect2(Vector2 Position,Vector2 Size)
{
    public Rect2(float x,float y,float width,float height):this(new(x,y),new(width,height)){}
    public Vector2 End { readonly get=>Position+Size;set=>Size=value-Position; }
    public readonly Vector2 GetCenter()=>Position+Size/2;
    public readonly bool HasPoint(Vector2 point)=>point.X>=Position.X&&point.Y>=Position.Y&&point.X<End.X&&point.Y<End.Y;
    public readonly bool HasArea()=>Size.X>0&&Size.Y>0;
    public readonly bool Encloses(Rect2 b)=>Position.X<=b.Position.X&&Position.Y<=b.Position.Y&&End.X>=b.End.X&&End.Y>=b.End.Y;
    public readonly Rect2 Abs()=>new(new Vector2(MathF.Min(Position.X,End.X),MathF.Min(Position.Y,End.Y)),Size.Abs());
    public readonly Rect2 Intersection(Rect2 b)
    {
        if(!Intersects(b))return default;
        var begin=new Vector2(MathF.Max(Position.X,b.Position.X),MathF.Max(Position.Y,b.Position.Y));
        return new(begin,new Vector2(MathF.Min(End.X,b.End.X),MathF.Min(End.Y,b.End.Y))-begin);
    }
    public readonly Rect2 Merge(Rect2 other)
    {
        var start=Position.Min(other.Position);
        return new(start,End.Max(other.End)-start);
    }
    public readonly Rect2 Grow(float by)=>new(Position-new Vector2(by,by),Size+new Vector2(2*by,2*by));
    public readonly Rect2 Expand(Vector2 to)
    {
        var end=End;
        var begin=new Vector2(MathF.Min(Position.X,to.X),MathF.Min(Position.Y,to.Y));
        return new(begin,new Vector2(MathF.Max(end.X,to.X),MathF.Max(end.Y,to.Y))-begin);
    }
    public readonly bool Intersects(Rect2 b,bool includeBorders=false)
    {
        var end=End;var otherEnd=b.End;
        return includeBorders?
            Position.X<=otherEnd.X&&end.X>=b.Position.X&&Position.Y<=otherEnd.Y&&end.Y>=b.Position.Y:
            Position.X<otherEnd.X&&end.X>b.Position.X&&Position.Y<otherEnd.Y&&end.Y>b.Position.Y;
    }
}

public partial class CanvasItem:Node
{
    public sealed record CanvasText(Font Font,Vector2 Baseline,string Line,HorizontalAlignment Alignment,float Width,int Size,int Outline)
    {
        internal bool PreserveSubpixelX {get;init;}
    }
    public readonly record struct Rectangle(Rect2 Rect,Color Color,bool Filled,float Width,Texture2D? Texture=null,Rect2? Source=null,
        bool FilterClip=false,CanvasText? Text=null,Transform2D? LocalTransform=null,SolidVertex[]? Geometry=null,Vector2[]? TextureMask=null,bool Tile=false,StyleBoxTexture.NinePatch? Patch=null,Lazy<IReadOnlyList<StyleBoxTexture.Slice>>? PatchSlices=null,bool ThinStroke=false,StyleBoxFlat? RoundedStyle=null,TextureRepeatEnum RepeatOverride=TextureRepeatEnum.ParentNode);
    [ThreadStatic] internal static CanvasItem? CurrentItemDrawn;
    private Transform2D? _drawTransform;
    private bool _dirty=true,_drawing;
    private long _themeStamp=-1;
    private List<Rectangle>? _rectangles;
    internal readonly record struct DrawClip(int Start,int End,Rect2 Bounds);
    private List<DrawClip>? _drawClips;
    internal IReadOnlyList<DrawClip>? DrawClips=>_drawClips;
    internal int DrawCommandCount=>_rectangles?.Count??0;
    // Record clips for consecutive, non-overlapping built-in draw ranges.
    internal void ClipDrawCommandsFrom(int start,Rect2 bounds)
    {
        if(start<DrawCommandCount)(_drawClips??=[]).Add(new(start,DrawCommandCount,bounds));
    }

    private bool _ySortEnabled;
    public bool YSortEnabled {get=>_ySortEnabled;set{if(_ySortEnabled==value)return;_ySortEnabled=value;Tree?.Changed();}}
    internal virtual Vector2 SortLocalOrigin=>LocalCanvasTransform.Origin;

    private int _z;
    private bool _zAsRelative=true;
    public bool ZAsRelative {get=>_zAsRelative;set{if(_zAsRelative!=value){_zAsRelative=value;Tree?.Changed();}}}
    public int ZIndex {get=>_z;set{if(_z==value)return;_z=value;Tree?.Changed();}}
    public Material? Material {get;set;}
    public bool UseParentMaterial {get;set;}
    public Color Modulate {get;set;}=Colors.White;
    public Color SelfModulate {get;set;}=Colors.White;
    public Material? ResolveMaterial()
    {
        CanvasItem? item=this;
        while(item?.UseParentMaterial==true)item=item.Parent as CanvasItem;
        return item?.Material;
    }
    public Color ResolveModulation()
    {
        var tint=SelfModulate*Modulate;
        for(var p=Parent as CanvasItem;p is not null;p=p.Parent as CanvasItem)tint*=p.Modulate;
        return tint;
    }
    public enum TextureFilterEnum { ParentNode,Nearest,Linear,NearestWithMipmaps,LinearWithMipmaps,NearestWithMipmapsAnisotropic,LinearWithMipmapsAnisotropic }
    public TextureFilterEnum TextureFilter {get;set;}
    public enum TextureRepeatEnum { ParentNode,Disabled,Enabled,Mirror }
    public TextureRepeatEnum TextureRepeat {get;set;}
    public TextureRepeatEnum ResolveTextureRepeat()
    {
        for(CanvasItem? p=this;p is not null;p=p.GetParent() as CanvasItem)
            if(p.TextureRepeat!=TextureRepeatEnum.ParentNode)return p.TextureRepeat;
        return TextureRepeatEnum.Disabled;
    }
    public bool UsesLinearTextureFilter()
    {
        for(CanvasItem? p=this;p is not null;p=p.Parent as CanvasItem)
            if(p.TextureFilter!=TextureFilterEnum.ParentNode)return p.TextureFilter is TextureFilterEnum.Linear or TextureFilterEnum.LinearWithMipmaps or TextureFilterEnum.LinearWithMipmapsAnisotropic;
        return false;
    }
    public Rect2 GetViewportRect()=>GetViewport()?.GetVisibleRect()??default;
    private bool _behindParent;
    public bool ShowBehindParent
    {
        get=>_behindParent;
        set{if(_behindParent!=value){_behindParent=value;Tree?.Changed();}}
    }
    protected virtual Transform2D LocalCanvasTransform=>Transform2D.Identity;
    protected Transform2D ParentCanvasItemTransform=>Parent switch
    {
        CanvasItem p=>p.GetGlobalTransform(),
        Window {ManagedEmbedded:true} w=>Transform2D.Identity with {Origin=new(w.Position.X,w.Position.Y)},
        _=>Transform2D.Identity
    };
    public void WarpMouse(Vector2 position)
    {
        if(GetViewport() is Window window)
            window.Backend?.WarpMouse(window.StretchTransform*(GetGlobalTransformWithCanvas()*position));
    }
    public Transform2D GetTransform()=>LocalCanvasTransform;
    public Transform2D GetGlobalTransform()=>ParentCanvasItemTransform*LocalCanvasTransform;
    public Transform2D GetCanvasTransform()=>HasCanvasLayer()?Transform2D.Identity:GetViewport()?.CanvasTransform??Transform2D.Identity;
    public Transform2D GetGlobalTransformWithCanvas()=>GetCanvasTransform()*GetGlobalTransform();
    public enum ClipChildrenMode { Disabled,Only,AndDraw }
    private ClipChildrenMode _clipChildren;
    public ClipChildrenMode ClipChildren
    {get=>_clipChildren;set{if(_clipChildren!=value){_clipChildren=value;Control.InvalidateLayout(this);}}}
    public enum OversamplingWithScaleEnum { Inherit,Disabled,Enabled }
    public OversamplingWithScaleEnum OversamplingWithScale {get;set;}
    public bool OversampleWithScale
    {
        get
        {
            for(CanvasItem? item=this;item is not null;item=item.Parent as CanvasItem)
                if(item.OversamplingWithScale!=OversamplingWithScaleEnum.Inherit)
                    return item.OversamplingWithScale==OversamplingWithScaleEnum.Enabled;
            return true;
        }
    }
    public UiRect? AncestorClip()=>AncestorClip(null);
    internal UiRect? AncestorClip(Control? maskOwner)
    {
        UiRect? clip=null;
        Node branch=this;
        for(var item=Parent;item is not null;branch=item,item=item.Parent)
        {
            if(item is Window {ManagedEmbedded:true} window)
            {
                if(window.IsWindowFrame(branch))return clip;
                var bounds=window.EmbeddedClip(branch);
                return clip?.Intersect(bounds)??bounds;
            }
            if(item is PopupPanel popup)
            {
                var r=popup.ScreenBox;UiRect bounds=new(r.Position.X,r.Position.Y,r.Size.X,r.Size.Y);
                return clip?.Intersect(bounds)??bounds;
            }
            if(item is not CanvasItem)break;
            if(item is Control control&&(control.ClipContents||(control!=maskOwner&&control.ClipChildren!=ClipChildrenMode.Disabled)))
            {
                UiRect bounds=control.CanvasBounds(control is ScrollContainer scroll?scroll.ViewSize:control.Size);
                clip=clip?.Intersect(bounds)??bounds;
            }
        }
        return clip;
    }
    public Vector2 CanvasToLocal(Vector2 point)=>GetGlobalTransformWithCanvas().AffineInverse()*point;
    public Vector2 GetGlobalMousePosition()=>GetCanvasTransform().AffineInverse()*(GetViewport()?.GetMousePosition()??default);
    public Vector2 GetLocalMousePosition()=>CanvasToLocal(GetViewport()?.GetMousePosition()??default);
    public const int NotificationTransformChanged=2000;
    private bool _notifyTransform;
    private Transform2D? _lastTransform;
    public void SetNotifyTransform(bool enable)
    {
        _notifyTransform=enable;
        _lastTransform=enable?GetGlobalTransform():null;
    }
    public void FlushCanvasTransformNotification()
    {
        if(!_notifyTransform)return;
        var current=GetGlobalTransform();
        if(current==_lastTransform)return;
        _lastTransform=current;
        _Notification(NotificationTransformChanged);
    }
    public bool HasCanvasLayer()
    {
        for(var n=Parent;n is not null&&n is not SubViewport;n=n.Parent)
            if(n is CanvasLayer or PopupPanel or Window {ManagedEmbedded:true} or Window {UsesNativeSurface:true})return true;
        return false;
    }
    public const int NotificationVisibilityChanged=31;
    private bool _visible=true,_parentVisible=true;
    public virtual bool Visible
    {
        get=>_visible;
        set
        {
            if(_visible==value)return;
            _visible=value;
            if(!value)Tree?.NotifyGuiBranchUnavailable(this);
            if(_visible!=value)return;
            ChangeVisibility(_parentVisible);
        }
    }
    public event Action? VisibilityChanged;
    public void Show()=>Visible=true;
    public void Hide()=>Visible=false;
    private bool ParentVisible=>Parent switch
    {
        CanvasItem item=>item.IsVisibleInTree(),
        CanvasLayer layer=>layer.Visible,
        PopupPanel panel=>panel.Visible,
        _=>true
    };
    public bool IsVisibleInTree()=>Visible&&IsDialogBranchVisible()&&(Tree is null?ParentVisible:_parentVisible);
    internal void PrepareVisibility()=>_parentVisible=ParentVisible;
    internal void SetParentVisible(bool visible)
    {
        if(_parentVisible==visible)return;
        _parentVisible=visible;
        if(Visible)ChangeVisibility(true);
    }
    private void ChangeVisibility(bool propagate)
    {
        OnCanvasVisibilityChanged();
        if(Tree is null)return;
        _Notification(NotificationVisibilityChanged);
        VisibilityChanged?.Invoke();
        if(!propagate)return;
        bool visible=IsVisibleInTree();
        if(visible)QueueRedraw();
        foreach(var child in Children)
            if(child is CanvasItem item&&item.Parent==this&&item.IsInsideTree())item.SetParentVisible(visible);
    }
    protected virtual void OnCanvasVisibilityChanged(){}
    public const int NotificationDraw=30;
    public event Action? Draw;
    public virtual void _Draw(){}
    internal virtual void DrawBuiltIn(){}
    // Some Godot controls draw foreground chrome on an internal child canvas item.
    internal virtual void DrawBuiltInOverlay(){}
    public void QueueRedraw()=>_dirty=true;
    public void DrawSetTransform(Vector2 position,float rotation=0,Vector2? scale=null)=>
        DrawSetTransformMatrix(new(rotation,scale??Vector2.One,0,position));
    public void DrawSetTransformMatrix(Transform2D transform)
    {
        if(!_drawing)throw new InvalidOperationException("DrawSetTransform is only available during the canvas draw callbacks");
        _drawTransform=transform==Transform2D.Identity?null:transform;
    }
    public Rid GetCanvasItem()=>new(this);
    public void DrawChar(Font font,Vector2 pos,string character,int fontSize=16,Color? modulate=null)=>
        DrawString(font,pos,character,fontSize:fontSize,modulate:modulate);
    public void DrawCharOutline(Font font,Vector2 pos,string character,int fontSize=16,int size=1,Color? modulate=null)=>
        DrawStringOutline(font,pos,character,fontSize:fontSize,size:size,modulate:modulate);
    public void DrawMultilineString(Font font,Vector2 pos,string text,HorizontalAlignment alignment=HorizontalAlignment.Left,
        float width=-1,int fontSize=16,int maxLines=-1,Color? modulate=null)
    {
        var lines=TextParagraph.Wrap(text,font,fontSize,width,TextServer.LineBreakFlag.Mandatory|
            TextServer.LineBreakFlag.WordBound|TextServer.LineBreakFlag.Adaptive);
        TextParagraph.DrawLines(this,font,pos,maxLines<0?lines:lines.Take(maxLines),alignment,width,fontSize,modulate);
    }
    public void DrawString(Font font,Vector2 pos,string text,HorizontalAlignment alignment=HorizontalAlignment.Left,
        float width=-1,int fontSize=16,Color? modulate=null)=>RecordText(font,pos,text,alignment,width,fontSize,0,modulate);
    public void DrawStringOutline(Font font,Vector2 pos,string text,HorizontalAlignment alignment=HorizontalAlignment.Left,
        float width=-1,int fontSize=16,int size=1,Color? modulate=null)
    {
        if(size is <1 or >32)throw new ArgumentOutOfRangeException(nameof(size));
        RecordText(font,pos,text,alignment,width,fontSize,size,modulate);
    }
    internal void DrawSubpixelString(Font font,Vector2 pos,string text,float width,int size,Color modulate)=>
        RecordText(font,pos,text,HorizontalAlignment.Left,width,size,0,modulate,preserveSubpixelX:true);
    internal void DrawSubpixelStringOutline(Font font,Vector2 pos,string text,float width,int point,int size,Color modulate)=>
        RecordText(font,pos,text,HorizontalAlignment.Left,width,point,size,modulate,preserveSubpixelX:true);
    private void RecordText(Font font,Vector2 pos,string text,HorizontalAlignment alignment,float maxWidth,int size,int outline,Color? modulate,
        bool preserveSubpixelX=false)
    {
        if(!_drawing)throw new InvalidOperationException("DrawString is only available during the canvas draw callbacks");
        ArgumentNullException.ThrowIfNull(font);
        Font.ValidateLine(text,alignment,maxWidth,size);
        if(text.Length>0&&maxWidth!=0)
            (_rectangles??=[]).Add(new(default,modulate??Colors.White,true,0,Text:new(font,pos,text,alignment,maxWidth,size,outline){PreserveSubpixelX=preserveSubpixelX},
                LocalTransform:_drawTransform));
    }
    public void DrawStyleBox(StyleBox styleBox,Rect2 rect)
    {
        if(!_drawing)throw new InvalidOperationException("DrawStyleBox is only available during the canvas draw callbacks");
        ArgumentNullException.ThrowIfNull(styleBox);
        switch(styleBox)
        {
            case StyleBoxFlat flat when flat.HasRoundedMesh:
                if(rect.HasArea())(_rectangles??=[]).Add(new(rect,Colors.White,true,0,LocalTransform:_drawTransform,RoundedStyle:flat.SnapshotRounded()));
                break;
            case StyleBoxFlat flat:
                foreach(var piece in flat.GetPieces(rect.Size))
                {
                    var tint=piece.Border?flat.BorderColor:flat.BgColor;
                    tint=tint with {A=tint.A*piece.Coverage};
                    if(tint.A>0&&(piece.Border||flat.DrawCenter))
                        DrawRect(piece.Rect with {Position=rect.Position+flat.ExpandedOffset+piece.Rect.Position},tint);
                }
                break;
            case StyleBoxTexture texture:
                if(texture.GetNinePatch(rect) is {} patch)
                {
                    (_rectangles??=[]).Add(new(rect,texture.ModulateColor,true,0,LocalTransform:_drawTransform,
                        Patch:patch,PatchSlices:new(patch.GetSlices)));
                }
                else
                {
                    var (image,regions)=texture.SliceRegions(rect);
                    if(image is not null)
                        foreach(var piece in regions)RecordTexture(image,piece.Target,piece.Source,texture.ModulateColor,false);
                }
                break;
            case StyleBoxEmpty:break;
            default:styleBox.DrawCustom(this,rect,(image,dest,source,color,clip,repeat)=>RecordTexture(image,dest,source,color,clip,repeatOverride:repeat),(r,c)=>DrawRect(r,c));break;
        }
    }
    public void DrawRect(Rect2 rect,Color color,bool filled=true,float width=-1,bool antialiased=false)
    {
        if(!_drawing)throw new InvalidOperationException("DrawRect is only available during the canvas draw callbacks");
        if(antialiased)throw new NotSupportedException("antialiased canvas rectangle");
        if(!rect.HasArea())return;
        if(!filled&&width<0)
        {
            var a=rect.Position;var c=rect.End;
            RecordThinStroke([new(a),new(new(c.X,a.Y)),new(c),new(new(a.X,c.Y)),new(a)],color);
            return;
        }
        (_rectangles??=[]).Add(new(rect,color,filled,width,LocalTransform:_drawTransform));
    }
    public void DrawLine(Vector2 from,Vector2 to,Color color,float width=-1,bool antialiased=false)
    {
        if(!_drawing)throw new InvalidOperationException("DrawLine is only available during the canvas draw callbacks");
        if(antialiased)throw new NotSupportedException("antialiased canvas line");
        var d=to-from;float length=MathF.Sqrt(d.X*d.X+d.Y*d.Y);
        if(!float.IsFinite(length)||length<=0||!float.IsFinite(width)||width==0)return;
        if(width<0){RecordThinStroke([new(from),new(to)],color);return;}
        float stroke=width;
        var direction=d/length;
        var transform=(_drawTransform??Transform2D.Identity)*new Transform2D(direction,new(-direction.Y,direction.X),from);
        (_rectangles??=[]).Add(new(new(0,-stroke/2,length,stroke),color,true,0,LocalTransform:transform));
    }
    internal void DrawMaskedTexture(Texture2D texture,Rect2 rect,Color tint,Vector2[] fan)
    {
        RequireDraw();
        if(rect.HasArea()&&tint.A>0)
            (_rectangles??=[]).Add(new(rect,tint,true,0,Texture:texture,LocalTransform:_drawTransform,TextureMask:fan));
    }
    public void DrawTexture(Texture2D texture,Vector2 position,Color? modulate=null)=>
        DrawTextureRect(texture,new Rect2(position,texture.GetSize()),false,modulate);
    public void DrawTextureRect(Texture2D texture,Rect2 rect,bool tile,Color? modulate=null,bool transpose=false)
    {
        if(!_drawing)throw new InvalidOperationException("DrawTextureRect is only available during the canvas draw callbacks");
        if(transpose)throw new NotSupportedException("transposed DrawTextureRect");
        bool repeat=tile&&texture is not AtlasTexture;
        RecordTexture(texture,rect,repeat?new Rect2(Vector2.Zero,rect.Size):null,modulate,false,repeat);
    }
    public void DrawTextureRectRegion(Texture2D texture,Rect2 rect,Rect2 srcRect,Color? modulate=null,bool transpose=false,bool clipUv=true)
    {
        if(!_drawing)throw new InvalidOperationException("DrawTextureRectRegion is only available during the canvas draw callbacks");
        if(transpose)throw new NotSupportedException("transposed DrawTextureRectRegion");
        RecordTexture(texture,rect,srcRect,modulate,clipUv);
    }
    private void RecordTexture(Texture2D texture,Rect2 rect,Rect2? source,Color? modulate,bool clip,bool tile=false,TextureRepeatEnum repeatOverride=TextureRepeatEnum.ParentNode)
    {
        // Late atlases only become visible when the owning canvas does another _Draw.
        if(!clip&&texture is not AtlasTexture&&source is {} unbounded)
        {
            if(rect.HasArea()&&unbounded.HasArea())
                (_rectangles??=[]).Add(new(rect,modulate??Colors.White,true,0,texture,unbounded,LocalTransform:_drawTransform,Tile:tile,RepeatOverride:repeatOverride));
        }
        else if(TextureRegions.Resolve(texture,rect,source,clip,out var image,out var dest,out var region,out bool filterClip))
            (_rectangles??=[]).Add(new(dest,modulate??Colors.White,true,0,image,region,filterClip,LocalTransform:_drawTransform,RepeatOverride:repeatOverride));
    }
    public long DrawRevision {get;private set;}
    public IReadOnlyList<Rectangle> DrawList()
    {
        if(!_dirty&&_themeStamp==Theme.VisualRevision)return (IReadOnlyList<Rectangle>?)_rectangles??Array.Empty<Rectangle>();
        _themeStamp=Theme.VisualRevision;DrawRevision++;
        _dirty=false;_rectangles?.Clear();_drawClips?.Clear();_drawTransform=null;_drawing=true;
        var previous=CurrentItemDrawn;
        CurrentItemDrawn=this;
        try
        {
            DrawBuiltIn();_Notification(NotificationDraw);Draw?.Invoke();_Draw();
            _drawTransform=null;DrawBuiltInOverlay();
        }
        finally{CurrentItemDrawn=previous;_drawing=false;}
        return (IReadOnlyList<Rectangle>?)_rectangles??Array.Empty<Rectangle>();
    }
}
