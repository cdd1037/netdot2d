namespace Godot;

public class TabContainer : Container
{
    private readonly Dictionary<Control, string> _titles = [];
    private readonly Dictionary<Control, Texture2D> _icons = [];
    private readonly HashSet<Control> _disabled = [], _hidden = [];
    private Control? _current;
    private int _hover = -1, _offset, _arrowHover;
    private bool _revealSelection = true;
    private float _lastHeaderWidth = -1;
    private bool _tabsVisible = true;
    private TabPosition _tabsPosition;
    public enum TabPosition { Top, Bottom, Max }
    public TabContainer()
    {
        FocusMode = FocusModeEnum.All;
        MouseExited += () => { _hover = -1; _arrowHover = 0; QueueRedraw(); };
        FocusEntered += QueueRedraw; FocusExited += QueueRedraw;
    }
    private Control[]? _pages;
    internal Control[] Pages => _pages ??= GetChildren().OfType<Control>().ToArray();
    public event Action<long>? TabChanged, TabSelected;
    public int CurrentTab
    {
        get => Array.IndexOf(Pages, _current);
        set
        {
            var pages = Pages;
            if (value == -1 && !pages.Any(IsSelectable)) { SelectPage(null, -1); return; }
            if (value < 0 || value >= pages.Length) return;
            SelectPage(pages[value], value);
        }
    }
    public bool TabsVisible
    { get => _tabsVisible; set { if (_tabsVisible != value) { _tabsVisible = value; InvalidateLayout(); QueueRedraw(); } } }
    public TabPosition TabsPosition
    {
        get => _tabsPosition;
        set
        {
            if (value is not (TabPosition.Top or TabPosition.Bottom) || value == _tabsPosition) return;
            _tabsPosition = value; ClearHover();
        }
    }
    private float HeaderTop(float height) => TabsPosition == TabPosition.Bottom ? Size.Y - height : 0;
    internal float ContentTop => TabsPosition == TabPosition.Top ? HeaderHeight : 0;
    public bool UseHiddenTabsForMinSize
    {
        get;
        set { if (field != value) { field = value; InvalidateLayout(); } }
    }
    public int GetTabCount() => Pages.Length;
    public Control GetTabControl(int tab) => Pages[tab];
    public Control? GetCurrentTabControl() => _current;
    public string GetTabTitle(int tab) => Title(Pages[tab]);
    public void SetTabTitle(int tab, string title) { _titles[Pages[tab]] = title; InvalidateLayout(); QueueRedraw(); }
    public Texture2D? GetTabIcon(int tab) => Icon(Pages[tab]);
    public void SetTabIcon(int tab, Texture2D? icon)
    {
        var page = Pages[tab];
        if (icon is null) _icons.Remove(page); else _icons[page] = icon;
        ClearHover();
    }
    public void SetTabDisabled(int tab, bool disabled)
    {
        var page = Pages[tab]; if (disabled) _disabled.Add(page); else _disabled.Remove(page);
        QueueRedraw();
    }
    public bool IsTabDisabled(int tab) => _disabled.Contains(Pages[tab]);
    public bool IsTabHidden(int tab) => _hidden.Contains(Pages[tab]);
    public void SetTabHidden(int tab, bool hidden)
    {
        var pages = Pages;
        var page = pages[tab];
        if (!(hidden ? _hidden.Add(page) : _hidden.Remove(page))) return;
        ClearHover();
        if (page != _current || !page.Visible || !IsInsideTree() || pages.Length <= 1) return;
        // Godot hides the changed page first, then prefers the next available page.
        if (!SelectAvailable(pages, tab, 1) && !SelectAvailable(pages, tab, -1) && !IsSelectable(page))
            SelectPage(null, -1);
    }
    private bool SelectAvailable(Control[] pages, int from, int step)
    {
        for (int i = from + step; i >= 0 && i < pages.Length; i += step)
        {
            if (!IsSelectable(pages[i])) continue;
            SelectPage(pages[i], i);
            return true;
        }
        return false;
    }
    private bool IsSelectable(Control page) => !_disabled.Contains(page) && !_hidden.Contains(page);
    private string Title(Control page) => _titles.GetValueOrDefault(page, page.Name);
    private Texture2D? Icon(Control page) => _icons.GetValueOrDefault(page);
    private void SelectPage(Control? page, int index)
    {
        bool changed = _current != page;
        _current = page;
        _revealSelection = true;
        var pages = Pages;
        foreach (var candidate in pages)
        {
            candidate.Visible = candidate == page;
            if (_current != page || _pages != pages) return;
        }
        InvalidateLayout();
        QueueRedraw();
        TabSelected?.Invoke(index);
        // The selection callback can change the current tab or remove the page.
        if (changed && _current == page && CurrentTab == index) TabChanged?.Invoke(index);
    }
    internal override void OnChildrenChanged(Node? removed)
    {
        _pages = null;
        if (removed is Control page)
        {
            _titles.Remove(page);
            _icons.Remove(page);
            _disabled.Remove(page);
            _hidden.Remove(page);
        }
        var pages = Pages;
        int index = Array.IndexOf(pages, _current);
        if (index < 0) { _current = pages.Length > 0 ? pages[0] : null; index = pages.Length > 0 ? 0 : -1; }
        for (int i = 0; i < pages.Length; i++)
        {
            pages[i].Visible = i == index;
            if (_pages != pages || _current != pages[index]) return;
        }
        ClearHover();
    }

