using Godot;

namespace Slim2D.Runner;

internal sealed unsafe partial class PlayerHost
{
    private (Control Target,Vector2 Position)? _dragPress;
    private Control? _guiDragSource;
    private CanvasLayer? _dragLayer;
    private Control? _dragPreview;

    private bool GuiDragInput(InputEventMouse input,bool rawHandled)
    {
        var view=_tree!.Root;var point=input.Position;
        if(view.GuiIsDragging())
        {
            if(rawHandled&&input is not InputEventMouseButton {Pressed:false,ButtonIndex:MouseButton.Left})return true;
            if(input is InputEventMouseButton {Pressed:false,ButtonIndex:MouseButton.Left})
            {
                try
                {
                    if(!rawHandled&&DragSourceIsAvailable()&&DropTarget(point) is {} target)
                        target._DropData(point-target.GlobalPosition,view.GuiGetDragData());
                }
                finally{FinishGuiDrag();}
            }
            else if(input is InputEventMouseMotion)
            {
                if(!DragSourceIsAvailable()||(input.ButtonMask&MouseButtonMask.Left)==0){FinishGuiDrag();return true;}
                MoveDragPreview(point);DropTarget(point);
            }
            view.SetInputAsHandled();return true;
        }
        if(input is InputEventMouseButton {Pressed:false,ButtonIndex:MouseButton.Left})
        {_dragPress=null;return false;}
        if(rawHandled||input is not InputEventMouseMotion||_dragPress is not {} press||
            (input.ButtonMask&MouseButtonMask.Left)==0)return false;
        var delta=point-press.Position;
        if(delta.X*delta.X+delta.Y*delta.Y<=100)return false;
        _dragPress=null;
        if(press.Target is ScrollBar||press.Target.GetTree()!=_tree||!press.Target.IsVisibleInTree())return false;
        for(var candidate=press.Target;candidate is not null;candidate=candidate.Parent as Control)
        {
            if(!candidate.CanProcess()||candidate.GetMouseFilterWithOverride()==Control.MouseFilterEnum.Ignore)continue;
            if(view.BeginGuiDrag(candidate,press.Position-candidate.GlobalPosition,out var preview))
            {
                if(candidate.GetTree()!=_tree){preview?.Free();FinishGuiDrag();return true;}
                _guiDragSource=candidate;
                _mouseFocus=null;_mouseFocusButtons=0;
                EndLeft(point,false);
                if(preview is not null)
                {
                    _dragPreview=preview;
                    preview.MouseBehaviorRecursive=Control.MouseBehaviorRecursiveEnum.Disabled;
                    if(preview is Label&&preview.FindThemeFont() is {} font)
                        preview.AddThemeFontOverride("font",font);
                    _dragLayer=new CanvasLayer {Layer=int.MaxValue};
                    _dragLayer.AddChild(preview);view.AddChild(_dragLayer);
                    MoveDragPreview(point);
                }
                DropTarget(point);
                view.SetInputAsHandled();return true;
            }
            if(candidate.GetMouseFilterWithOverride()==Control.MouseFilterEnum.Stop)break;
        }
        return false;
    }
    private bool DragSourceIsAvailable()=>_guiDragSource is {} source&&source.GetTree()==_tree&&source.IsVisibleInTree()&&source.CanProcess();
    private Control? DropTarget(Vector2 point)
    {
        SyncInputLayout();
        var data=_tree!.Root.GuiGetDragData();
        for(var current=HitMouse(point);current is not null;current=current.Parent as Control)
        {
            var filter=current.GetMouseFilterWithOverride();
            if(filter!=Control.MouseFilterEnum.Ignore&&current.CanProcess()&&current._CanDropData(point-current.GlobalPosition,data))
                return current.GetTree()==_tree?current:null;
            if(filter==Control.MouseFilterEnum.Stop)break;
        }
        return null;
    }
    private void MoveDragPreview(Vector2 point)
    {
        if(_dragPreview is not null)_dragPreview.Position=point+new Vector2(12,12);
    }
    private void FinishGuiDrag()
    {
        _tree?.Root.EndGuiDrag();_dragPress=null;_guiDragSource=null;_dragPreview=null;
        var old=_dragLayer;_dragLayer=null;old?.Free();
    }
}
