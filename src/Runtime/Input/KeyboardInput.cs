using Godot;

namespace NetDot2D.Runtime;

internal sealed unsafe partial class PlayerHost
{
    private readonly HashSet<(int Logical,int Physical)> _pressedKeys=[],_imeKeys=[];
    private void ResetDevices()
    {
        var sub=FocusedSubviewContainer()?.ChildViewport;
        ResetPointer();
        if(sub is not null)InSubview(sub,CancelGuiGesture);
        foreach(var (key,physical) in _pressedKeys)
        {
            var release=new InputEventKey {Keycode=(Godot.Key)key,PhysicalKeycode=(Godot.Key)physical};
            if(sub is not null)InSubview(sub,()=>DispatchRawRelease(release));
            DispatchRawRelease(release);
        }
        _pressedKeys.Clear();_imeKeys.Clear();
    }
    private void DispatchRawRelease(InputEventKey release)
    {
        InputViewport.BeginInput();
        DispatchNodeInput(release,InputWork.Raw);
    }
    private void DispatchKey(int key,int physical,int flags,uint unicode,bool down)
    {
        var identity=(key,physical);
        _input.SetModifiers(flags);
        if(down&&(_imeKeys.Contains(identity)||ActiveTextEdit() is {HasPreedit:true}&&!_pressedKeys.Contains(identity)))
        {_imeKeys.Add(identity);return;}
        if(!down&&_imeKeys.RemoveWhere(k=>physical!=0?k.Physical==physical:k.Logical==key)>0)return;
        bool echo=(flags&16)!=0;
        if(down)_pressedKeys.Add((key,physical));else
            _pressedKeys.RemoveWhere(k=>physical!=0?k.Physical==physical:k.Logical==key);
        _input.Key(key,physical,down);
        var @event=new InputEventKey
        {
            Keycode=(Godot.Key)key,PhysicalKeycode=(Godot.Key)physical,Pressed=down,Echo=echo,Unicode=unicode,
            ShiftPressed=(flags&1)!=0,CtrlPressed=(flags&2)!=0,AltPressed=(flags&4)!=0,MetaPressed=(flags&8)!=0
        };
        SyncInputLayout();
        if(FocusedSubviewContainer() is {} container&&TrySubview(container,out var viewport,out _))
        {
            bool handled=false;
            InSubview(viewport,()=>handled=DispatchKeyToViewport(@event));
            if(handled)return;
        }
        DispatchKeyToViewport(@event);
    }
    private bool DispatchKeyToViewport(InputEventKey @event)
    {
        bool down=@event.Pressed;
        var view=InputViewport;
        if(view.GuiDisableInput||_tree!.IsNativeModalBlocked(view))
        {
            if(MatchesArmedRelease(@event))TakeKeyPress(Gesture)?.EmitUp(false);
            return false;
        }
        view.BeginInput();
        DispatchWindowInput(view,@event);
        DispatchNodeInput(@event,InputWork.Raw);
        if(view.GuiDisableInput||_tree!.IsNativeModalBlocked(view))
        {
            if(MatchesArmedRelease(@event))TakeKeyPress(Gesture)?.EmitUp(false);
            return view.IsInputHandled();
        }
        if(!view.IsInputHandled()&&view is Window {FullscreenShortcutEnabled:true} window&&
            _tree!.AllowsModalInput(window)&&@event.IsActionPressed("ui_toggle_fullscreen"))
        {window.ToggleFullscreen();view.SetInputAsHandled();}
        if(!view.IsInputHandled()&&down&&@event.IsActionPressed("ui_cancel",exactMatch:true)&&view.GuiIsDragging())
        {FinishGuiDrag();view.SetInputAsHandled();}
        if(!view.IsInputHandled())
        {
            SyncInputLayout();
            if(view.GuiGetFocusOwner() is {} focus&&focus.IsVisibleInTree()&&focus.IsWindowGuiInputEnabled()&&focus.CanProcess()&&_tree!.AllowsModalInput(focus))
                focus.ReceiveGuiInput(@event);
            if(!view.IsInputHandled()&&!view.GuiDisableInput&&!_tree!.IsNativeModalBlocked(view)&&BuiltInKey(@event))
                view.SetInputAsHandled();
        }
        if(view.IsInputHandled())
        {
            if(MatchesArmedRelease(@event))TakeKeyPress(Gesture)?.EmitUp(false);
            return true;
        }
        RefreshTree();
        DispatchNodeInput(@event,InputWork.Shortcut);
        DispatchNodeInput(@event,InputWork.UnhandledKey);
        DispatchNodeInput(@event,InputWork.Unhandled);
        return view.IsInputHandled();
    }
    private bool MatchesArmedRelease(InputEventKey key)
    {
        if(key.Pressed||Gesture.KeyArmed?.GetViewport()!=InputViewport)return false;
        var (logical,physical)=Gesture.ArmedKey;
        return physical!=Godot.Key.None&&key.PhysicalKeycode!=Godot.Key.None
            ?physical==key.PhysicalKeycode
            :logical!=Godot.Key.None&&logical==key.Keycode;
    }
    private ITextInputControl? _textInput;
    private nint _textInputHost;
    private (int X,int Y,int Height)? _lastTextArea;
    private ITextInputControl? ActiveTextEdit()=>FocusedInputControl() is { } control&&control is ITextInputControl {Editable:true} edit&&
        control.IsInsideTree()&&control.IsVisibleInTree()&&control.CanProcess()&&
        (_activeChild?.Node??_tree?.Root)?.HasFocus()==true&&_tree!.AllowsModalInput(control)?edit:null;
    private void StopTextInput()
    {
        if(_textInput is {} previous)previous.SetPreedit("",0,0);
        if(_textInputHost!=0&&Gpu.s2_text_session(_textInputHost,0)==0)throw Gpu.Fail("stop text input");
        _textInput=null;_textInputHost=0;_lastTextArea=null;
    }
    private void RefreshTextInput()
    {
        var active=ActiveTextEdit();
        if(!ReferenceEquals(active,_textInput)||(active is not null&&_textInputHost!=_gpu))
        {
            StopTextInput();
            if(active is not null)
            {
                if(Gpu.s2_text_session(_gpu,1)==0)throw Gpu.Fail("start text input");
                _textInput=active;_textInputHost=_gpu;
            }
        }
        if(active is not Control control)return;
        var area=active.PreeditCaret();
        var transform=control.GetGlobalTransformWithCanvas();
        if(control.GetViewport() is SubViewport&&FocusedSubviewContainer() is {} container&&TrySubview(container,out _,out var parentToSubview))
            transform=parentToSubview.AffineInverse()*transform;
        transform=_surface.Transform*transform;
        var top=transform*area.Position;var bottom=transform*(area.Position+new Vector2(0,area.Size.Y));
        var location=((int)MathF.Round(top.X),(int)MathF.Floor(MathF.Min(top.Y,bottom.Y)),Math.Max(1,(int)MathF.Ceiling(MathF.Abs(bottom.Y-top.Y))));
        if(_lastTextArea!=location&&Gpu.s2_text_area(_gpu,location.Item1,location.Item2,location.Item3)!=0)_lastTextArea=location;
    }
    private bool BuiltInKey(InputEventKey key)
    {
        if(MatchesArmedRelease(key))
        {
            ReleaseFocusedButton(Input.State.EventMatches(key,"ui_accept",exactMatch:true));
            return true;
        }
        if(_focus.Focused is {} focus&&(!focus.IsWindowGuiInputEnabled()||!_tree!.AllowsModalInput(focus)))return false;
        if(_focus.Focused is {} edit&&edit.IsVisibleInTree()&&edit.CanProcess()&&edit.BuiltInEditKey(key))return true;
        if(!key.Pressed)return false;
        if(SliderKey(key))return true;
        if(_focus.Focused is ScrollBar bar&&bar.IsVisibleInTree()&&bar.CanProcess()&&MoveStandaloneKey(bar,key))return true;
        bool reverse=key.IsActionPressed("ui_focus_prev",allowEcho:true,exactMatch:true);
        if(reverse||key.IsActionPressed("ui_focus_next",allowEcho:true,exactMatch:true))
        {
            MoveGuiFocus(reverse);return _focus.Focused is not null;
        }
        if(_focus.Focused is {} from)
        {
            Side? side=key.IsActionPressed("ui_left",allowEcho:true,exactMatch:true)?Side.Left:
                key.IsActionPressed("ui_up",allowEcho:true,exactMatch:true)?Side.Top:
                key.IsActionPressed("ui_right",allowEcho:true,exactMatch:true)?Side.Right:
                key.IsActionPressed("ui_down",allowEcho:true,exactMatch:true)?Side.Bottom:null;
            if(side is {} direction)
            {
                if(_focus.FindNeighbor(from,direction) is {} next)
                {_focus.Set(next,allowDisabled:true);return true;}
                if(_focus.SetFocusHidden(false))return true;
            }
        }
        if(!key.IsActionPressed("ui_accept",exactMatch:true)||
            _focus.Focused is not BaseButton {Disabled:false} button||!button.IsVisibleInTree()||!button.CanProcess())return false;
        if(!key.Echo)PressFocusedButton(key);
        return true;
    }

