using Godot;

namespace NetDot2D.Runtime;

internal sealed partial class PlayerHost
{
    private SubViewport? _inputSubview;
    private (SubViewportContainer Container,SubViewport Viewport)? _subPointer;
    private SubViewportContainer? _hoverSubviewContainer;
    private MouseButtonMask _subPointerButtons;
    private sealed class CanceledPointerSequence {internal MouseButtonMask Buttons;}
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Window,CanceledPointerSequence> _canceledPointers=new();

    private void SuppressForwardedRelease(Viewport? physical,MouseButtonMask buttons)
    {
        if(physical is Window window&&buttons!=0)_canceledPointers.GetValue(window,static _=>new()).Buttons|=buttons;
    }

    private bool TakeCanceledForwardedRelease(MouseButton button)
    {
        if(InputViewport is not Window window||!_canceledPointers.TryGetValue(window,out var canceled))return false;
        var mask=InputEventMouse.MaskFor(button);
        bool found=(canceled.Buttons&mask)!=0;
        canceled.Buttons&=~mask;
        return found;
    }

    private void DropForwardedPointer(MouseButton ignore=MouseButton.None)
    {
        SuppressForwardedRelease(_subPointer?.Container.GetViewport(),_subPointerButtons&~InputEventMouse.MaskFor(ignore));
        _subPointer=null;_subPointerButtons=0;
    }

    private void InSubview(SubViewport viewport,Action dispatch)
    {
        var old=_inputSubview;_inputSubview=viewport;
        try{dispatch();}
        finally{_inputSubview=old;}
    }

    private bool TrySubview(SubViewportContainer? container,out SubViewport viewport,out Transform2D map)
    {
        viewport=null!;map=Transform2D.Identity;
        if(container is null||container.GetTree()!=_tree||container.GetViewport()!=InputViewport||
            !container.IsVisibleInTree()||!container.IsWindowGuiInputEnabled()||!container.CanProcess()||
            container.GetMouseFilterWithOverride()==Control.MouseFilterEnum.Ignore||
            container.ChildViewport is not {GuiDisableInput:false} child||child.GetTree()!=_tree||
            _tree!.IsNativeModalBlocked(container)||
            (!_tree.AllowsModalInput(container)&&_tree.ActivePopup?.GetViewport()!=child)||
            !TryMapSubview(container,child,out map))return false;
        viewport=child;
        return true;
    }

    private static bool TryMapSubview(SubViewportContainer container,SubViewport child,out Transform2D map)
    {
        map=default;
        if(container.Size.X<=0||container.Size.Y<=0)return false;
        var transform=container.GetGlobalTransformWithCanvas();
        float determinant=transform.Determinant();
        if(!float.IsFinite(determinant)||determinant==0)return false;
        var scale=container.Stretch?new Vector2(child.Size.X/container.Size.X,child.Size.Y/container.Size.Y):Vector2.One;
        map=new Transform2D(new(scale.X,0),new(0,scale.Y),default)*transform.AffineInverse();
        return true;
    }

    private SubViewportContainer? FocusedSubviewContainer()=>
        _inputSubview is null&&_focus.Focused is SubViewportContainer container&&TrySubview(container,out _,out _)?container:null;

    private Control? FocusedInputControl()=>
        FocusedSubviewContainer() is {} container?container.ChildViewport!.InputFocus.Focused:_focus.Focused;

    private Control? HoveredIn(Viewport viewport)=>
        _hoverSubviewContainer is {} container&&container.GetViewport()==viewport&&container.IsVisibleInTree()?container:
        _hovered.LastOrDefault(c=>c.GetViewport()==viewport&&c.IsInsideTree()&&c.IsVisibleInTree());

    private void ReleaseSubviewPointer(MouseButton button)
    {
        _subPointerButtons&=~InputEventMouse.MaskFor(button);
        if(_subPointerButtons==0)_subPointer=null;
    }

    private bool ForwardSubviewMouse(InputEventMouse input)
    {
        if(_inputSubview is not null)return false;
        if(input is InputEventMouseButton physical&&TakeCanceledForwardedRelease(physical.ButtonIndex)&&!physical.Pressed)
            return true;
        if(_sceneIndex.Viewports.Length==0&&_subPointer is null)return false;
        if(_subPointer is {} active&&active.Container.GetViewport()!=InputViewport)return false;
        var popupView=_tree?.ActivePopup?.GetViewport() as SubViewport;
        var captured=_subPointer?.Viewport??
            (popupView?.Parent is SubViewportContainer popupContainer&&popupContainer.GetViewport()==InputViewport?popupView:null);
        var hit=captured is null&&Gesture.MouseFocus is null?HitMouse(input.Position):null;
        var container=_subPointer?.Container??captured?.Parent as SubViewportContainer??hit as SubViewportContainer;
        if(input is InputEventMouseButton {ButtonIndex:MouseButton.Left,Pressed:true}&&
            _focus.Focused is SubViewportContainer focused&&focused!=container)
            _focus.Clear(focused);

        if(!TrySubview(container,out var viewport,out var map)||captured is not null&&viewport!=captured)
        {
            if(captured is null)return false;
            DropForwardedPointer(input is InputEventMouseButton {Pressed:false} release?release.ButtonIndex:MouseButton.None);
            InSubview(captured,CancelGuiGesture);
            return true; // Do not send the end of a canceled gesture to a different view.
        }

        var mapped=input.LocalTo(map);
        mapped.GlobalPosition=mapped.Position;
        if(captured is null&&!viewport.GetVisibleRect().HasPoint(mapped.Position))return false;
        if(input is InputEventMouseButton button)
        {
            if(button.Pressed&&button.ButtonIndex is MouseButton.Left or MouseButton.Right or MouseButton.Middle or MouseButton.Xbutton1 or MouseButton.Xbutton2)
            {
                _subPointer=(container!,viewport);
                _subPointerButtons|=InputEventMouse.MaskFor(button.ButtonIndex);
                if(button.ButtonIndex==MouseButton.Left)
                {
                    if(container!.GetWindow() is {ManagedEmbedded:true} window)window.Raise();
                    else if(_activeChild is null)_tree!.FocusEmbedded(null);
                    _focus.Set(container,hideFocus:true);
                }
            }
            else if(!button.Pressed)ReleaseSubviewPointer(button.ButtonIndex);
        }
        InSubview(viewport,()=>DispatchSubviewMouse(viewport,mapped));
        return true;
    }

    private void DispatchSubviewMouse(SubViewport viewport,InputEventMouse input)
    {
        if(viewport.GuiDisableInput)return;
        viewport.MousePosition=input.GlobalPosition=input.Position;
        viewport.BeginInput();
        if(TrySwitchMenu(input)){viewport.SetInputAsHandled();return;}
        DispatchNodeInput(input,InputWork.Raw);
        if(viewport.GuiDisableInput)return;
        if(!viewport.IsInputHandled())DispatchGuiMouse(input);
        else if(input is InputEventMouseButton {Pressed:false} released)CancelMouseRelease(released,input.Position);
        if(!viewport.IsInputHandled())DispatchNodeInput(input,InputWork.Unhandled);
    }
}
