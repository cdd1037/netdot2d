using Godot;

namespace Slim2D.Runner;

internal sealed unsafe partial class PlayerHost
{
    private readonly HashSet<(int Logical,int Physical)> _pressedKeys=[];
    private void ResetDevices()
    {
        ResetPointer();
        var view=_tree!.Root;
        foreach(var (key,physical) in _pressedKeys)
        {
            view.BeginInput();
            DispatchNodeInput(new InputEventKey {Keycode=(Godot.Key)key,PhysicalKeycode=(Godot.Key)physical},InputPhase.Raw);
        }
        _pressedKeys.Clear();
    }
    private void DispatchKey(int key,int physical,int flags,uint unicode,bool down)
    {
        bool echo=(flags&16)!=0;
        if(down)_pressedKeys.Add((key,physical));else
            _pressedKeys.RemoveWhere(k=>physical!=0?k.Physical==physical:k.Logical==key);
        _input.Key(key,physical,down);
        _input.SetModifiers(flags);
        var @event=new InputEventKey
        {
            Keycode=(Godot.Key)key,PhysicalKeycode=(Godot.Key)physical,Pressed=down,Echo=echo,Unicode=unicode,
            ShiftPressed=(flags&1)!=0,CtrlPressed=(flags&2)!=0,AltPressed=(flags&4)!=0,MetaPressed=(flags&8)!=0
        };
        SyncInputLayout();
        var view=_tree!.Root;view.BeginInput();
        DispatchNodeInput(@event,InputPhase.Raw);
        if(!view.IsInputHandled()&&down&&key==(int)Godot.Key.Escape&&view.GuiIsDragging())
        {FinishGuiDrag();view.SetInputAsHandled();}
        if(!view.IsInputHandled())
        {
            SyncInputLayout();
            if(view.GuiGetFocusOwner() is {} focus&&focus.CanProcess()&&_tree.AllowsModalInput(focus))
                focus.ReceiveGuiInput(@event);
            if(!view.IsInputHandled()&&BuiltInKey(@event))view.SetInputAsHandled();
        }
        if(view.IsInputHandled())
        {
            if(!down&&IsUiAcceptKey(@event.Keycode)&&_keyArmed is {} button)
            { _keyArmed=null;button.EmitUp(false); }
            return;
        }
        RefreshTree();
        DispatchNodeInput(@event,InputPhase.Shortcut);
        DispatchNodeInput(@event,InputPhase.UnhandledKey);
        DispatchNodeInput(@event,InputPhase.Unhandled);
    }
    private static bool IsUiAcceptKey(Godot.Key code)=>code is Godot.Key.Enter or Godot.Key.KpEnter or Godot.Key.Space;
    private bool _textInput;
    private ITextInputControl? ActiveTextEdit()=>_focus?.Focused is { } control&&control is ITextInputControl {Editable:true} edit&&
        control.IsInsideTree()&&control.IsVisibleInTree()&&control.CanProcess()&&_tree?.Root.HasFocus()==true?edit:null;
    private void RefreshTextInput()
    {
        bool active=ActiveTextEdit() is not null;
        if(active==_textInput)return;
        if(Gpu.s2_text_session(_gpu,active?1:0)==0)throw Gpu.Fail("text input session");
        _textInput=active;
    }
    private bool BuiltInKey(InputEventKey key)
    {
        if(_focus.Focused is LineEdit edit&&edit.IsVisibleInTree()&&edit.CanProcess()&&edit.EditKey(key))return true;
        if(key.AltPressed||key.CtrlPressed||key.MetaPressed)return false;
        if(key.Pressed&&SliderKey((int)key.Keycode))return true;
        if(key.Pressed&&_focus.Focused is ScrollBar bar&&bar.IsVisibleInTree()&&bar.CanProcess()&&
            MoveStandaloneKey(bar,key.Keycode))return true;
        if(key.Pressed&&key.Keycode==Godot.Key.Tab)
        {
            Key(key.ShiftPressed?6:5);return _focus.Focused is not null;
        }
        if(!IsUiAcceptKey(key.Keycode))return false;
        if(key.Pressed)
        {
            if(_focus.Focused is not BaseButton {Disabled:false} button||!button.IsVisibleInTree()||!button.CanProcess())return false;
            if(!key.Echo)Key(7);
        }
        else
        {
            if(_keyArmed is null)return false;
            Key(8);
        }
        return true;
    }
}
