namespace NetDot2D.Pack;
public sealed record ScenePack(int Version,int Width,int Height,NodeRecord[] Nodes,ActionRecord[]? Actions=null,int PhysicsHz=60,Dictionary<string,NodeRecord[]>? Scenes=null,CanvasRecord? Canvas=null,string? UserData=null,string? EntryScene=null,ProjectFontRecord? ProjectFont=null,Dictionary<string,string>? Textures=null,Dictionary<string,string>? Shaders=null,ThemeRecord? ProjectTheme=null,string? ApplicationVersion=null,Dictionary<string,AnimationLibraryRecord>? AnimationLibraries=null,AudioBusRecord[]? AudioBuses=null,double TooltipDelay=.5,bool EmbedSubwindows=true,float[]? ClearColor=null,Dictionary<string,string>? Videos=null,bool FullscreenShortcutEnabled=true,float[]? BootColor=null,string? ApplicationName=null,int WindowWidth=0,int WindowHeight=0,bool WindowResizable=true)
{
    public const int CurrentVersion=10;
}
public static class PackResourcePath
{
    public static bool IsVideo(string path)=>Canonical(path)&&path.EndsWith(".ogv",StringComparison.OrdinalIgnoreCase);
    public static bool IsTexture(string path)=>Canonical(path)&&IsTextureExtension(Path.GetExtension(path));
    public static bool IsTextureExtension(string extension)=>extension.ToLowerInvariant() is ".png" or ".svg" or ".jpg" or ".jpeg" or ".webp";
    public static bool IsAnimationLibrary(string path)=>Canonical(path)&&!path.Contains("::",StringComparison.Ordinal)&&
        (path.EndsWith(".tres",StringComparison.Ordinal)||path.EndsWith(".res",StringComparison.Ordinal));
    public static bool IsShader(string path)=>Canonical(path)&&path.EndsWith(".gdshader",StringComparison.Ordinal);
    private static bool Canonical(string path)=>path.StartsWith("res://",StringComparison.Ordinal)&&
        !path.Contains('\\')&&!path.AsSpan(6).Contains(':')&&path[6..].Split('/').All(p=>p is not ("" or "." or ".."));
}
public sealed record ProjectFontRecord(string ResourcePath,string BasePath,string Asset,bool Variation,float[] Ascent,float[] Descent);
public enum CanvasAspect { Ignore,Keep,KeepWidth,KeepHeight,Expand }
public sealed record CanvasRecord(CanvasAspect Aspect,bool Integer=false,float Factor=1,bool Disabled=false);
public sealed record NodeRecord(int Parent,string Name,string Kind,string? Script,float X,float Y,
    float Width,float Height,int Layer,string? Texture,bool Centered,Dictionary<string,ExportField> Fields,MaterialRecord? Material = null,AudioRecord? Audio = null,UiRecord? Ui=null,LabelRecord? Label=null,
    TransformRecord? Transform=null,CameraRecord? Camera=null,TileMapRecord? Tiles=null,TimerRecord? Timer=null,SpriteAnimationRecord? Animation=null,AnimationPlayerRecord? AnimationPlayer=null,int ProcessMode=0,int Owner=-1,bool Unique=false,int Z=0,int TextureFilter=0,bool BehindParent=false,bool ZRelative=true,int Hframes=1,int Vframes=1,int Frame=0,FileDialogRecord? FileDialog=null,int TextureRepeat=0,PressedConnection[]? Pressed=null,AnimationTreeRecord? AnimationTree=null,float SpriteOffsetX=0,float SpriteOffsetY=0,bool Node2DVisible=true,WindowRecord? Window=null,SubViewportRecord? OffscreenViewport=null,SubViewportContainerRecord? ViewportDisplay=null,int? ViewportTexture=null,BackBufferRecord? BackBuffer=null,string[]? Groups=null,bool YSort=false,ShapeRecord? Shape=null,PathRecord? Path=null,SceneConnection[]? Connections=null,ParallaxRecord? Parallax=null);
