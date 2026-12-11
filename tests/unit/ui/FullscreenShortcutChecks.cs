using Godot;

internal static partial class UnitChecks
{
    private static void FullscreenShortcut()
    {
        var defaults=new ActionState([]);
        var altEnter=new InputEventKey {Keycode=Key.Enter,AltPressed=true,Pressed=true};
        Check(defaults.EventMatches(altEnter,"ui_toggle_fullscreen",true),"default fullscreen shortcut");
        altEnter.AltPressed=false;
        Check(!defaults.EventMatches(altEnter,"ui_toggle_fullscreen",false),"plain Enter remains ordinary UI input");

        var settings=new ActionState([new("ui_toggle_fullscreen",.5f,[new(0,(int)Key.F5,1)])]);
        var remap=new InputEventKey {Keycode=Key.F5,Pressed=true,ShiftPressed=true};
        Check(settings.EventMatches(remap,"ui_toggle_fullscreen",true),"modified project shortcut");
        settings.SetModifiers(1);
        settings.Key((int)Key.F5,0,true);
        Check(settings.Edge("ui_toggle_fullscreen",true),"modifier-aware pressed edge");
        settings.SetModifiers(0);
        Check(settings.Edge("ui_toggle_fullscreen",false)&&settings.Strength("ui_toggle_fullscreen")==0,"modifier-aware release");

        var window=new Window {Backend=new ModeTestBackend {Mode=Window.ModeEnum.Maximized}};
        window.ToggleFullscreen();
        Check(window.Mode==Window.ModeEnum.Fullscreen,"shortcut enters fullscreen");
        window.ToggleFullscreen();
        Check(window.Mode==Window.ModeEnum.Maximized,"shortcut restores maximized mode");
        Console.WriteLine("PASS fullscreen action remapping and window mode restoration");
    }

    private sealed class ModeTestBackend:IWindowBackend
    {
        public string Driver=>"fixture";
        public string Title {get;set;}="";
        public Vector2I Size {get;set;}
        public Vector2I Position {get;set;}
        public Vector2I DecoratedSize=>Size;
        public Vector2I DecoratedPosition=>Position;
        public Window.ModeEnum Mode {get;set;}
        public bool Focused=>true;
        public int Id=>0;
        public int Screen=>0;
        public int ScreenFrom(Rect2I rect)=>0;
        public Rect2I UsableRect(int screen)=>new(0,0,640,480);
        public float ScreenScale(int screen)=>1;
        public nint NativeHandle=>0;
        public bool SetMouseMode(Input.MouseModeEnum mode)=>true;
    }
}