    internal override void OnNodeFreed()
    {
        _pages = null;
        _current = null;
        _titles.Clear();
        _icons.Clear();
        _disabled.Clear();
        _hidden.Clear();
        base.OnNodeFreed();
    }
    private void ClearHover() { _hover = -1; _arrowHover = 0; _revealSelection = true; InvalidateLayout(); QueueRedraw(); }
    private string State(Control page, int index) => _disabled.Contains(page) ? "tab_disabled" : page == _current ?
        "tab_selected" : _hover == index ? "tab_hovered" : "tab_unselected";
    internal StyleBox? Body => FindStyleBox("panel");
    private StyleBox? HeaderBackground => FindStyleBox("tabbar_background");
    internal float HeaderHeight
    {
        get
        {
            var pages = Pages;
            if (!TabsVisible || pages.Length == 0) return 0;
            float bar = HeaderBackground?.GetMinimumSize().Y ?? 0;
            int px = GetThemeFontSize("font_size");
            var font = FindThemeFont();
            float content = -1;
            int separation = IconSeparation;
            foreach (var page in pages)
                if (!_hidden.Contains(page))
                    content = MathF.Max(content, TabCaption.Measure(font, px, Title(page), Icon(page), separation).Y);
            if (content < 0) return MathF.Ceiling(bar);
            float margins = 0;
            foreach (string state in HeaderStates) margins = Math.Max(margins, FindStyleBox(state)?.GetMinimumSize().Y ?? 8);
            return MathF.Ceiling(content + margins + bar);
        }
    }
    private int IconSeparation => FindThemeConstant("h_separation") ?? 4;
    private static readonly string[] HeaderStates = ["tab_selected", "tab_unselected", "tab_hovered", "tab_disabled"];
    private record struct HeaderLayout(Rect2[] Tabs, Rect2 Previous, Rect2 Next, bool HasPrevious, bool HasNext);
    private HeaderLayout LayoutHeader(Control[] pages)
    {
        var rectangles = new Rect2[pages.Length];
        float height = HeaderHeight;
        if (height <= 0) return new(rectangles, default, default, false, false);
        var font = FindThemeFont(); int px = GetThemeFontSize("font_size");
        var background = HeaderBackground;
        float top = background?.GetMargin(Side.Top) ?? 0;
        float y = HeaderTop(height) + top;
        height = MathF.Max(0, height - top - (background?.GetMargin(Side.Bottom) ?? 0));
        float left = (background?.GetMargin(Side.Left) ?? 0) + GetThemeConstant("side_margin");
        float right = Size.X - (background?.GetMargin(Side.Right) ?? 0);
        float available = MathF.Max(0, right - left);
        int separation = GetThemeConstant("tab_separation");
        var visible = new List<(int Index, float Width)>();
        for (int i = 0; i < pages.Length; i++)
        {
            if (_hidden.Contains(pages[i])) continue;
            string title = Title(pages[i]);
            float margin = pages[i] == _current || _disabled.Contains(pages[i]) ?
                FindStyleBox(State(pages[i], i))?.GetMinimumSize().X ?? 20 :
                MathF.Max(FindStyleBox("tab_unselected")?.GetMinimumSize().X ?? 20,
                    FindStyleBox("tab_hovered")?.GetMinimumSize().X ?? 0);
            float width = MathF.Ceiling(TabCaption.Measure(font, px, title, Icon(pages[i]), IconSeparation).X + margin);
            visible.Add((i, width));
        }
        if (visible.Count == 0) { _offset = 0; return new(rectangles, default, default, false, false); }
        bool overflow = visible.Count > 1 && visible.Sum(tab => tab.Width) + separation * (visible.Count - 1) > available;
        float previousWidth = FindThemeIcon("decrement")?.GetWidth() ?? 14;
        float nextWidth = FindThemeIcon("increment")?.GetWidth() ?? 14;
        float limit = overflow ? MathF.Max(left, right - previousWidth - nextWidth) : right;
        if (_lastHeaderWidth != available) { _lastHeaderWidth = available; _revealSelection = true; }
        _offset = overflow ? Math.Clamp(_offset, 0, visible.Count - 1) : 0;
        if (_revealSelection && overflow)
        {
            int selected = visible.FindIndex(tab => pages[tab.Index] == _current);
            if (selected >= 0)
            {
                if (selected < _offset) _offset = selected;
                float width = (selected - _offset) * separation;
                for (int i = _offset; i <= selected; i++) width += visible[i].Width;
                while (_offset < selected && width > limit - left) width -= visible[_offset++].Width + separation;
            }
        }
        _revealSelection = false;
        float x = left; int drawn = _offset;
        for (; drawn < visible.Count; drawn++)
        {
            var (index, width) = visible[drawn];
            if (drawn > _offset && x + width > limit) break;
            rectangles[index] = new(x, y, MathF.Max(0, MathF.Min(width, limit - x)), height);
            x += width + separation;
        }
        return overflow ? new(rectangles, new(right - previousWidth - nextWidth, y, previousWidth, height),
            new(right - nextWidth, y, nextWidth, height), _offset > 0, drawn < visible.Count) :
            new(rectangles, default, default, false, false);
    }

