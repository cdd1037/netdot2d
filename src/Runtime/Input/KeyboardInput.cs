using Godot;

namespace NetDot2D.Runtime;

internal sealed unsafe partial class PlayerHost
{
    private readonly HashSet<(int Logical,int Physical)> _pressedKeys=[],_imeKeys=[];
    private void ResetDevices()
    {
        var sub=FocusedSubviewContainer()?.ChildViewport;
        ResetPointer();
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
        var view=InputViewport;view.BeginInput();
        DispatchWindowInput(view,@event);
        if(view is Window {FullscreenShortcutEnabled:true} window &&
            @event.IsActionPressed("ui_toggle_fullscreen"))window.ToggleFullscreen();
        DispatchNodeInput(@event,InputWork.Raw);
        if(!view.IsInputHandled()&&down&&@event.Keycode==Godot.Key.Escape&&view.GuiIsDragging())
        {FinishGuiDrag();view.SetInputAsHandled();}
        if(!view.IsInputHandled())
        {
            SyncInputLayout();
            if(view.GuiGetFocusOwner() is {} focus&&focus.IsVisibleInTree()&&focus.CanProcess()&&_tree!.AllowsModalInput(focus))
                focus.ReceiveGuiInput(@event);
            if(!view.IsInputHandled()&&BuiltInKey(@event))view.SetInputAsHandled();
        }
        if(view.IsInputHandled())
        {
            if(!down&&IsUiAcceptKey(@event.Keycode)&&_keyArmed is {} button)
            { _keyArmed=null;button.EmitUp(false); }
            return true;
        }
        RefreshTree();
        DispatchNodeInput(@event,InputWork.Shortcut);
        DispatchNodeInput(@event,InputWork.UnhandledKey);
        DispatchNodeInput(@event,InputWork.Unhandled);
        return view.IsInputHandled();
    }
    private static bool IsUiAcceptKey(Godot.Key code)=>code is Godot.Key.Enter or Godot.Key.KpEnter or Godot.Key.Space;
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
        if(_focus.Focused is {} edit&&edit.IsVisibleInTree()&&edit.CanProcess()&&edit.BuiltInEditKey(key))return true;
        if(key.AltPressed||key.CtrlPressed||key.MetaPressed)return false;
        if(key.Pressed&&SliderKey((int)key.Keycode))return true;
        if(key.Pressed&&_focus.Focused is ScrollBar bar&&bar.IsVisibleInTree()&&bar.CanProcess()&&
            MoveStandaloneKey(bar,key.Keycode))return true;
        if(key.Pressed&&key.Keycode==Godot.Key.Tab)
        {
            MoveGuiFocus(key.ShiftPressed);return _focus.Focused is not null;
        }
        if(key.Pressed&&_focus.Focused is {} from)
        {
            Side? side=key.Keycode switch {Godot.Key.Left=>Side.Left,Godot.Key.Up=>Side.Top,
                Godot.Key.Right=>Side.Right,Godot.Key.Down=>Side.Bottom,_=>null};
            if(side is {} direction)
            {
                if(_focus.FindNeighbor(from,direction) is {} next)
                {_focus.Set(next,allowDisabled:true);return true;}
                if(_focus.SetFocusHidden(false))return true;
            }
        }
        if(!IsUiAcceptKey(key.Keycode))return false;
        if(key.Pressed)
        {
            if(_focus.Focused is not BaseButton {Disabled:false} button||!button.IsVisibleInTree()||!button.CanProcess())return false;
            if(!key.Echo)PressFocusedButton();
        }
        else
        {
            if(_keyArmed is null)return false;
            ReleaseFocusedButton();
        }
        return true;
    }

    private void MoveGuiFocus(bool reverse=false)=>_focus.Tab(reverse);
    private void PressFocusedButton()
    {
        _keyArmed=_focus.Focused as BaseButton;
        if(_keyArmed?.IsVisibleInTree()==true&&_keyArmed.CanProcess())_keyArmed.EmitDown();
    }
    private void ReleaseFocusedButton()
    {
        var button=_keyArmed;_keyArmed=null;
        if(button is not null)button.EmitUp(button==_focus.Focused&&button.IsVisibleInTree()&&button.CanProcess());
    }
}
