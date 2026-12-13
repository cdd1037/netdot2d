using Godot;
using NetDot2D.Pack;

public partial class Export
{
    private static string ReadUserData()
    {
        string relative=Path.GetRelativePath(OS.GetDataDir(),OS.GetUserDataDir()).Replace('\\','/');
        if(Path.IsPathRooted(relative)||relative.Split('/').Any(p=>p is "." or ".."))
            throw new InvalidDataException("project.godot: custom user data directory is outside the platform data root");
        return relative;
    }
    private static CanvasRecord? ReadCanvas()
    {
        const string prefix="display/window/stretch/";
        string mode=ProjectSettings.GetSetting(prefix+"mode").AsString();
        string aspect=ProjectSettings.GetSetting(prefix+"aspect").AsString();
        float factor=(float)ProjectSettings.GetSetting(prefix+"scale").AsDouble();
        string scaleMode=ProjectSettings.GetSetting(prefix+"scale_mode").AsString();
        bool integer=scaleMode=="integer",disabled=mode=="disabled";
        if(disabled&&!integer&&factor==1)return null;
        if(mode is not ("canvas_items" or "disabled")||aspect is not ("keep" or "ignore" or "expand" or "keep_width" or "keep_height")||
           scaleMode is not ("integer" or "fractional")||!float.IsFinite(factor)||factor<=0)
            throw new InvalidDataException($"project.godot:{prefix}: unsupported stretch settings");
        return new(aspect switch
        {
            "keep" => CanvasAspect.Keep,
            "keep_width" => CanvasAspect.KeepWidth,
            "keep_height" => CanvasAspect.KeepHeight,
            "expand" => CanvasAspect.Expand,
            _ => CanvasAspect.Ignore,
        },integer,factor,disabled);
    }
    private static ActionRecord[] ReadActions()
    {
        using var config=new ConfigFile();
        if(config.Load("res://project.godot")!=Error.Ok)throw new InvalidDataException("could not read project.godot");
        if(!config.HasSection("input"))return [];
        var result=new List<ActionRecord>();
        foreach(string name in config.GetSectionKeys("input"))
        {
            string path="input/"+name;
            float deadzone=InputMap.ActionGetDeadzone(name);
            if(!float.IsFinite(deadzone)||deadzone<0||deadzone>1)
                throw new InvalidDataException($"project.godot:{path}: invalid deadzone");
            var bindings=new List<InputBinding>();
            foreach(var e in InputMap.ActionGetEvents(name))
            {
                if(e is InputEventKey key)
                {
                    bool physical=key.PhysicalKeycode!=0;
                    var code=(int)(physical?key.PhysicalKeycode:key.Keycode);
                    if(SupportedKey(code)) {bindings.Add(new(physical?1:0,code,Modifiers(key)));continue;}
                }
                if(e is InputEventMouseButton mouse && mouse.ButtonIndex is MouseButton.Left or MouseButton.Right or MouseButton.Middle)
                {bindings.Add(new(2,(int)mouse.ButtonIndex,Modifiers(mouse)));continue;}
                throw new InvalidDataException($"project.godot:{path}: unsupported event {e.AsText()}");
            }
            result.Add(new(name,deadzone,bindings.Distinct().ToArray()));
        }
        return result.OrderBy(a=>a.Name,StringComparer.Ordinal).ToArray();
    }
    private static int Modifiers(InputEventWithModifiers m)=>(m.ShiftPressed?1:0)|(m.CtrlPressed?2:0)|(m.AltPressed?4:0)|(m.MetaPressed?8:0);
    private static bool SupportedKey(int code) => code is >=32 and <=126 ||
        code==(int)Key.Up || code==(int)Key.Down || code==(int)Key.Left || code==(int)Key.Right ||
        code==(int)Key.Tab || code==(int)Key.Enter || code==(int)Key.Backspace || code==(int)Key.Escape||
        code==(int)Key.Ctrl||code>=(int)Key.F1&&code<=(int)Key.F24;
}