    private void DrawArrow(Rect2 box, bool previous, bool enabled)
    {
        if (!box.HasArea()) return;
        string name = previous ? "decrement" : "increment";
        var texture = (enabled && _arrowHover == (previous ? -1 : 1) ? FindThemeIcon(name + "_highlight") : null) ?? FindThemeIcon(name);
        var color = new Color(1, 1, 1, enabled ? 1 : .5f);
        if (texture is not null)
        {
            DrawTexture(texture, new(box.Position.X, box.Position.Y + MathF.Floor((box.Size.Y - texture.GetHeight()) / 2)), color);
            return;
        }
        float x = box.Position.X + box.Size.X / 2, y = box.Position.Y + box.Size.Y / 2, d = previous ? -1 : 1;
        DrawLine(new(x - 2 * d, y - 3), new(x + 2 * d, y), color, 1);
        DrawLine(new(x + 2 * d, y), new(x - 2 * d, y + 3), color, 1);
    }
    public override void _GuiInput(InputEvent input)
    {
        if (!TabsVisible) return;
        var pages = Pages; if (pages.Length == 0) return;
        if (input is InputEventMouse mouse)
        {
            var header = LayoutHeader(pages);
            int arrow = header.Previous.HasPoint(mouse.Position) ? -1 : header.Next.HasPoint(mouse.Position) ? 1 : 0;
            int index = arrow == 0 ? Array.FindIndex(header.Tabs, r => r.HasPoint(mouse.Position)) : -1;
            if (_hover != index || _arrowHover != arrow) { _hover = index; _arrowHover = arrow; QueueRedraw(); }
            if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
            {
                if (arrow != 0)
                {
                    if (arrow < 0 ? header.HasPrevious : header.HasNext) _offset += arrow;
                    QueueRedraw(); AcceptEvent();
                }
                else if (index >= 0 && IsSelectable(pages[index])) { AcceptEvent(); SelectPage(pages[index], index); }
            }
        }
        else if (input is InputEventKey { Pressed: true, Keycode: Key.Left or Key.Right } key)
        {
            int step = key.Keycode == Key.Left ? -1 : 1;
            if (SelectAvailable(pages, CurrentTab, step)) AcceptEvent();
        }
    }
    private void DrawTabStyle(StyleBox style, Rect2 bounds)
    {
        if (TabsPosition == TabPosition.Top) { DrawStyleBox(style, bounds); return; }
        float expansion = style switch
        {
            StyleBoxFlat flat => flat.ExpandMarginTop + flat.ExpandMarginBottom,
            StyleBoxTexture texture => texture.ExpandMarginTop + texture.ExpandMarginBottom,
            _ => 0
        };
        DrawSetTransform(new(0, 2 * bounds.Position.Y + bounds.Size.Y + expansion), scale: new Vector2(1, -1));
        try { DrawStyleBox(style, bounds); }
        finally { DrawSetTransform(Vector2.Zero); }
    }

