using Godot;

namespace Demo;
public partial class ScrollProbe:Node
{
    private ScrollContainer _list=null!;
    private int _frames;
    private (int X,int Y)? _old;
    private bool _reportFocus;
    public override void _Ready()
    {
        _list=GetNode<ScrollContainer>("UI/List");
        _list.GetNode<Button>("Content/Leak").Pressed+=()=>GD.Print("SCROLL BAD unclipped mouse");
        _list.GetNode<Button>("Content/Last").Pressed+=()=>GD.Print("SCROLL activated last");
    }
    public override void _Process(double delta)
    {
        if(++_frames<3)return;
        if(_reportFocus)
        {
            _reportFocus=false;
            var b=_list.GetNode<Button>("Content/Last");
            GD.Print($"SCROLL focus={b.HasFocus()} y={b.GlobalPosition.Y:0.#} bottom={b.GlobalPosition.Y+b.Size.Y:0.#}");
        }
        var current=(_list.ScrollHorizontal,_list.ScrollVertical);
        if(current!=_old)
        {
            _old=current;
            GD.Print($"SCROLL at {current.ScrollHorizontal},{current.ScrollVertical} page={_list.GetHScrollBar().Page:0},{_list.GetVScrollBar().Page:0}");
        }
        if(Input.IsActionJustPressed("trail_pause"))
        {
            _list.GetNode<Button>("Content/Last").GrabFocus();_reportFocus=true;
        }
        if(Input.IsActionJustPressed("trail_up"))
        {
            _list.ScrollHorizontal=0;_list.ScrollVertical=0;
        }
    }
}