public sealed record ShapeRecord(float[] Points,float[] Color,float Width,bool Closed,bool Antialiased,float OffsetX,float OffsetY);
public sealed record BackBufferRecord(int Mode,float X,float Y,float Width,float Height);
public sealed record SubViewportRecord(int Width,int Height,bool Transparent,int UpdateMode,bool DisableInput=false);
public sealed record SubViewportContainerRecord(bool Stretch,int Shrink);
public sealed record WindowRecord(string Title,int X,int Y,int Width,int Height,bool Visible,bool Borderless,ThemeRecord? Theme=null,string? ThemeType=null,string? TitleFont=null,string? TitleFontPath=null);
public sealed record AnimationPlayerRecord(string Root,string Autoplay,float Speed,int Process,TrackClipRecord[] Clips,AnimationLibraryBinding[]? Libraries=null);
public sealed record TrackClipRecord(string Name,double Length,int Loop,ValueTrackRecord[] Tracks);
public sealed record ValueTrackRecord(string Target,string Property,bool Nearest,bool Vector,TrackKeyRecord[] Keys,int Kind=0,bool Wrap=false);
public sealed record TrackKeyRecord(double Time,float X,float Y,float Z=0,float W=0,float Ease=1,string? Texture=null);
public sealed record SpriteAnimationRecord(string Animation,string Autoplay,int Frame,float Progress,float Speed,bool Centered,
    float OffsetX,float OffsetY,bool FlipX,bool FlipY,bool Visible,AnimationClipRecord[] Clips,string? FrameSetId=null);
public sealed record AnimationClipRecord(string Name,double Fps,int Loop,AnimationFrameRecord[] Frames);
public sealed record AnimationFrameRecord(string? Texture,float Duration,float[]? Region=null,float[]? Margin=null,bool FilterClip=false);
public sealed record TimerRecord(double Wait,int Process,bool OneShot,bool Autostart,bool IgnoreTimeScale);
public sealed record TileMapRecord(int Width,int Height,bool Enabled,bool Visible,TileRecord[] Definitions,int[] Cells);
public sealed record TileRecord(string Texture,int Source,int AtlasX,int AtlasY,int Alternate,int U,int V,bool FlipX,bool FlipY,TileFrameRecord[]? Frames=null,bool Transpose=false);
public sealed record TileFrameRecord(int U,int V,double End);
public sealed record PathRecord(Curve2DRecord? Curve=null,float Progress=0,float HOffset=0,float VOffset=0,
    bool Rotates=true,bool Cubic=true,bool Loop=true,float? ProgressRatio=null);
public sealed record Curve2DRecord(string? Id,float BakeInterval,CurvePointRecord[] Points);
public sealed record CurvePointRecord(float X,float Y,float InX,float InY,float OutX,float OutY);
public sealed record TransformRecord(float Rotation,float ScaleX,float ScaleY,float Skew);
public sealed record CameraRecord(bool Enabled,float ZoomX,float ZoomY,float OffsetX,float OffsetY,int Anchor,bool IgnoreRotation,
    bool LimitEnabled=true,int LimitLeft=-10_000_000,int LimitTop=-10_000_000,int LimitRight=10_000_000,int LimitBottom=10_000_000,
    bool LimitSmoothed=false,bool PositionSmoothingEnabled=false,float PositionSmoothingSpeed=5,int ProcessCallback=1,
    bool RotationSmoothingEnabled=false,float RotationSmoothingSpeed=5,bool DragHorizontalEnabled=false,bool DragVerticalEnabled=false,
    float DragHorizontalOffset=0,float DragVerticalOffset=0,float DragLeftMargin=.2f,float DragTopMargin=.2f,float DragRightMargin=.2f,float DragBottomMargin=.2f);
public sealed record ExportField(string Kind,int Number,string? Asset,string? Text=null);

