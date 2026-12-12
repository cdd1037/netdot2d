using Godot;

namespace NetDot2D.Runtime;

internal sealed partial class PlayerHost
{
    private Slider? _drag;
    private LineEdit? _clearEdit;

    private bool BeginLeft(Control target,Vector2 point)
    {
        if(target is ScrollContainer scroll)return BeginScrollBar(scroll,point.X,point.Y);
        if(target is ScrollBar bar)return BeginStandaloneBar(bar,point);
        if(target is LineEdit line&&line.BeginClearPress(point)){_clearEdit=line;return true;}
        if(target.BuiltInPointerDown(point))return true;
        if(target is BaseButton {Disabled:false} button)
        {
            _armed=button;button.EmitDown(pointer:true);return true;
        }
        if(target is Slider {Editable:true} slider)
        {
            _drag=slider;var at=slider.CanvasToLocal(point)+slider.GlobalPosition;slider.BeginDrag(at.X,at.Y);return true;
        }
        return false;
    }
    private bool EndLeft(Vector2 point,bool activate)
    {
        var button=_armed;var slider=_drag;var scroll=_barDrag?.Owner;var line=_clearEdit;
        bool owned=button is not null||slider is not null||_barDrag is not null||_standaloneDrag is not null||line is not null;
        _armed=null;_barDrag=null;_standaloneDrag=null;_drag=null;_clearEdit=null;
        line?.EndClearPress(point,activate&&line.IsInsideTree()&&line.IsVisibleInTree()&&line.CanProcess());
        scroll?.EndScrollGesture();
        if(button is not null)button.EmitUp(activate&&InputViewport.GetVisibleRect().HasPoint(point)&&button.IsVisibleInTree()&&button.CanProcess()&&button.HasVisiblePoint(point.X,point.Y));
        if(slider is {Editable:true})slider.EndDrag();
        return owned;
    }
    private bool SliderKey(int key)
    {
        if(_focus.Focused is not Slider {Editable:true} s||!s.IsVisibleInTree()||!s.CanProcess())return false;
        const int special=1<<22;
        int move=s.Vertical?(key==special+16?1:key==special+18?-1:0):(key==special+17?1:key==special+15?-1:0);
        if(move==0)return false;
        s.Value+=move*s.Step;return true;
    }
}
