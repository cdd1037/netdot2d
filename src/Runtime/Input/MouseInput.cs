using Godot;

namespace NetDot2D.Runtime;

internal sealed unsafe partial class PlayerHost
{
    private Control? _mouseFocus;
    private MouseButtonMask _mouseFocusButtons;

    private void Pointer(bool down,float x,float y)=>MouseButtonEvent(MouseButton.Left,down,new(x,y),0);
    private void MouseWheel(MouseButton button,Vector2 point,int mods,float factor)
    {
        MouseButtonEvent(button,true,point,mods,factor);
        MouseButtonEvent(button,false,point,mods,factor);
    }
    private void MouseButtonEvent(MouseButton button,bool down,Vector2 point,int mods,double factor=1,bool doubleClick=false)
    {
        if(down&&button==MouseButton.Left&&ActiveTextEdit() is {HasPreedit:true} edit)
        {
            Gpu.s2_text_reset(_gpu);
            edit.SetPreedit("",0,0);
        }
        _input.Mouse((int)button,down);
        DispatchMouse(new InputEventMouseButton {ButtonIndex=button,Pressed=down,DoubleClick=down&&doubleClick,Factor=factor},point,mods);
    }
    private void MouseMotion(Vector2 point,Vector2 pixels,int mods)=>
        DispatchMouse(new InputEventMouseMotion {Relative=new(pixels.X/_surface.ScaleX,pixels.Y/_surface.ScaleY),ScreenRelative=pixels},point,mods);

