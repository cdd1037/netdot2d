using Godot;

UnitChecks.Run();

internal static partial class UnitChecks
{
    public static void Run()
    {
        CleanupCheck.Run();
        PackBinaryCodec();
        YSortPaintOrder();
        TileUpdateVisibility();
        PackArchiveCodec();
        PackTextureCodec();
        var state=new ActionState([new("go",.2f,[new(1,68),new(0,4194321)]),new("fire",.2f,[new(2,1)])]);
        WindowCoordinates();
        CameraStretchAndDrag();
        WindowPushedInputAndResize();
        FullscreenShortcut();
        EmbeddedWindowFocusSignals();
        EmbeddedMenuWindowFocusSignals();
        ThemeScopesAndSlider();
        BuiltInThemeAndLabel();
        ThemedSurfaces();
        ThemedScrollSeparatorsAndText();
        ThemedListGeometryAndRichSelection();
        SourceDialogControls();
        ThemedControlMinimums();
        CenterContainerLayout();
        ContainerMinimumQueries();
        CustomStylesAndUiQueries();
        FractionalGridTracks();
        PopupSeparatorRows();
        PopupMenuOutlineTheme();
        ButtonCaptionTheme();
        EditorAndSeparatorPaintTheme();
        SharedCaptionOutline();
        RangeTheme();
        SpinBoxThemeStates();
        ButtonStateMargins();
        InputEdges(state);
        ScenePathUsesResourceCache();
        NodePathLookup();
        WideChildNameIndex();
        SceneQueryAndGroupApis();
        SceneInputSubscriptions();
        ListAndOptionQueries();
        SubViewportContainerUpdates();
        SceneExitLifecycle();
        SceneLifecycleCallbackOrder();
        ProcessOrder(state);
        FrameUpdateLists(state);
        AncestorScopes(state);
        CameraTransforms(state);
        TweensAndTime(state);
        LineEditActionRouting();
        AnimationPlaybackAudit();
        ScrollClips();
        ThemedScrollbars();
        SystemFontSubpixelMode();
        ImagesAndRetainedDraw();
        ThinCanvasStrokes();
        RoundedStyleMeshes();
        ScriptGeometry();
        RetainedShapeNodes();
        AtlasRegions();
        AtlasImageReadback();
        WindowNotifications();
        NativeChildCanvasLayout();
        WidgetsAndLayout();
        ShaderParameters();
        RichTextAndAdvancedWidgets(state);
        AutosizedRichText();
        TextEditingBoundaries();
        LineEditDeleteSignals();
        FrameWaiters();
        DialogModality();
        LocalAndNativeDialogPaths();
        ConfigurationAndPixels();
        GeneratedAudio();
        AudioNodeLifetime();
        AudioTiming();
        LaunchArguments();
    }

    static void Near(Vector2 actual,Vector2 expected,string what)=>
        Check(MathF.Abs(actual.X-expected.X)<.0001f&&MathF.Abs(actual.Y-expected.Y)<.0001f,what);
    static void Check(bool ok,string what){if(!ok)throw new InvalidOperationException(what);}
}
