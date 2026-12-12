using Godot;

namespace NetDot2D.Runtime;

internal sealed unsafe partial class PlayerHost
{
    // The numeric values are the native s2_poll_v9 protocol, not SDL event IDs.
    private enum WindowEvent
    {
        None=0,Quit=1,ButtonDown=2,ButtonUp=3,Resize=4,KeyDown=9,KeyUp=10,
        FocusLost=11,Motion=12,Wheel=13,MouseEnter=15,MouseLeave=16,CloseRequested=17,
        FocusGained=18,TextCommitted=19,TextEditing=20,
    }

    private Window? _focusedNativeWindow;
    private long _nativeFocusLostAt;
    private bool _applicationFocused,_x11Focus;

    private void ForgetNativeFocus(Window window)
    {
        if(_focusedNativeWindow!=window)return;
        _focusedNativeWindow=null;
        _nativeFocusLostAt=Environment.TickCount64;
    }

    private void FlushApplicationFocus()
    {
        bool focused=_focusedNativeWindow is not null;
        if(focused==_applicationFocused)return;
        // X11 can briefly report no focus between two windows of this application.
        // Godot waits 250 ms before treating that gap as application deactivation.
        if(!focused&&_x11Focus&&Environment.TickCount64-_nativeFocusLostAt<=250)return;
        _applicationFocused=focused;
        _tree!.NotifyApplicationFocus(focused);
    }

    private void DispatchWindowEvent(WindowEvent e,ChildWindow? child,float* xy,int* code,nint utf8)
    {
        var tree=_tree!;
        var window=child?.Node??tree.Root;
        if(e==WindowEvent.CloseRequested){window.RequestClose();return;}
        if(e==WindowEvent.FocusGained)
        {
            _keyboardChild=child;
            _focusedNativeWindow=window;
            window.NotifyFocus(true);
            FlushApplicationFocus();
            RefreshTextInput();return;
        }
        if(e==WindowEvent.FocusLost)
        {
            ResetDevices();
            if(_keyboardChild==child)_keyboardChild=null;
            if(_textInputHost==_gpu)StopTextInput();
            ForgetNativeFocus(window);
            window.NotifyFocus(false);
            if(child is not null&&window.PopupWindow)window.Hide();
            return;
        }
        if(e==WindowEvent.Resize)
        {
            if(child is null)ResizeOutput((int)xy[0],(int)xy[1],(int)xy[2],(int)xy[3]);
            else UpdateChildSize(child,(int)xy[0],(int)xy[1],(int)xy[2],(int)xy[3]);
            if(window.Backend is {} backend)window.UpdateDpi(backend.ScreenScale(window.CurrentScreen));
            return;
        }
        if(e is WindowEvent.TextCommitted or WindowEvent.TextEditing)
        {
            if(ActiveTextEdit() is {} edit)
            {
                string text=utf8!=0?Gpu.String(utf8):"";
                if(e==WindowEvent.TextCommitted)edit.CommitText(text);else edit.SetPreedit(text,code[0],code[1]);
            }
            RefreshTextInput();return;
        }
        if(e is WindowEvent.ButtonDown or WindowEvent.ButtonUp or WindowEvent.Motion or WindowEvent.Wheel or WindowEvent.MouseEnter)
        {
            if(_pointerChild!=child){ClearHover();_pointerChild=child;}
            var point=WindowToCanvas(new(xy[0],xy[1]));
            if(e is WindowEvent.ButtonDown or WindowEvent.ButtonUp)MouseButtonEvent((MouseButton)code[0],e==WindowEvent.ButtonDown,point,code[2],doubleClick:code[1]==2);
            else if(e==WindowEvent.Motion)MouseMotion(point,_windowPixels.ToPixels(new(xy[2],xy[3])),code[2]);
            else if(e==WindowEvent.Wheel)
            {
                if(xy[2]!=0)MouseWheel(xy[2]>0?MouseButton.WheelRight:MouseButton.WheelLeft,point,code[2],Math.Abs(xy[2]));
                if(xy[3]!=0)MouseWheel(xy[3]>0?MouseButton.WheelUp:MouseButton.WheelDown,point,code[2],Math.Abs(xy[3]));
            }
            else{TrackHover(new(xy[0],xy[1]));window.NotifyMouse(true);}
        }
        else if(e==WindowEvent.MouseLeave){if(_pointerChild==child)ClearHover();window.NotifyMouse(false);}
        else if(e is WindowEvent.KeyDown or WindowEvent.KeyUp)DispatchKey(code[0],code[1],code[2],(uint)code[3],e==WindowEvent.KeyDown);
        if(_keyboardChild==child)RefreshTextInput();
    }
}
