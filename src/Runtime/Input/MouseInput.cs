using Godot;

namespace NetDot2D.Runtime;

internal sealed unsafe partial class PlayerHost
{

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
        _subPointer=null;_subPointerButtons=0;_canceledPointers.Clear();
        if(capturedViewport is not null)InSubview(capturedViewport,CancelGuiGesture);
        CancelGuiGesture();
        // Give global gesture listeners a release even when the backend loses its mouse grab.
        foreach(var button in new[]{MouseButton.Left,MouseButton.Right,MouseButton.Middle,MouseButton.Xbutton1,MouseButton.Xbutton2})
            if((held&InputEventMouse.MaskFor(button))!=0)
            {
                if(capturedViewport?.GetTree()==_tree&&capturedViewport is {} sub)
                    InSubview(sub,()=>DispatchMouse(new InputEventMouseButton {ButtonIndex=button},sub.MousePosition,0,globalOnly:true));
                DispatchMouse(new InputEventMouseButton {ButtonIndex=button},InputViewport.MousePosition,0,globalOnly:true);
            }
    }
    private void PushGlobalInput(InputEvent input)
    {
        if(_tree is not {} tree)return;
        static int Modifiers(InputEventWithModifiers e)=>(e.ShiftPressed?1:0)|(e.CtrlPressed?2:0)|(e.AltPressed?4:0)|(e.MetaPressed?8:0);
        if(input is InputEventKey key)
        {
            using var surface=new SurfaceScope(this,_rootGpu,_rootSurface,_rootPixels,null,null);
            var previous=_inputSubview;
            _inputSubview=null;
            try{DispatchKey((int)key.Keycode,(int)key.PhysicalKeycode,Modifiers(key)|(key.Echo?16:0),key.Unicode,key.Pressed);}
            finally{_inputSubview=previous;}
        }
        else if(input is InputEventMouse pointer)
        {
            _input.SetModifiers(Modifiers(pointer));
            if(pointer is InputEventMouseButton b)_input.Mouse((int)b.ButtonIndex,b.Pressed);
            var copy=pointer.LocalTo(Vector2.Zero);
            copy.ButtonMask=_input.MouseMask;
            PushWindowInput(tree.Root,copy,true);
        }
        else throw new NotSupportedException($"Input.ParseInputEvent does not handle {input.GetType().Name}");
    }

    private void PushViewportInput(Viewport viewport,InputEvent input,bool inLocalCoords)
    {
        if(viewport is Window window){PushWindowInput(window,input,inLocalCoords);return;}
        if(viewport is not SubViewport {GuiDisableInput:false} sub||_tree is not {} tree||sub.Tree!=tree||
            !sub.IsDialogBranchVisible()||!sub.IsWindowGuiInputEnabled()||!tree.AllowsModalInput(sub)||sub.Parent?.GetViewport() is SubViewport)return;
        var owner=sub.NativeWindowOwner()??tree.Root;
        var child=_childWindows.GetValueOrDefault(owner);
        if(owner!=tree.Root&&child is not {Shown:true})return;
        using var surface=new SurfaceScope(this,child?.Handle??_rootGpu,child?.Surface??_rootSurface,child?.Pixels??_rootPixels,child,null);
        SyncInputLayout();
        InSubview(sub,()=>
        {
            if(input is InputEventKey key){DispatchKeyToViewport(key);return;}
            if(input is not InputEventMouse mouse)
                throw new NotSupportedException($"Viewport.PushInput does not handle {input.GetType().Name}");
            var point=mouse.LocalTo(Vector2.Zero);
            if(!inLocalCoords&&sub.Parent is SubViewportContainer container)
            {
                // Map the containing canvas to the displayed viewport, as for normal input forwarding.
                if(!TryMapSubview(container,sub,out var map))return;
                point=point.LocalTo(map);
            }
            DispatchSubviewMouse(sub,point);
        });
    }
    private void PushWindowInput(Window window,InputEvent input,bool inLocalCoords)
    {
        if(_tree is not {} tree||window.GetTree()!=tree||window.GuiDisableInput||!window.IsWindowGuiInputEnabled()||!window.Visible||!window.IsDialogBranchVisible())return;
        if(tree.IsNativeModalBlocked(window))return;
        var owner=window.UsesNativeSurface?window:window.Parent?.NativeWindowOwner()??tree.Root;
        // A surface's own input still needs to reach its embedded modal. The
        // dispatch below filters recipients; only a direct embedded-window
        // injection needs to be rejected at this boundary.
        if(window!=owner&&!tree.AllowsModalInput(window)&&tree.ActivePopup?.Anchor?.GetWindow()!=window)return;
        var child=_childWindows.GetValueOrDefault(owner);
        if(owner!=tree.Root&&child is not {Shown:true})return;
        using var surface=new SurfaceScope(this,child?.Handle??_rootGpu,child?.Surface??_rootSurface,child?.Pixels??_rootPixels,child,null);
        var previousViewport=_inputSubview;
        _inputSubview=null;
        try
        {
            if(input is InputEventMouse mouse)
            {
                var inCanvas=inLocalCoords||window!=owner?mouse:mouse.LocalTo(owner.StretchTransform.AffineInverse());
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
        if(view.GuiDisableInput)return;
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
        DispatchNodeInput(@event,InputWork.Raw);
        if(view.GuiDisableInput)return;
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
            if(_subPointer is {} capture&&capture.Container.GetViewport()==view)
            {
                InSubview(capture.Viewport,()=>CancelMouseRelease(button,capture.Viewport.MousePosition));
                ReleaseSubviewPointer(button.ButtonIndex);
            }
            else CancelMouseRelease(button,point);
            TakeCanceledForwardedRelease(button.ButtonIndex);
        }
        if(!view.IsInputHandled())
        {
            RefreshTree();
            DispatchNodeInput(@event,InputWork.Unhandled);
        }
    }
    private void DispatchWindowInput(Viewport view,InputEvent input)
    {
        if(view is not Window physical||_tree is not {} tree)return;
        var target=physical==tree.Root?(input is InputEventMouse mouse?(tree.ResizingEmbeddedWindow??tree.EmbeddedAt(mouse.Position)):tree.FocusedEmbeddedWindow)??physical:physical;
        if(!target.IsWindowGuiInputEnabled()||!target.IsDialogBranchVisible()||!tree.AllowsModalInput(target))return;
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
        if(Gesture.MouseFocus is {} owner&&owner.GetViewport()!=InputViewport)return;
        var target=ReleaseMouseFocus(button.ButtonIndex);
        if(button.ButtonIndex==MouseButton.Left)
        {
            EndLeft(point,false);
            CancelControlPointerGesture(target);
        }
    }
    private void DispatchNodeInput(InputEvent @event,InputWork phase)
    {
        var view=InputViewport;var tree=_tree!;
        foreach(var member in tree.InputUpdates.Snapshot(phase))
        {
            if(view.GuiDisableInput||view.IsInputHandled())break;
            var node=member.Node;
            if((member.Work&phase)==0||node.Tree!=tree||!node.CanProcess()||!node.IsDialogBranchVisible()||!node.IsWindowGuiInputEnabled()||!InCurrentSurface(node)||
                !tree.AllowsModalInput(node))continue;
            switch(phase)
            {
                case InputWork.Raw:node._Input(@event);break;
                case InputWork.Shortcut:node._ShortcutInput(@event);break;
                case InputWork.UnhandledKey:node._UnhandledKeyInput(@event);break;
                case InputWork.Unhandled:node._UnhandledInput(@event);break;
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
        var controls=_focus.Controls;
        for(int i=controls.Count-1;i>=0;i--)
        {
            var c=controls[i];
            if(InCurrentSurface(c)&&!_tree!.IsNativeModalBlocked(c)&&c.GetMouseFilterWithOverride()!=Control.MouseFilterEnum.Ignore&&c.IsVisibleInTree()&&c.IsWindowGuiInputEnabled()&&
                c.HasVisiblePoint(point.X,point.Y)&&!IsTooltipBranch(c)&&
                (_tree!.AllowsModalInput(c)||openMenu is not null&&c is MenuButton candidate&&candidate.CanSwitchFrom(openMenu)))
            {
                int candidateLayer = CanvasOrder.LayerOf(c);
                if (best is null || candidateLayer > layer)
                {
                    best = c;
                    layer = candidateLayer;
                }
            }
        }
        return best;
    }
    private Control? ReleaseMouseFocus(MouseButton button)
    {
        var focus=Gesture.MouseFocus;
        var mask=InputEventMouse.MaskFor(button);
        if((Gesture.Buttons&mask)==0)return null;
        Gesture.Buttons&=~mask;
        if(Gesture.Buttons==0)Gesture.MouseFocus=null;
        return focus;
    }
    private void DispatchGuiMouse(InputEventMouse @event)
    {
        var view=InputViewport;var point=@event.Position;
        if(Gesture.MouseFocus is {} focus)
        {
            if(focus.GetViewport()!=view)return;
            if(focus.GetTree()!=_tree||!focus.IsVisibleInTree()||_tree!.IsNativeModalBlocked(focus)||
                focus.GetMouseFilterWithOverride()==Control.MouseFilterEnum.Ignore)
            {
                CancelPointerGesture(Gesture);
                if(@event is InputEventMouseButton {Pressed:false})return;
            }
        }
        Control? target=Gesture.MouseFocus;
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
                    if(!wheel){Gesture.MouseFocus=target;Gesture.Buttons|=InputEventMouse.MaskFor(button.ButtonIndex);}
                    if(button.ButtonIndex==MouseButton.Left)
                    {
                        if(_inputSubview is null&&_activeChild is null)_dragPress=new(target,point);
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

        bool leftDown=@event is InputEventMouseButton {ButtonIndex:MouseButton.Left,Pressed:true};
        if(target?.CanProcess()==true&&(!leftDown||Gesture.MouseFocus==target))
            for(var c=target;c is not null;c=c.Parent as Control)
            {
                if(c.GetMouseFilterWithOverride()==Control.MouseFilterEnum.Ignore)continue;
                c.ReceiveGuiInput(@event.LocalTo(c.GetGlobalTransformWithCanvas().AffineInverse()));
                if(c.GetTree()!=_tree||view.GuiDisableInput||view.IsInputHandled()||
                    !c.IsVisibleInTree()||!c.IsWindowGuiInputEnabled()||leftDown&&Gesture.MouseFocus!=target)
                {intercepted=true;break;}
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
            bool activate=!intercepted&&target?.CanProcess()!=false;
            if(EndLeft(point,activate))view.SetInputAsHandled();
            if(!activate)CancelControlPointerGesture(target);
        }
        else if(!intercepted&&@event is InputEventMouseMotion)
        {
            if(Gesture.Slider is {Editable:true} active&&active.IsVisibleInTree()&&active.CanProcess())active.MoveDrag(point.X,point.Y);
            Gesture.ClearEdit?.UpdateClearPress(point);
            MoveScrollBar(point);
        }
    }
}
