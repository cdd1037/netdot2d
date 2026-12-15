namespace NetDot2D.Pack;

public sealed record LabelRecord(
    string Text,
    string Font,
    int Size,
    int Spacing,
    int Wrap,
    int Horizontal,
    int Vertical,
    float[] Color,
    string? ResourcePath = null,
    bool ProjectDefault = false,
    bool ClipText = false,
    int Overrun = 0,
    int MaxLines = -1,
    LabelSettingsRecord? Settings = null,
    TextFitRecord? FontFit = null);

public sealed record RichTextRecord(
    string Text,
    bool Bbcode,
    bool Fit,
    bool Scroll,
    bool Follow,
    int Wrap,
    bool Selectable,
    int Characters,
    int VisibleBehavior,
    int Alignment = 0,
    TextFitRecord? FontFit = null);

public sealed record TextFitRecord(bool Enabled, int Minimum = 10, int Maximum = 60);

public sealed record LabelSettingsRecord(
    string? Font,
    string? Path,
    int Size,
    float Spacing,
    float[] Color,
    int Outline,
    float[] OutlineColor,
    int Shadow,
    float ShadowX,
    float ShadowY,
    float[] ShadowColor);

public sealed record ThemeRecord(
    string? DefaultFont,
    string? FontPath,
    int DefaultSize,
    ThemeItem[] Items,
    ThemeVariationRecord[]? Variations = null);

public sealed record ThemeVariationRecord(string Name, string Base);

public sealed record ThemeItem(
    string Type,
    string Name,
    string Kind,
    int Number = 0,
    float[]? Color = null,
    string? Asset = null,
    string? Path = null,
    StyleRecord? Style = null);

public sealed record StyleRecord(
    string Kind,
    float[] Margins,
    float[]? Color = null,
    float[]? Border = null,
    int[]? Widths = null,
    int[]? Corners = null,
    float[]? Expand = null,
    bool Center = true,
    string? Texture = null,
    float[]? Region = null,
    float[]? TextureMargins = null,
    int H = 0,
    int V = 0,
    int ShadowSize = 0,
    float[]? ShadowColor = null,
    float[]? ShadowOffset = null,
    bool AntiAliasing = true,
    float AntiAliasingSize = 1,
    int CornerDetail = 8);
