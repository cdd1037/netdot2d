using System.Text;

namespace NetDot2D.Runtime;

internal sealed unsafe partial class PlayerHost
{
    public void RunCapture(string capture,string? audioCapture,bool probeScenes)
    {
        if(audioCapture is not null)
        {
#if NETDOT2D_AUDIO
            (_audio??throw new InvalidDataException("no audio in pack")).Capture(audioCapture);
#else
            throw new InvalidDataException("Audio capture requires the audio build");
#endif
        }
        if(probeScenes)
        {
            for(int i=0;i<30&&!_tree!.QuitRequested;i++)
            {
                _frames.Drain();
                TickScene(1.0/60);
                SyncInputLayout();
            }
            if(!_tree!.QuitRequested)throw new InvalidDataException("scene check did not finish");
        }
        else BeforeCapture();
        Capture(capture);
    }

    // Only the test runner supplies an implementation. Other builds omit the call.
    partial void BeforeCapture();

    public void Capture(string capture)
    {
        SyncInputLayout();
        int width = _width, height = _height;
        var data = new byte[checked(4 * width * height)];
        PaintOffscreenViewports();
        fixed(byte* b=data)Paint(b);
        FinishRenderFrame();
        using var file = File.Create(capture);
        WritePpm(file, width, height, data);
    }

    // The capture owns this buffer. Drop alpha in place so a 4096-square
    // frame doesn't need a second 48 MiB allocation to write its RGB payload.
    internal static void WritePpm(Stream output, int width, int height, Span<byte> rgba)
    {
        if (width < 1 || height < 1 || rgba.Length != checked(4 * width * height))
            throw new ArgumentException("Invalid capture dimensions or RGBA buffer.", nameof(rgba));
        output.Write(Encoding.ASCII.GetBytes($"P6\n{width} {height}\n255\n"));
        int destination = 0;
        for (int source = 0; source < rgba.Length; source += 4)
        {
            rgba[destination++] = rgba[source];
            rgba[destination++] = rgba[source + 1];
            rgba[destination++] = rgba[source + 2];
        }
        output.Write(rgba[..destination]);
    }
}
