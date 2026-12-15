namespace NetDot2D.Pack;

public sealed record UiRecord(
    float[] Anchors,
    float[] Offsets,
    float MinWidth,
    float MinHeight,
    int Horizontal,
    int Vertical,
    float Stretch,
    int FocusMode,
    int Separation,
    bool Visible = true,
    int Mouse = 0,
    CommonUiRecord? Common = null,
    bool Clip = false,
    bool PassScroll = true,
    int GrowX = 1,
    int GrowY = 1,
    int BoxAlignment = 0,
    float Rotation = 0,
    float ScaleX = 1,
    float ScaleY = 1,
    float PivotX = 0,
    float PivotY = 0,
    string? ThemeType = null,
    string? Tooltip = null,
    int Cursor = 0,
    int ClipChildren = 0,
    VideoRecord? Video = null,
    bool BoxReverseSort = false,
    string[]? FocusNeighbors = null);

public sealed record CommonUiRecord(
    float[]? Color = null,
    ImageUiRecord? Image = null,
    ContainerUiRecord? Container = null,
    ButtonUiRecord? Button = null,
    RangeUiRecord? Range = null,
    LabelRecord? Caption = null,
    ScrollUiRecord? Scroll = null,
    PanelUiRecord? Panel = null,
    TextureButtonRecord? TextureButton = null,
    RichTextRecord? RichText = null,
    ThemeRecord? Theme = null,
    ThemeItem[]? Overrides = null,
    LineEditRecord? LineEdit = null,
    TabRecord? Tab = null,
    OptionRecord? Option = null,
    SpinRecord? Spin = null,
    int? FlowAlignment = null,
    TreeRecord? Tree = null);

public sealed record PanelUiRecord(float[] Color, float[] Margins);

public sealed record ScrollUiRecord(
    int X,
    int Y,
    int Horizontal,
    int Vertical,
    bool Follow,
    bool HorizontalDefault,
    float HThickness,
    float VThickness,
    int HSeparation,
    int VSeparation,
    double HStep,
    double VStep,
    bool DrawFocusBorder = false);

public sealed record ImageUiRecord(string? Asset, int Expand, int Stretch, bool FlipH, bool FlipV);

public sealed record ContainerUiRecord(
    int[]? Margins = null,
    bool TopLeft = false,
    int Columns = 1,
    int HSeparation = 4,
    int VSeparation = 4);

public sealed record ButtonUiRecord(
    string Text,
    int Alignment,
    bool Flat,
    bool Disabled,
    bool Toggle,
    bool Pressed,
    int Action);

public sealed record RangeUiRecord(
    double Min,
    double Max,
    double Step,
    double Page,
    double Value,
    bool Rounded,
    bool AllowGreater,
    bool AllowLesser,
    bool Editable = true,
    bool Scrollable = true,
    int Ticks = 0,
    bool TicksOnBorders = false,
    bool CenterGrabber = false,
    int Grabber = 16,
    bool Percentage = true,
    int Fill = 0,
    bool Indeterminate = false,
    int TicksPosition = 0);

public sealed record FileDialogRecord(string Title, int Mode, int Access, bool Native, string[] Filters);

public sealed record TextureButtonRecord(
    string? Normal,
    string? Pressed,
    string? Hover,
    string? Disabled,
    string? Focused,
    int Stretch,
    bool IgnoreSize,
    bool FlipH,
    bool FlipV);

public sealed record LineEditRecord(
    string Text,
    string Placeholder,
    bool Editable,
    bool SelectAll,
    int MaxLength,
    bool ContextMenu,
    bool Clear,
    int Alignment,
    bool KeepEditing);

public sealed record SpinRecord(
    string Format,
    string PluralFormat,
    bool Editable,
    bool SelectAll,
    bool Update,
    double Arrow,
    int Alignment,
    int FormatAutoTranslateMode = 2);

public sealed record TreeRecord(int Columns, bool HideRoot, bool ColumnTitles, int SelectMode);

public sealed record TabRecord(
    int Current,
    bool Visible,
    bool HiddenForMinimum,
    string[] Titles,
    bool[] Disabled,
    bool[]? Hidden = null,
    int Position = 0);

public sealed record OptionRecord(int Selected, bool AllowReselect, bool Fit, OptionItem[] Items);

public sealed record OptionItem(string Text, int Id, bool Disabled, bool Separator, string? Icon = null);