    private void ResetPointer()
    {
        FinishGuiDrag();
        ClearHover();
        var held=_input.MouseMask;
        var capturedViewport=_subPointer?.Viewport;
        _input.Reset();
        _mouseFocus=null;_mouseFocusButtons=0;_subPointer=null;_subPointerButtons=0;
        EndLeft(default,false);
        _keyArmed?.EmitUp(false);_keyArmed=null;
        // Give global gesture listeners a release even when the backend loses its mouse grab.
        foreach(var button in new[]{MouseButton.Left,MouseButton.Right,MouseButton.Middle,MouseButton.Xbutton1,MouseButton.Xbutton2})
            if((held&InputEventMouse.MaskFor(button))!=0)
            {
                if(capturedViewport?.GetTree()==_tree&&capturedViewport is {} sub)
                    InSubview(sub,()=>DispatchMouse(new InputEventMouseButton {ButtonIndex=button},sub.MousePosition,0,globalOnly:true));
                DispatchMouse(new InputEventMouseButton {ButtonIndex=button},InputViewport.MousePosition,0,globalOnly:true);
            }
    }
    private void SyncInputLayout()
    {
        RefreshTree();
        if(_layoutRevision==Control.LayoutRevision)return;
        Layout2D.Arrange(_tree!.Root,_tree.ViewportSize);
        _layoutRevision=Control.LayoutRevision;
    }
    private void PushWindowInput(Window window,InputEvent input,bool inLocalCoords)
    {
        if(_tree is not {} tree||window.GetTree()!=tree||!window.Visible)return;
        if(!tree.AllowsModalInput(window)&&tree.ActivePopup?.Anchor?.GetWindow()!=window)return;
        var owner=window.UsesNativeSurface?window:window.Parent?.NativeWindowOwner()??tree.Root;
        var child=_childWindows.GetValueOrDefault(owner);
        if(owner!=tree.Root&&child is not {Shown:true})return;
        using var surface=new SurfaceScope(this,child?.Handle??_rootGpu,child?.Surface??_rootSurface,child?.Pixels??_rootPixels,child,null);
        var previousViewport=_inputSubview;
        _inputSubview=null;
        try
        {
            if(input is InputEventMouse mouse)
            {
                var inCanvas=inLocalCoords||window!=owner?mouse:mouse.LocalTo(owner.GetStretchTransform().AffineInverse());
                var point=window==owner?inCanvas.Position:inCanvas.Position+window.Position;
                if(window!=owner&&tree.EmbeddedAt(point)!=window)return;
                if(_pointerChild!=child){ClearHover();_pointerChild=child;}
                DispatchMouse(ReferenceEquals(inCanvas,mouse)?mouse.LocalTo(Vector2.Zero):inCanvas,point,0,injected:true);
            }
            else if(input is InputEventKey key)DispatchKeyToViewport(key);
            else throw new NotSupportedException($"Window.PushInput does not handle {input.GetType().Name}");
        }
        finally{_inputSubview=previousViewport;}
    }
    private void DispatchMouse(InputEventMouse @event,Vector2 point,int mods,bool globalOnly=false,bool injected=false)
    {
        SyncInputLayout();
        var view=InputViewport;
        view.MousePosition=@event.Position=@event.GlobalPosition=point;
        if(!globalOnly)TrackHover(_windowPixels.ToPoints(_surface.Transform*point));
        if(!injected)
        {
            if(view is Window window)@event.WindowId=window.GetWindowId();
            @event.ButtonMask=_input.MouseMask;
            @event.ShiftPressed=(mods&1)!=0;@event.CtrlPressed=(mods&2)!=0;
            @event.AltPressed=(mods&4)!=0;@event.MetaPressed=(mods&8)!=0;
        }
        view.BeginInput();
        if(!globalOnly&&TrySwitchMenu(@event)){view.SetInputAsHandled();return;}
        if(!globalOnly&&view==_tree?.Root&&@event is InputEventMouseButton {Pressed:true}&&
            _tree.CloseEmbeddedPopupOutside(point))
        {view.SetInputAsHandled();return;}
        if(!globalOnly)DispatchWindowInput(view,@event);
        DispatchNodeInput(@event,InputPhase.Raw);
        if(globalOnly||_activeChild is null&&GuiDragInput(@event,view.IsInputHandled()))return;
        if(!view.IsInputHandled())
        {
            SyncInputLayout();
            if(!ForwardSubviewMouse(@event))DispatchGuiMouse(@event);
            else view.SetInputAsHandled();
        }
        else if(@event is InputEventMouseButton {Pressed:false} button)
        {
            // An early listener may eat a release, but never leave a GUI drag armed.
            CancelMouseRelease(button,point);
            ReleaseSubviewPointer(button.ButtonIndex);
        }
        if(!view.IsInputHandled())
        {
            RefreshTree();
            DispatchNodeInput(@event,InputPhase.Unhandled);
        }
    }
    private void DispatchWindowInput(Viewport view,InputEvent input)
    {
        if(view is not Window physical||_tree is not {} tree)return;
        var target=physical==tree.Root?(input is InputEventMouse mouse?(tree.ResizingEmbeddedWindow??tree.EmbeddedAt(mouse.Position)):tree.FocusedEmbeddedWindow)??physical:physical;
        if(!tree.AllowsModalInput(target))return;
        if(target==physical){target.DispatchWindowInput(input);return;}
        target.BeginInput();
        var local=input is InputEventMouse pointer?
            pointer.LocalTo(new Transform2D(0,-(Vector2)target.Position)):input;
        if(local is InputEventMouse localMouse)target.MousePosition=localMouse.Position;
        target.DispatchWindowInput(local);
        if(target.IsInputHandled())physical.SetInputAsHandled();
    }
    private void CancelMouseRelease(InputEventMouseButton button,Vector2 point)
    {
        ReleaseMouseFocus(button.ButtonIndex);
        if(button.ButtonIndex==MouseButton.Left)EndLeft(point,false);
    }
    private enum InputPhase { Raw,Shortcut,UnhandledKey,Unhandled }
    private void DispatchNodeInput(InputEvent @event,InputPhase phase)
    {
        var nodes=_nodes;var view=InputViewport;
        for(int i=nodes.Length-1;i>=0&&!view.IsInputHandled();i--)
        {
            var node=nodes[i];
            if(node.GetTree()!=_tree||!node.CanProcess()||!InCurrentSurface(node))continue;
            if(!_tree!.AllowsModalInput(node))continue;
            switch(phase)
            {
                case InputPhase.Raw when node.IsProcessingInput():node._Input(@event);break;
                case InputPhase.Shortcut when node.IsProcessingShortcutInput():node._ShortcutInput(@event);break;
                case InputPhase.UnhandledKey when node.IsProcessingUnhandledKeyInput():node._UnhandledKeyInput(@event);break;
                case InputPhase.Unhandled when node.IsProcessingUnhandledInput():node._UnhandledInput(@event);break;
            }
        }
    }
    private bool TrySwitchMenu(InputEventMouse input)
    {
        bool click=input is InputEventMouseButton {ButtonIndex:MouseButton.Left,Pressed:true};
        if(!click&&input is not InputEventMouseMotion)return false;
        if(_tree?.ActivePopup is not {Anchor:MenuButton {SwitchOnHover:true} active} popup||
           popup.GetViewport()!=InputViewport||popup.GetGlobalRect().HasPoint(input.Position))return false;
        // Only same-group menu titles may be picked outside the popup; ordinary input stays modal.
        return HitMouse(input.Position,active) is MenuButton next&&next.CanSwitchFrom(active)&&
            next.OpenPopup(mouse:true,openingPress:click||(input.ButtonMask&MouseButtonMask.Left)!=0);
    }
    private Control? HitMouse(Vector2 point,MenuButton? openMenu=null)
    {
        if(!InputViewport.GetVisibleRect().HasPoint(point))return null;
        // Godot GUI picking is tree order, independent of the canvas item's render Z.
        Control? best=null;int layer=int.MinValue;
        for(int i=_nodes.Length-1;i>=0;i--)
            if(_nodes[i] is Control c&&InCurrentSurface(c)&&c.GetMouseFilterWithOverride()!=Control.MouseFilterEnum.Ignore&&c.IsVisibleInTree()&&
                c.HasVisiblePoint(point.X,point.Y)&&Layer(c)>layer&&!IsTooltipBranch(c)&&
                (_tree!.AllowsModalInput(c)||openMenu is not null&&c is MenuButton candidate&&candidate.CanSwitchFrom(openMenu)))
            {best=c;layer=Layer(c);}
        return best;
    }
    private Control? ReleaseMouseFocus(MouseButton button)
    {
        var focus=_mouseFocus;
        _mouseFocusButtons&=~InputEventMouse.MaskFor(button);
        if(_mouseFocusButtons==0)_mouseFocus=null;
        return focus;
    }
    private void DispatchGuiMouse(InputEventMouse @event)
    {
        var view=InputViewport;var point=@event.Position;
        if(_mouseFocus is {} focus&&(focus.GetTree()!=_tree||!focus.IsVisibleInTree()||focus.GetMouseFilterWithOverride()==Control.MouseFilterEnum.Ignore))
        {_mouseFocus=null;_mouseFocusButtons=0;EndLeft(point,false);}
        Control? target=_mouseFocus;
        bool wheel=false,intercepted=false;
        if(@event is InputEventMouseButton button)
        {
            wheel=button.ButtonIndex is >=MouseButton.WheelUp and <=MouseButton.WheelRight;
            if(button.Pressed)
            {
                target??=HitMouse(point);
                if(button.ButtonIndex==MouseButton.Left&&_inputSubview is null)
                {
                    if(target?.GetWindow() is {ManagedEmbedded:true} window)window.Raise();
                    else if(_activeChild is null)_tree!.FocusEmbedded(null);
                }
                if(target is not null)
                {
                    _mouseFocus=target;_mouseFocusButtons|=InputEventMouse.MaskFor(button.ButtonIndex);
                    if(button.ButtonIndex==MouseButton.Left)
                    {
                        if(_inputSubview is null)_dragPress=new(target,point);
                        for(var p=target;p is not null;p=p.Parent as Control)
                        {
                            if(p.GetMouseFilterWithOverride()==Control.MouseFilterEnum.Ignore)continue;
                            if(p.CanTakeGuiFocus){_focus.Set(p,allowDisabled:true,hideFocus:true);break;}
                            if(p.GetMouseFilterWithOverride()==Control.MouseFilterEnum.Stop)break;
                        }
                    }
                }
                else if(button.ButtonIndex==MouseButton.Left)_focus.SetFocusHidden(true);
            }
            else target=ReleaseMouseFocus(button.ButtonIndex);
        }
        else target??=HitMouse(point);

        if(target?.CanProcess()==true)
            for(var c=target;c is not null;c=c.Parent as Control)
            {
                if(c.GetMouseFilterWithOverride()==Control.MouseFilterEnum.Ignore)continue;
                c.ReceiveGuiInput(@event.LocalTo(c.GetGlobalTransformWithCanvas().AffineInverse()));
                if(c.GetTree()!=_tree||view.IsInputHandled()){intercepted=true;break;}
                bool handled=@event switch
                {
                    InputEventMouseButton {ButtonIndex:MouseButton.Left,Pressed:true}=>BeginLeft(c,point),
                    InputEventMouseButton {Pressed:true} scroll when wheel=>Wheel(c,scroll),
                    _=>false
                };
                if(handled||c.GetMouseFilterWithOverride()==Control.MouseFilterEnum.Stop&&(!wheel||!c.MouseForcePassScrollEvents))
                {view.SetInputAsHandled();break;}
            }

        if(@event is InputEventMouseButton {ButtonIndex:MouseButton.Left,Pressed:false})
        {
            if(EndLeft(point,!intercepted))view.SetInputAsHandled();
        }
        else if(!intercepted&&@event is InputEventMouseMotion)
        {
            if(_drag is {Editable:true} active&&active.IsVisibleInTree()&&active.CanProcess()){var at=active.CanvasToLocal(point)+active.GlobalPosition;active.MoveDrag(at.X,at.Y);}
            MoveScrollBar(point.X,point.Y);
        }
    }
}