public sealed record MaterialRecord(string Shader,Dictionary<string,float> Params,string? SourcePath=null,Dictionary<string,float[]>? VectorParams=null,Dictionary<string,string>? SamplerParams=null,Dictionary<string,int>? IntParams=null,Dictionary<string,bool>? BoolParams=null);
public sealed record ShaderDescriptor(int Blend,string[] Names,float[] Defaults,string[]? VectorNames=null,string[]? VectorKinds=null,float[]? VectorDefaults=null,string[]? SamplerNames=null,bool[]? SamplerLinear=null,bool CanvasBuiltins=false,int ScreenSampler=-1,bool ScreenMipmaps=false);

public sealed record AudioRecord(string? Asset,string? Codec,int Rate,int Channels,bool Loop,int LoopBegin,int LoopEnd,double LoopOffset,float VolumeDb,string Bus="Master",int Polyphony=0);
public sealed record AudioBusRecord(string Name,float VolumeDb,bool Muted);

public sealed record UiRecord(float[] Anchors,float[] Offsets,float MinWidth,float MinHeight,int Horizontal,int Vertical,float Stretch,int FocusMode,int Separation,
    bool Visible=true,int Mouse=0,CommonUiRecord? Common=null,bool Clip=false,bool PassScroll=true,int GrowX=1,int GrowY=1,int BoxAlignment=0,float Rotation=0,float ScaleX=1,float ScaleY=1,float PivotX=0,float PivotY=0,string? ThemeType=null,string? Tooltip=null,int Cursor=0,int ClipChildren=0,VideoRecord? Video=null,bool BoxReverseSort=false,string[]? FocusNeighbors=null);
public sealed record VideoRecord(string? Stream,bool Autoplay,bool Loop,bool Paused,bool Expand,float VolumeDb,string Bus,int BufferingMsec=500,float SpeedScale=1);
public sealed record CommonUiRecord(float[]? Color=null,ImageUiRecord? Image=null,
    ContainerUiRecord? Container=null,ButtonUiRecord? Button=null,RangeUiRecord? Range=null,LabelRecord? Caption=null,ScrollUiRecord? Scroll=null,PanelUiRecord? Panel=null,
    TextureButtonRecord? TextureButton=null,RichTextRecord? RichText=null,ThemeRecord? Theme=null,ThemeItem[]? Overrides=null,LineEditRecord? LineEdit=null,TabRecord? Tab=null,OptionRecord? Option=null,SpinRecord? Spin=null,int? FlowAlignment=null,TreeRecord? Tree=null);
public sealed record PanelUiRecord(float[] Color,float[] Margins);
public sealed record ScrollUiRecord(int X,int Y,int Horizontal,int Vertical,bool Follow,bool HorizontalDefault,float HThickness,float VThickness,int HSeparation,int VSeparation,double HStep,double VStep,bool DrawFocusBorder=false);
public sealed record ImageUiRecord(string? Asset,int Expand,int Stretch,bool FlipH,bool FlipV);
public sealed record ContainerUiRecord(int[]? Margins=null,bool TopLeft=false,int Columns=1,int HSeparation=4,int VSeparation=4);
public sealed record ButtonUiRecord(string Text,int Alignment,bool Flat,bool Disabled,bool Toggle,bool Pressed,int Action);
public sealed record RangeUiRecord(double Min,double Max,double Step,double Page,double Value,bool Rounded,bool AllowGreater,
    bool AllowLesser,bool Editable=true,bool Scrollable=true,int Ticks=0,bool TicksOnBorders=false,bool CenterGrabber=false,
    int Grabber=12,bool Percentage=true,int Fill=0,bool Indeterminate=false,int TicksPosition=0);

public sealed record LabelRecord(string Text,string Font,int Size,int Spacing,int Wrap,int Horizontal,int Vertical,float[] Color,string? ResourcePath=null,bool ProjectDefault=false,bool ClipText=false,int Overrun=0,int MaxLines=-1,LabelSettingsRecord? Settings=null,TextFitRecord? FontFit=null);

