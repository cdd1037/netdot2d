using System.Runtime.InteropServices;
using Godot;

public sealed class ImeProbe : Control
{
    [DllImport("ime_events")] private static extern int ime_push(int kind);
    [DllImport("ime_events")] private static extern int ime_area_y();
    private LineEdit _line=null!;
    private TextEdit _area=null!;
    private string? _capture;
    private int _step,_frames,_changes,_submits,_multiChanges,_firstY;
    public override void _Ready()
    {
        _line=new(){Text="原名",Position=new(20,20),Size=new(260,42)};
        _area=new(){Text="旧资料\n第二行",Position=new(20,94),Size=new(260,112)};
        AddChild(_line);AddChild(_area);
        _line.AddThemeColorOverride("font_color",new Color(1,0,1));
        _area.AddThemeColorOverride("font_color",new Color(1,0,1));
        var args=OS.GetCmdlineUserArgs();
        _capture=args.Length==1?args[0]:null;
        _line.TextChanged+=_=>_changes++;
        _line.TextSubmitted+=_=>_submits++;
        _area.TextChanged+=()=>_multiChanges++;
        _line.GrabFocus();
        _line.SelectAll();
    }
    private static void Check(bool condition,string message)
    {
        if(!condition)throw new InvalidOperationException(message);
    }
    private static void Push(int kind)=>Check(ime_push(kind)==1,$"Could not enqueue IME event {kind}.");
    public override void _Process(double delta)
    {
        if(++_frames<5)return;
        if(_step==0&&ime_area_y()<0)
        {
            Check(_frames<400,"The X11 probe never received keyboard focus.");
            return;
        }
        if(_capture is not null&&_step is 1 or 7)
        {
            string ready=System.IO.Path.Combine(_capture,$"frame-{_step}.ready");
            if(!File.Exists(ready))File.WriteAllText(ready,"preedit ready");
            if(!File.Exists(ready+".done"))
            {
                Check(_frames<900,"The X11 screenshot was not acknowledged.");
                return;
            }
        }
        _frames=0;
        switch(_step++)
        {
            case 0:
                _firstY=ime_area_y();
                Push(0);
                break;
            case 1:
                Check(_line.HasPreedit&&_line.Text=="原名"&&_changes==0&&_line.HasSelection(),"LineEdit mutated before commit.");
                Push(3);Push(4);
                break;
            case 2:
                Check(_submits==0&&_line.HasPreedit,"Enter submitted the field before composition committed.");
                Push(1);
                break;
            case 3:
                Check(!_line.HasPreedit&&_line.Text=="原名"&&_line.HasSelection(),"Cancelling composition changed original selection.");
                Push(0);Push(2);
                break;
            case 4:
                Check(!_line.HasPreedit&&_line.Text=="丞相𠮷"&&_line.CaretColumn==3&&_changes==1,"LineEdit did not commit exactly once.");
                Push(0);
                break;
            case 5:
                Check(_line.HasPreedit,"Expected another clause before focus change.");
                _area.GrabFocus();_area.Select(0,0,0,3);
                break;
            case 6:
                Check(!_line.HasPreedit&&_line.Text=="丞相𠮷"&&ime_area_y()>_firstY+30,"Composition or candidate anchor stayed on the old field.");
                Push(0);
                break;
            case 7:
                Check(_area.HasPreedit&&_area.Text=="旧资料\n第二行"&&_multiChanges==0,"TextEdit mutated before commit.");
                Push(3);Push(4);Push(2);
                break;
            case 8:
                Check(!_area.HasPreedit&&_area.Text=="丞相𠮷\n第二行"&&_multiChanges==1,"TextEdit added a newline or committed more than once.");
                _area.Undo();
                break;
            case 9:
                Check(_area.Text=="旧资料\n第二行","Undo included transient preedit state.");
                Push(0);
                break;
            case 10:
                Check(_area.HasPreedit,"Expected preedit before repositioning the caret.");
                Push(5);Push(6);
                break;
            case 11:
                Check(!_area.HasPreedit&&_area.Text=="旧资料\n第二行","Mouse caret positioning retained the prior composition.");
                _line.GrabFocus();_line.Select(1,3);
                Push(7);Push(8);
                break;
            case 12:
                Check(DisplayServer.ClipboardGet()=="相𠮷"&&_changes==1,"Copy changed the text or mishandled the Unicode selection.");
                _line.Editable=false;Push(9);Push(10);Push(11);Push(12);
                break;
            case 13:
                Check(_line.Text=="丞相𠮷"&&_changes==1,"Read-only input accepted cut or paste.");
                _line.Editable=true;Push(9);Push(10);
                break;
            case 14:
                Check(_line.Text=="丞"&&_changes==2&&DisplayServer.ClipboardGet()=="相𠮷","Cut did not update the clipboard and text once.");
                DisplayServer.ClipboardSet("相\r\n𠮷\t");Push(11);Push(12);
                break;
            case 15:
                Check(_line.Text=="丞相𠮷"&&_changes==3,"LineEdit did not paste single-line Unicode text exactly once.");
                _line.Select(1,3);Push(11);Push(12);
                break;
            case 16:
                Check(_line.Text=="丞相𠮷"&&_changes==3&&!_line.HasSelection(),"Replacing a selection with identical text emitted a spurious edit.");
                GD.Print("PASS SDL single-line clipboard copy, cut, paste and read-only state");
                GD.Print("PASS SDL IME preedit, scope, candidate anchor, cancel, commit and undo");
                GetTree()!.Quit();
                break;
        }
    }
}