    internal override void DrawBuiltIn()
    {
        float height = HeaderHeight;
        if (height > 0 && HeaderBackground is { } bar) DrawStyleBox(bar, new(0, HeaderTop(height), Size.X, height));
        var body = new Rect2(0, TabsPosition == TabPosition.Top ? height : 0, Size.X, Math.Max(0, Size.Y - height));
        if (Body is { } styleBody) DrawStyleBox(styleBody, body);
        else DrawRect(body, new Color(.14f, .14f, .17f));
    }

    internal override void DrawBuiltInOverlay()
    {
        if (!TabsVisible) return;
        var pages = Pages;
        var font = FindThemeFont(); int px = GetThemeFontSize("font_size");
        var header = LayoutHeader(pages);
        for (int i = 0; i < pages.Length; i++)
        {
            var r = header.Tabs[i];
            if (!r.HasArea()) continue;
            var state = State(pages[i], i);
            var style = FindStyleBox(state);
            if (style is not null) DrawTabStyle(style, r);
            else DrawRect(r, pages[i] == _current ? new Color(.28f, .35f, .44f) : new Color(.2f, .22f, .26f));
            if (pages[i] == _current && HasFocus() && FindStyleBox("tab_focus") is { } focus) DrawStyleBox(focus, r);
            string color = pages[i] == _current ? "font_selected_color" : _disabled.Contains(pages[i]) ?
                "font_disabled_color" : _hover == i ? "font_hovered_color" : "font_unselected_color";
            TabCaption.Draw(this, r, style, font, px, Title(pages[i]), Icon(pages[i]), IconSeparation,
                FindThemeColor(color) ?? GetThemeColor("font_color"),
                TabCaption.IconTint(this, pages[i] == _current, _disabled.Contains(pages[i]), _hover == i));
        }
        DrawArrow(header.Previous, true, header.HasPrevious);
        DrawArrow(header.Next, false, header.HasNext);
    }
}
