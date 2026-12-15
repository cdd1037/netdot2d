using Godot;

return UnitChecks.Run(args);

internal static partial class UnitChecks
{
    private static readonly (string Module, Action Run)[] Suites =
    [
        ("host", RunHost),
        ("resources", RunResources),
        ("scene", RunScene),
        ("platform", RunPlatform),
        ("rendering", RunRendering),
        ("ui", RunUi),
        ("workflow", RunWorkflow),
    ];

    public static int Run(string[] args)
    {
        if (args is ["--list"])
        {
            foreach (var suite in Suites) Console.WriteLine(suite.Module);
            return 0;
        }
        foreach (string name in args)
        {
            if (Suites.Any(suite => suite.Module == name)) continue;
            Console.Error.WriteLine($"Unknown unit module '{name}'. Use --list for available modules.");
            return 2;
        }

        int passed = 0;
        foreach (var suite in Suites)
        {
            if (args.Length != 0 && !args.Contains(suite.Module)) continue;
            Console.WriteLine($"Running {suite.Module} checks");
            suite.Run();
            passed++;
        }
        Console.WriteLine($"Passed {passed} unit modules.");
        return 0;
    }

    private static ActionState TestActions() => new([
        new("go", .2f, [new(1, 68), new(0, 4194321)]),
        new("fire", .2f, [new(2, 1)])
    ]);

    private static void RunWorkflow()
    {
        PortableExporter();
        BuiltinShaderFormats();
        ExportWorkflow();
        ResourceDiscovery();
        WidgetExport();
    }

    private static void RunHost()
    {
        CleanupCheck.Run();
        FrameCapturePixels();
        LaunchArguments();
    }

    private static void RunResources()
    {
        PackBinaryCodec();
        PackSchema();
        PackArchiveCodec();
        PackTextureCodec();
        AtlasImageReadback();
        LocalAndNativeDialogPaths();
        ConfigurationAndPixels();
        GeneratedAudio();
        AudioNodeLifetime();
        AudioTiming();
    }

    private static void RunScene()
    {
        SceneConstruction();
        SceneMutations();
        SceneCleanup();
        ScenePathUsesResourceCache();
        NodePathLookup();
        WideChildNameIndex();
        SceneQueryAndGroupApis();
        SceneInputSubscriptions();
        ListAndOptionQueries();
        SubViewportContainerUpdates();
        SceneExitLifecycle();
        SceneLifecycleCallbackOrder();
        ProcessOrder(TestActions());
        FrameUpdateLists(TestActions());
        AncestorScopes(TestActions());
        TweensAndTime(TestActions());
        AnimationPlaybackAudit();
        FrameWaiters();
        ScheduledCallbacks();
    }

    private static void RunPlatform()
    {
        WindowCoordinates();
        CameraStretchAndDrag();
        WindowPushedInputAndResize();
        EmbeddedWindowFocusSignals();
        EmbeddedMenuWindowFocusSignals();
        InputEdges(TestActions());
        InputFrameIsolation();
        WindowNotifications();
        NativeChildCanvasLayout();
    }

    private static void RunRendering()
    {
        YSortPaintOrder();
        SceneIndexSnapshot();
        TileUpdateVisibility();
        CameraTransforms(TestActions());
        ImagesAndRetainedDraw();
        ThinCanvasStrokes();
        RoundedStyleMeshes();
        RetainedShapeNodes();
        AtlasRegions();
        ShaderParameters();
    }

    private static void RunUi()
    {
        FullscreenShortcut();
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
        SpinBoxNumbers();
        ButtonStateMargins();
        LineEditActionRouting();
        ScrollClips();
        ThemedScrollbars();
        SystemFontSubpixelMode();
        ScriptGeometry();
        WidgetsAndLayout();
        TreeRowLookup();
        TabPageSnapshots();
        RichTextAndAdvancedWidgets(TestActions());
        AutosizedRichText();
        TextEditingBoundaries();
        LineEditDeleteSignals();
        DialogModality();
    }

    private static void Near(Vector2 actual, Vector2 expected, string what) =>
        Check(MathF.Abs(actual.X - expected.X) < .0001f && MathF.Abs(actual.Y - expected.Y) < .0001f, what);

    private static void Check(bool ok, string what)
    {
        if (!ok) throw new InvalidOperationException(what);
    }
}
