using System;
using Godot;

public partial class AlphaProbe : Control
{
    private static readonly Vector2I Small = new(208, 170);
    private static readonly Vector2I Large = new(260, 195);
    private readonly Label _status = new() { Position = new(12, 315), Size = new(545, 28) };
    private Window? _alpha, _opaque;
    private int _frame, _clicks;
    private ColorRect _heartbeat = null!;
    private bool _exercise;

    public override void _Ready()
    {
        var root = GetWindow()!;
        if (root.GetWindowId() == 0)
            throw new InvalidOperationException("This probe requires desktop windows, not capture.");
        root.Title = "NetDot2D native window alpha probe";
        for (int y = 0; y < 7; y++)
        for (int x = 0; x < 13; x++)
            AddChild(Tile(new(x * 48, y * 48), new(48, 48),
                (x + y) % 2 == 0 ? new Color(.1f, .8f, .35f) : new Color(.12f, .18f, .85f)));
        _heartbeat = Tile(new(12, 356), new(30, 20), Colors.Red);
        AddChild(_heartbeat);
        AddChild(_status);
        AddButton("Resize", 12, ResizeWindows);
        AddButton("Hide / show", 134, ToggleWindows);
        AddButton("Close / reopen", 256, RecreateWindows);
        AddButton("Quit", 378, () => GetTree()!.Quit());
        _exercise = Environment.GetEnvironmentVariable("NETDOT2D_ALPHA_EXERCISE") == "1";
    }

    private static ColorRect Tile(Vector2 position, Vector2 size, Color color) =>
        new() { Position = position, Size = size, Color = color, MouseFilter = MouseFilterEnum.Ignore };

    private void AddButton(string text, int x, Action action)
    {
        var button = new Button { Text = text, Position = new(x, 274), Size = new(115, 34) };
        AddChild(button);
        button.Pressed += action;
    }

    private Window Open(string title, bool alpha, int x)
    {
        var child = new Window {
            Title = title, Position = GetWindow()!.Position + new Vector2I(x, 60), Size = Small,
            Visible = false, ForceNative = true, Transient = true, Borderless = true, Transparent = alpha, TransparentBg = alpha,
        };
        child.AddChild(Tile(new(22, 24), new(140, 94), new Color(1, 0, 0, .5f)));
        child.AddChild(Tile(new(42, 42), new(95, 44), Colors.White));
        var target = new Button { Text = "Click once", Position = new(22, 128), Size = new(120, 30) };
        child.AddChild(target);
        target.Pressed += () => {
            _status.Text = $"Input: {title}; clicks: {++_clicks}";
            Console.WriteLine(_status.Text);
        };
        child.CloseRequested += child.Hide;
        AddChild(child);
        child.Show();
        return child;
    }

    private void ResizeWindows()
    {
        foreach (var window in new[] { _alpha, _opaque })
            if (window is not null) window.Size = window.Size == Small ? Large : Small;
    }

    private void ToggleWindows()
    {
        foreach (var window in new[] { _alpha, _opaque })
            if (window is not null) window.Visible = !window.Visible;
    }

    private void RecreateWindows()
    {
        _alpha?.Free();
        _opaque?.Free();
        _alpha = Open("Transparent", true, 26);
        _opaque = Open("Opaque control", false, 330);
    }

    private void CheckWindows()
    {
        if (_alpha!.GetWindowId() == 0 || _opaque!.GetWindowId() == 0 ||
            _alpha.GetWindowId() == _opaque.GetWindowId() ||
            _alpha.GetWindowId() == GetWindow()!.GetWindowId())
            throw new InvalidOperationException("Expected distinct native windows.");
    }

    public override void _Process(double delta)
    {
        ++_frame;
        _heartbeat.Color = (_frame / 20) % 2 == 0 ? Colors.Red : Colors.White;
        if (_frame == 2) RecreateWindows();
        if (_frame == 16) CheckWindows();
        if (!_exercise) return;
        switch (_frame)
        {
            case 24: ResizeWindows(); break;
            case 40: ToggleWindows(); break;
            case 52: ToggleWindows(); break;
            case 68: RecreateWindows(); break;
            case 88:
                CheckWindows();
                Console.WriteLine("PASS native alpha lifecycle (visual compositing not verified)");
                GetTree()!.Quit();
                break;
        }
    }
}
