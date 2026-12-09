using System.Text;
using Godot;

namespace NetDot2D.Runtime;

internal enum CaptureProbe { Default, Ui, Text, Scenes }

internal sealed unsafe partial class PlayerHost
{
    public void RunCapture(string capture,string? audioCapture,CaptureProbe mode)
    {
        if(audioCapture is not null)
        {
#if NETDOT2D_AUDIO
            (_audio??throw new InvalidDataException("no audio in pack")).Capture(audioCapture);
#else
            throw new InvalidDataException("Audio capture requires the audio build");
#endif
        }
        if(mode==CaptureProbe.Scenes)
        {
            for(int i=0;i<30&&!_tree!.QuitRequested;i++)
            {
                _frames.Drain();
                TickScene(1.0/60);
                SyncInputLayout();
            }
            if(!_tree!.QuitRequested)throw new InvalidDataException("scene check did not finish");
        }
        else if(mode==CaptureProbe.Text)
        {
#if NETDOT2D_TEXT && NETDOT2D_SAMPLE
            var demo=_nodes[0].GetNode<Demo.TextProbe>("TextLayer/Example");
            demo.Report("small");
            Pointer(true,270,55);Pointer(false,270,55);
            demo.Report("changed");
            Resize(448,264);demo.Report("large");
#else
            throw new InvalidDataException("text check requires a sample build with text support");
#endif
        }
        else if(mode==CaptureProbe.Ui)
        {
#if NETDOT2D_SAMPLE
            var probe=_nodes[0].GetNode<Demo.UiProbe>("Hud/Panel");
            probe.Report("small");Resize(448,264);probe.Report("large");
            probe.BeginFocus();
            MoveGuiFocus();MoveGuiFocus();PressFocusedButton();ReleaseFocusedButton();
            MoveGuiFocus(reverse:true);PressFocusedButton();ReleaseFocusedButton();
#else
            throw new InvalidDataException("UI check requires a sample build");
#endif
        }
        else
        {
            Pointer(true,40,140);Pointer(false,190,145);
            Pointer(true,40,140);Pointer(false,40,140);
            Pointer(true,40,140);Pointer(false,40,140);
        }
        Capture(capture);
    }
    public void Capture(string capture)
    {
        SyncInputLayout();
        var data=new byte[4*_width*_height];
        PaintOffscreenViewports();
        fixed(byte* b=data)Paint(b);
        _tree?.EmitPostDraw();
        using var file=File.Create(capture);
        file.Write(Encoding.ASCII.GetBytes($"P6\n{_width} {_height}\n255\n"));
        byte[] rgb=new byte[3*_width*_height];
        for(int i=0,j=0;i<data.Length;i+=4,j+=3)
        {rgb[j]=data[i];rgb[j+1]=data[i+1];rgb[j+2]=data[i+2];}
        file.Write(rgb);
    }
}
