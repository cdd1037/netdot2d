using Godot;

public sealed class Fixture : Control
{
    public override void _Ready()
    {
        var entry = new LineEdit { Name = "Programmatic", Position = new(10, 10), Size = new(170, 25), Text = "Code" };
        AddChild(entry);
        if (!entry.PointerDown(15) || !entry.EditKey(new InputEventKey { Keycode = Key.End, Pressed = true }))
            throw new InvalidOperationException("Code-created control lost input behavior.");
        var options = GD.Load<PackedScene>("res://extra.tscn")!.Instantiate<OptionButton>();
        if (options.ItemCount != 1 || options.Selected != 0 || options.GetItemId(0) != 23)
            throw new InvalidOperationException("Nested scene lost its packed binder.");
        AddChild(options);
        Console.WriteLine("PASS programmatic control and packed nested option");
    }
}
