using Godot;

internal static partial class UnitChecks
{
    private static void GeneratedAudio()
    {
        using var source=new AudioStreamGenerator { MixRate=8000,BufferLength=1f/2048 };
        using var playback=source.CreatePlayback();
        Vector2 a=new(.125f,-.125f),b=new(.25f,-.25f),c=new(.5f,-.5f),d=new(.75f,-.75f);
        Check(playback.GetFramesAvailable()==4&&playback.PushBuffer([a,b,c]),"PCM capacity counts stereo frames");
        Check(!playback.PushBuffer([d,d])&&playback.GetFramesAvailable()==1,"overflow leaves pending PCM intact");
        CheckFrame(a);CheckFrame(b);
        Check(playback.PushBuffer([d,a,b])&&playback.GetFramesAvailable()==0,"PCM writes wrap around the buffer");
        CheckFrame(c);CheckFrame(d);CheckFrame(a);CheckFrame(b);
        CheckFrame(Vector2.Zero);
        Check(playback.PushBuffer([c]),"underrun keeps the playback open");
        CheckFrame(c);
        playback.Dispose();
        Check(!playback.PushBuffer([a])&&!playback.ReadFrame(out _,out _),"disposed playback rejects further samples");
        Console.WriteLine("PASS generated stereo PCM capacity, wraparound, underrun and disposal");

        void CheckFrame(Vector2 expected)
        {
            Check(playback.ReadFrame(out float left,out float right)&&new Vector2(left,right)==expected,
                "PCM reads preserve stereo samples and order");
        }
    }
}
