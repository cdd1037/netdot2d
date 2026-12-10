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
        Check(playback.PushBuffer([a,b,c,d]),"refill for bulk frame skip");
        playback.SkipFrames(3);CheckFrame(d);
        Check(playback.PushBuffer([a,b,c]),"refill for skip through an underrun");
        playback.SkipFrames(double.PositiveInfinity);
        Check(playback.GetFramesAvailable()==4,"skip cannot consume more frames than exist");
        CheckFrame(Vector2.Zero);

        var plain=new AudioStreamPlayer();
        var video=new AudioStreamPlayer { VideoSpeed=.5f };
        double prior=Engine.TimeScale;
        try
        {
            Engine.TimeScale=2;
            Check(plain.GeneratorSpeed==1&&video.GeneratorSpeed==1,"only video multiplies its speed by game time");
            Engine.TimeScale=.5;
            Check(plain.GeneratorSpeed==1&&video.GeneratorSpeed==.25,"ordinary generated audio ignores game time");
            video.VideoSpeed=0;
            Check(video.GeneratorSpeed==0,"zero video speed pauses mixer consumption");
        }
        finally { Engine.TimeScale=prior; }
        playback.Dispose();
        Check(!playback.PushBuffer([a])&&!playback.ReadFrame(out _,out _),"disposed playback rejects further samples");
        Console.WriteLine("PASS generated stereo PCM ring, bulk skip and video-only speed scaling");

        void CheckFrame(Vector2 expected)
        {
            Check(playback.ReadFrame(out float left,out float right)&&new Vector2(left,right)==expected,
                "PCM reads preserve stereo samples and order");
        }
    }
}
