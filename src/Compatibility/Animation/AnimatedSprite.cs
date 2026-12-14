namespace Godot;

public sealed class SpriteFrames
{
    public enum LoopMode { None,Linear,Pingpong }
    private sealed class Clip
    {
        public readonly List<(Texture2D? Texture,float Duration)> Frames=[];
        public double Speed=5;
        public LoopMode Loop=LoopMode.Linear;
    }
    private readonly Dictionary<string,Clip> _clips=new(StringComparer.Ordinal){{"default",new()}};
    public string[] GetAnimationNames()=>_clips.Keys.Order(StringComparer.Ordinal).ToArray();
    public bool HasAnimation(string name)=>_clips.ContainsKey(name);
    public void AddAnimation(string name)=>_clips.Add(name,new());
    public void RemoveAnimation(string name)=>_clips.Remove(name);
    public double GetAnimationSpeed(string name)=>_clips[name].Speed;
    public void SetAnimationSpeed(string name,double fps)
    {
        if(!double.IsFinite(fps)||fps<0)throw new ArgumentOutOfRangeException(nameof(fps));
        _clips[name].Speed=fps;
    }
    public LoopMode GetAnimationLoopMode(string name)=>_clips[name].Loop;
    public void SetAnimationLoopMode(string name,LoopMode loop)=>_clips[name].Loop=loop;
    public bool GetAnimationLoop(string name)=>GetAnimationLoopMode(name)!=LoopMode.None;
    public void SetAnimationLoop(string name,bool loop)=>SetAnimationLoopMode(name,loop?LoopMode.Linear:LoopMode.None);
    public int GetFrameCount(string name)=>_clips.TryGetValue(name,out var clip)?clip.Frames.Count:0;
    public float GetFrameDuration(string name,int frame)=>_clips[name].Frames[frame].Duration;
    public Texture2D? GetFrameTexture(string name,int frame)=>_clips.TryGetValue(name,out var clip)&&(uint)frame<clip.Frames.Count?clip.Frames[frame].Texture:null;
    public void AddFrame(string name,Texture2D? texture,float duration=1,int atPosition=-1)
    {
        if(!float.IsFinite(duration)||duration<=0)throw new ArgumentOutOfRangeException(nameof(duration));
        var frames=_clips[name].Frames;
        frames.Insert(atPosition<0||atPosition>frames.Count?frames.Count:atPosition,(texture,duration));
    }
}
public class AnimatedSprite2D : Node2D
{
    private string _animation="default";
    private float _custom=1;
    private int _frame;
    private double _progress;
    private bool _playing;
    private long _playbackRevision;
    private SpriteFrames? _frames;
    public SpriteFrames? SpriteFrames
    {
        get=>_frames;
        set
        {
            if(ReferenceEquals(_frames,value))return;
            _frames=value;
            if(_frames?.HasAnimation(_animation)!=true)_animation=_frames?.GetAnimationNames().FirstOrDefault()??"";
            Stop();SpriteFramesChanged?.Invoke();
        }
    }
    public string Animation
    {
        get=>_animation;
        set
        {
            if(_animation==value)return;
            if(SpriteFrames?.HasAnimation(value)!=true)throw new ArgumentException($"Unknown animation: {value}");
            long revision=++_playbackRevision;
            _animation=value;AnimationChanged?.Invoke();
            if(_animation!=value||SpriteFrames is not {} frames)return;
            int count=frames.GetFrameCount(value);
            if(count==0){Stop();return;}
            if(revision!=_playbackRevision&&_frame<count)return;
            var backwards=GetPlayingSpeed()<0;
            SetFrameCore(backwards?count-1:0,backwards?1:0);
        }
    }
    public string Autoplay {get;set;}="";
    public int Frame{get=>_frame;set=>SetFrameAndProgress(value,GetPlayingSpeed()<0?1:0);}
    public float FrameProgress{get=>(float)_progress;set=>SetFrameAndProgress(_frame,value);}
    public float SpeedScale {get;set;}=1;
    public bool Centered {get;set;}=true;
    public Vector2 Offset {get;set;}
    public bool FlipH {get;set;}
    public bool FlipV {get;set;}
    public event Action? SpriteFramesChanged,AnimationChanged,FrameChanged,AnimationFinished,AnimationLooped;
    public Texture2D? CurrentTexture=>SpriteFrames?.GetFrameTexture(_animation,_frame);
    internal override FrameWork InternalFrameWork=>_playing?FrameWork.IdleInternal:FrameWork.None;
    internal override void UpdateInternalFrame(double delta,double rawDelta,bool physics)=>Advance(delta);
    public bool IsPlaying()=>_playing;
    public float GetPlayingSpeed()=>_playing?SpeedScale*_custom:0;
    public void SetFrameAndProgress(int frame,float progress)
    {_playbackRevision++;SetFrameCore(frame,Math.Clamp(progress,0,1));}
    private void SetFrameCore(int frame,double progress)
    {
        int previous=_frame;
        _frame=Math.Clamp(frame,0,Math.Max(0,(SpriteFrames?.GetFrameCount(_animation)??0)-1));_progress=progress;
        if(previous!=_frame)FrameChanged?.Invoke();
    }
    public void Play(string name="",float customSpeed=1,bool fromEnd=false)
    {
        if(string.IsNullOrEmpty(name))name=_animation;
        var frames=SpriteFrames;
        if(frames?.HasAnimation(name)!=true)throw new ArgumentException($"Unknown animation: {name}");
        int end=frames.GetFrameCount(name)-1;
        if(end<0)return;
        _playbackRevision++;
        _playing=true;_custom=customSpeed;RefreshFrameUpdates();
        if(name!=_animation)
        {
            _animation=name;SetFrameCore(fromEnd?end:0,fromEnd?1:0);
            if(_animation==name&&ReferenceEquals(SpriteFrames,frames))AnimationChanged?.Invoke();
        }
        else if(fromEnd&&GetPlayingSpeed()<0&&_frame==0&&_progress<=0)SetFrameCore(end,1);
        else if(!fromEnd&&GetPlayingSpeed()>=0&&_frame==end&&_progress>=1)SetFrameCore(0,0);
    }
    public void PlayBackwards(string name="")=>Play(name,-1,true);
    public void Pause(){_playbackRevision++;_playing=false;RefreshFrameUpdates();}
    public void Stop(){Pause();_custom=1;SetFrameCore(0,0);}
    internal void StartIfAutomatic(){if(!string.IsNullOrEmpty(Autoplay)&&SpriteFrames?.HasAnimation(Autoplay)==true)Play(Autoplay);}
    internal void Advance(double elapsed)
    {
        // Do not spend the old elapsed time on replacement playback.
        long revision=++_playbackRevision;
        for(int transitions=0;revision==_playbackRevision&&_playing&&elapsed>1e-12&&transitions<1024;transitions++)
        {
            var frames=SpriteFrames;
            string animation=_animation;
            int count=frames?.GetFrameCount(animation)??0;
            if(frames is null||count==0){Pause();return;}
            if(_frame>=count){SetFrameCore(count-1,0);continue;}
            double speed=frames.GetAnimationSpeed(animation)*GetPlayingSpeed()/frames.GetFrameDuration(animation,_frame);
            if(speed==0||!double.IsFinite(speed))return;
            bool reverse=speed<0;
            double progress=reverse?_progress:1-_progress;
            if(progress<=1e-12)
            {
                if(reverse?_frame==0:_frame==count-1)
                {
                    var loop=frames.GetAnimationLoopMode(animation);
                    if(loop==SpriteFrames.LoopMode.None){Pause();AnimationFinished?.Invoke();return;}
                    if(loop==SpriteFrames.LoopMode.Pingpong)
                    {
                        _custom=-_custom;
                    }
                    else
                    {
                        _frame=reverse?count-1:0;_progress=reverse?1:0;
                    }
                    AnimationLooped?.Invoke();
                    if(revision==_playbackRevision)FrameChanged?.Invoke();
                }
                else SetFrameCore(_frame+(reverse?-1:1),reverse?1:0);
                continue;
            }
            double toBoundary=progress/Math.Abs(speed);
            double take=Math.Min(elapsed,toBoundary);
            _progress=take==toBoundary?(reverse?0:1):Math.Clamp(_progress+take*speed,0,1);
            elapsed-=take;
        }
    }
}