public sealed record ActionRecord(string Name,float Deadzone,InputBinding[] Bindings);
public sealed record InputBinding(int Kind,int Code,int Modifiers=0);

public sealed record FileDialogRecord(string Title,int Mode,int Access,bool Native,string[] Filters);
public sealed record TextureButtonRecord(string? Normal,string? Pressed,string? Hover,string? Disabled,string? Focused,int Stretch,bool IgnoreSize,bool FlipH,bool FlipV);
public sealed record RichTextRecord(string Text,bool Bbcode,bool Fit,bool Scroll,bool Follow,int Wrap,bool Selectable,int Characters,int VisibleBehavior,int Alignment=0,TextFitRecord? FontFit=null);
public sealed record TextFitRecord(bool Enabled,int Minimum=10,int Maximum=60);
public sealed record LabelSettingsRecord(string? Font,string? Path,int Size,float Spacing,float[] Color,int Outline,float[] OutlineColor,int Shadow,float ShadowX,float ShadowY,float[] ShadowColor);
public sealed record ThemeRecord(string? DefaultFont,string? FontPath,int DefaultSize,ThemeItem[] Items,ThemeVariationRecord[]? Variations=null);
public sealed record ThemeVariationRecord(string Name,string Base);
public sealed record ThemeItem(string Type,string Name,string Kind,int Number=0,float[]? Color=null,string? Asset=null,string? Path=null,StyleRecord? Style=null);
public sealed record StyleRecord(string Kind,float[] Margins,float[]? Color=null,float[]? Border=null,int[]? Widths=null,int[]? Corners=null,
    float[]? Expand=null,bool Center=true,string? Texture=null,float[]? Region=null,float[]? TextureMargins=null,int H=0,int V=0,int ShadowSize=0,float[]? ShadowColor=null,float[]? ShadowOffset=null,
    bool AntiAliasing=true,float AntiAliasingSize=1,int CornerDetail=8);

public sealed record PressedConnection(int Target,string Method);
public enum SceneSignal { Pressed, Toggled, ValueChanged, Timeout }
public sealed record SceneConnection(int Target, SceneSignal Signal, string Method);

public sealed record LineEditRecord(string Text,string Placeholder,bool Editable,bool SelectAll,int MaxLength,bool ContextMenu,bool Clear,int Alignment,bool KeepEditing);
public sealed record SpinRecord(string Format,string PluralFormat,bool Editable,bool SelectAll,bool Update,double Arrow,int Alignment,int FormatAutoTranslateMode=2);
public sealed record TreeRecord(int Columns,bool HideRoot,bool ColumnTitles,int SelectMode);
public sealed record TabRecord(int Current,bool Visible,bool HiddenForMinimum,string[] Titles,bool[] Disabled,bool[]? Hidden=null,int Position=0);
public sealed record OptionRecord(int Selected,bool AllowReselect,bool Fit,OptionItem[] Items);
public sealed record OptionItem(string Text,int Id,bool Disabled,bool Separator,string? Icon=null);

public sealed record AnimationLibraryRecord(TrackClipRecord[] Clips);
public sealed record AnimationLibraryBinding(string Name,string? Path,AnimationLibraryRecord? Inline);
public sealed record AnimationTreeRecord(string Root,string Player,bool Active,int Process,AnimationStateRecord[] States,AnimationTransitionRecord[] Transitions,float StartX=0,float StartY=0,float EndX=0,float EndY=0);
public sealed record AnimationStateRecord(string Name,string Clip,float X=0,float Y=0);
public sealed record AnimationTransitionRecord(string From,string To,int Switch,int Advance,bool Reset,int Priority);

public sealed record ParallaxRecord(float ScaleX,float ScaleY,float OffsetX,float OffsetY,float RepeatX,float RepeatY,int RepeatTimes);
