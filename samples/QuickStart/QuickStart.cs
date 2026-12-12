using Godot;

namespace Demo;

public partial class QuickStart : Control
{
    private int _clicks;

    public override void _Ready()
    {
        var button = GetNode<Button>("Button");
        button.Pressed += () => button.Text = $"Clicks: {++_clicks}";
    }
}
