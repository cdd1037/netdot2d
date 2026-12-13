#nullable enable

using System;
using Godot;

public partial class LiveProbe : Control
{
    private int _frame;
    private Window? _child;

    public override void _Process(double delta)
    {
        if (Environment.GetEnvironmentVariable("NETDOT2D_BACKEND_LIVE_PROBE") != "1") return;
        var root = GetWindow()!;
        GetNode<ColorRect>("Clip/Red").Color = (_frame & 1) == 0 ? Colors.Red : Colors.Blue;
        switch (++_frame)
        {
            case 1:
                if (root.GetWindowId() == 0) throw new InvalidOperationException("Expected a native root.");
                root.Size = new(480, 320);
                break;
            case 12:
                if (root.Size != new Vector2I(480, 320)) throw new InvalidOperationException($"Unexpected root size: {root.Size}");
                _child = new Window { ForceNative = true, Visible = false, Title = "NetDot2D GPU probe child", Size = new(240, 160) };
                _child.AddChild(new ColorRect { Size = new(240, 160), Color = new(0, 1, 0) });
                AddChild(_child);
                _child.Show();
                break;
            case 24:
                if (_child!.GetWindowId() == 0 || _child.GetWindowId() == root.GetWindowId())
                    throw new InvalidOperationException("Expected a distinct native child.");
                _child.QueueFree();
                break;
            case 36:
                if (_child!.IsInsideTree()) throw new InvalidOperationException("Expected child destruction.");
                Console.WriteLine("PASS live native windows");
                GetTree()!.Quit();
                break;
        }
    }
}
