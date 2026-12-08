using Godot;
namespace Demo;
public partial class Player : Node2D
{
    [Export] public int Step { get; set; } = 4;
    [Export] public Texture2D? Skin { get; set; }
    private Sprite2D _sprite = null!;
    public override void _Ready()
    {
        _sprite = GetNode<Sprite2D>("Sprite");
        _sprite.Texture = Skin ?? throw new InvalidOperationException("Missing exported Skin");
        GetNode<Button>("Ui/Move").Pressed += Move;
        Report("ready");
    }
    private void Move()
    {
        _sprite.Position += new Vector2(Step, 0);
        if(_sprite.Material is ShaderMaterial material)material.SetShaderParameter("gain",0.5f);
        Report("pressed");
    }
    private void Report(string phase) => GD.Print(FormattableString.Invariant(
        $"TRACE {phase} root={Position.X},{Position.Y} sprite={_sprite.Position.X},{_sprite.Position.Y} step={Step} texture={_sprite.Texture!.GetWidth()}x{_sprite.Texture.GetHeight()}"));
}
