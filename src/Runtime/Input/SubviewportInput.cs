using Godot;

namespace NetDot2D.Runtime;

internal sealed partial class PlayerHost
{
    private SubViewport? _inputSubview;
    private (SubViewportContainer Container,SubViewport Viewport)? _subPointer;
    private SubViewportContainer? _hoverSubviewContainer;
    private MouseButtonMask _subPointerButtons;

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
            !container.IsVisibleInTree()||!container.CanProcess()||
            container.GetMouseFilterWithOverride()==Control.MouseFilterEnum.Ignore||
            container.ChildViewport is not {GuiDisableInput:false} child||child.GetTree()!=_tree||
            (!_tree!.AllowsModalInput(container)&&_tree.ActivePopup?.GetViewport()!=child)||
            container.Size.X<=0||container.Size.Y<=0)return false;
        var scale=container.Stretch?new Vector2(child.Size.X/container.Size.X,child.Size.Y/container.Size.Y):Vector2.One;
        map=new Transform2D(new(scale.X,0),new(0,scale.Y),default)*container.GetGlobalTransformWithCanvas().AffineInverse();
        viewport=child;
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
        if(_inputSubview is not null||_viewportNodes.Length==0&&_subPointer is null)return false;
        var captured=_subPointer?.Viewport??_mouseFocus?.GetViewport() as SubViewport??_tree?.ActivePopup?.GetViewport() as SubViewport;
        var hit=captured is null&&_mouseFocus is null?HitMouse(input.Position):null;
        var container=_subPointer?.Container??captured?.Parent as SubViewportContainer??hit as SubViewportContainer;
        if(input is InputEventMouseButton {ButtonIndex:MouseButton.Left,Pressed:true}&&
            _focus.Focused is SubViewportContainer focused&&focused!=container)
            _focus.Clear(focused);

        if(!TrySubview(container,out var viewport,out var map)||captured is not null&&viewport!=captured)
        {
            if(captured is null)return false;
            _mouseFocus=null;_mouseFocusButtons=0;
            EndLeft(default,false);
            _subPointer=null;_subPointerButtons=0;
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
        viewport.MousePosition=input.GlobalPosition=input.Position;
        viewport.BeginInput();
        if(TrySwitchMenu(input)){viewport.SetInputAsHandled();return;}
        DispatchNodeInput(input,InputWork.Raw);
        if(!viewport.IsInputHandled())DispatchGuiMouse(input);
        else if(input is InputEventMouseButton {Pressed:false} released)CancelMouseRelease(released,input.Position);
        if(!viewport.IsInputHandled())DispatchNodeInput(input,InputWork.Unhandled);
    }
}
