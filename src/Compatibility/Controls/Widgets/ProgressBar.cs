namespace Godot;

public class ProgressBar : Range
{
    public enum FillModeEnum { BeginToEnd, EndToBegin, TopToBottom, BottomToTop }
    public int FillMode { get; set; }
    private bool _showPercentage = true;
    public bool ShowPercentage
    {
        get => _showPercentage;
        set { if (_showPercentage != value) { _showPercentage = value; InvalidateLayout(); QueueRedraw(); } }
    }
    internal override Vector2 Intrinsic
    {
        get
        {
            var background = FindStyleBox("background")?.GetMinimumSize() ?? default;
            var fill = FindStyleBox("fill")?.GetMinimumSize() ?? default;
            float height = ShowPercentage && FindThemeFont() is { } font ?
                background.Y + font.GetStringSize("100%", fontSize: GetThemeFontSize("font_size")).Y : 1;
            return new(MathF.Max(1, MathF.Max(background.X, fill.X)), MathF.Max(height, MathF.Max(background.Y, fill.Y)));
        }
    }
    private bool _indeterminate;
    private double _progress;
    public bool Indeterminate { get => _indeterminate; set { if (_indeterminate != value) { _indeterminate = value; _progress = 0; RefreshFrameUpdates(); QueueRedraw(); } } }
    public ProgressBar() => Step = .01;
    protected override void OnValueStored() => QueueRedraw();
    internal override void DrawBuiltIn()
    {
        if (!ShowPercentage || Indeterminate || Size.X <= 0 || Size.Y <= 0 || FindThemeFont() is not { } font) return;
        int point = GetThemeFontSize("font_size");
        string caption = Math.Round(Ratio * 100, MidpointRounding.AwayFromZero)
            .ToString(System.Globalization.CultureInfo.InvariantCulture) + "%";
        var baseline = new Vector2(0, MathF.Floor((Size.Y - font.GetHeight(point)) * .5f) + font.GetAscent(point));
        if (GetThemeConstant("outline_size") is > 0 and var outline)
            DrawStringOutline(font, baseline, caption, HorizontalAlignment.Center, Size.X, point, Math.Min(32, outline),
                GetThemeColor("font_outline_color"));
        DrawString(font, baseline, caption, HorizontalAlignment.Center, Size.X, point, GetThemeColor("font_color"));
    }
    internal override FrameWork InternalFrameWork => Indeterminate ? FrameWork.IdleInternal : FrameWork.None;
    internal override void UpdateInternalFrame(double delta, double rawDelta, bool physics) => AdvanceIndeterminate(delta);
    internal void AdvanceIndeterminate(double dt)
    {
        if (!Indeterminate || !IsVisibleInTree()) return;
        float length = FillMode < 2 ? Size.X : Size.Y, lengthFill = 2 * MathF.Min(Size.X, Size.Y);
        if (length <= 0 || lengthFill <= 0) return;
        _progress += dt * Math.Max(200, Math.Max(Size.X, Size.Y) * .5f);
        if (_progress > length + lengthFill) _progress = FillMode is 1 or 3 ? -lengthFill : 0;
        QueueRedraw();
    }
    public Rect2 DeterminateFill(Vector2 minimum)
    {
        bool horizontal = FillMode < 2;
        float limit = horizontal ? Size.X : Size.Y;
        float margin = horizontal ? minimum.X : minimum.Y;
        float available = limit - (int)margin;
        float fraction = (float)Ratio;
        float filled = MathF.Round(fraction * available, MidpointRounding.AwayFromZero);
        if (filled <= 0) return default;
        float remaining = MathF.Round((1 - fraction) * available, MidpointRounding.AwayFromZero);
        return FillMode switch
        {
            1 => new(remaining, 0, filled + margin, Size.Y),
            2 => new(0, 0, Size.X, filled + margin),
            3 => new(0, remaining, Size.X, filled + margin),
            _ => new(0, 0, filled + margin, Size.Y)
        };
    }
    public Rect2 IndeterminateFill()
    {
        float width = 2 * MathF.Min(Size.X, Size.Y), progress = (float)_progress;
        Rect2 rect = FillMode switch
        {
            1 => new(Size.X - progress, 0, width, Size.Y),
            2 => new(0, progress - width, Size.X, width),
            3 => new(0, Size.Y - progress, Size.X, width),
            _ => new(progress - width, 0, width, Size.Y)
        };
        return new Rect2(Vector2.Zero, Size).Intersection(rect);
    }
}