    private void MoveGuiFocus(bool reverse=false)=>_focus.Tab(reverse);
    private void PressFocusedButton(InputEventKey? key=null)
    {
        var gesture=Gesture;
        if(gesture.KeyArmed is not null||_focus.Focused is not BaseButton button||
            !button.IsVisibleInTree()||!button.CanProcess())return;
        gesture.KeyArmed=button;
        gesture.ArmedKey=key is null?default:(key.Keycode,key.PhysicalKeycode);
        gesture.KeyFocusExit=()=>TakeKeyPress(gesture)?.EmitUp(false);
        button.FocusExited+=gesture.KeyFocusExit;
        button.EmitDown();
    }

    private static BaseButton? TakeKeyPress(GuiGesture gesture)
    {
        var button=gesture.KeyArmed;
        if(button is not null&&gesture.KeyFocusExit is {} exit)button.FocusExited-=exit;
        gesture.KeyArmed=null;gesture.KeyFocusExit=null;gesture.ArmedKey=default;
        return button;
    }

    private void ReleaseFocusedButton(bool activate=true)
    {
        var button=TakeKeyPress(Gesture);
        if(button is not null)button.EmitUp(activate&&button==_focus.Focused&&button.IsVisibleInTree()&&button.CanProcess()&&
            button.IsWindowGuiInputEnabled()&&_tree!.AllowsModalInput(button));
    }
}
