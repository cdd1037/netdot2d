namespace Godot;

public class Animation
{
    public enum LoopModeEnum { None,Linear,Pingpong }
    public double Length {get;set;}=1;
    public LoopModeEnum LoopMode {get;set;}
    internal readonly List<TransformTrack> Tracks=[];
    public readonly record struct Key(double Time,float X,float Y);
    internal sealed record TransformTrack(string Target,string Property,bool Nearest,bool Vector,Key[] Keys);
    public void BindTrack(string target,string property,bool nearest,bool vector,Key[] keys)=>
        Tracks.Add(new(target,property,nearest,vector,keys));
}

public class AnimationMixer : Node
{
    public enum AnimationCallbackModeProcess { Physics,Idle,Manual }
    public AnimationCallbackModeProcess CallbackModeProcess {get;set;}=AnimationCallbackModeProcess.Idle;
    public string RootNode {get;set;}="..";
    protected Dictionary<string,Animation> Clips {get;}=new(StringComparer.Ordinal);
    public bool HasAnimation(string name)=>Clips.ContainsKey(name);
    public Animation GetAnimation(string name)=>Clips[name];
    public string[] GetAnimationList()=>Clips.Keys.Order(StringComparer.Ordinal).ToArray();
}

public class AnimationPlayer : AnimationMixer
{
    private double _position;
    private float _customSpeed=1;
    private bool _playing,_active;
    private string _assigned="";
    private string? _applied;
    private Node? _resolvedRoot;
    private long _resolvedRevision=-1;
    private readonly List<(Action<object> Set,Animation.TransformTrack Track)> _bindings=[];
    public string Autoplay {get;set;}="";
    public float SpeedScale {get;set;}=1;
    public string AssignedAnimation
    {
        get=>_assigned;
        set
        {
            if(!HasAnimation(value))throw new ArgumentException($"Unknown AnimationPlayer clip: {value}");
            if(_playing)Play(value);
            else {_assigned=value;_position=0;_active=true;}
        }
    }
    public string CurrentAnimation
    {
        get=>_playing?_assigned:"";
        set {if(value=="")Stop();else Play(value);}
    }
    public double CurrentAnimationLength=>Clips.TryGetValue(_assigned,out var clip)?clip.Length:0;
    public double CurrentAnimationPosition=>_position;
    public event Action<string>? AnimationStarted,AnimationFinished,CurrentAnimationChanged;
    public void BindClip(string name,Animation animation)=>Clips.Add(name,animation);
    public bool IsPlaying()=>_playing;
    public float GetPlayingSpeed()=>_playing?SpeedScale*_customSpeed:0;
    public void Play(string name="",double customBlend=-1,float customSpeed=1,bool fromEnd=false)
    {
        if(customBlend>0)throw new NotSupportedException("AnimationPlayer blending");
        if(name=="")name=_assigned;
        if(!Clips.TryGetValue(name,out var clip))throw new ArgumentException($"Unknown AnimationPlayer clip: {name}");
        bool changed=_assigned!=name,wasPlaying=_playing;
        _assigned=name;_customSpeed=customSpeed;_playing=true;_active=true;
        if(changed||(!fromEnd&&_position>=clip.Length)||(fromEnd&&_position<=0))_position=fromEnd?clip.Length:0;
        if(changed)CurrentAnimationChanged?.Invoke(name);
        if(changed||!wasPlaying)AnimationStarted?.Invoke(name);
    }
    public void PlayBackwards(string name="",double customBlend=-1)=>Play(name,customBlend,-1,true);
    public void Pause()=>_playing=false;
    public void Stop(bool keepState=false)
    {
        if(_active&&!keepState)Seek(0,true,true);
        _position=0;_playing=false;_active=false;_customSpeed=1;
        CurrentAnimationChanged?.Invoke("");
    }
    public void Seek(double seconds,bool update=false,bool updateOnly=false)
    {
        if(!Clips.TryGetValue(_assigned,out var clip))return;
        _position=Math.Clamp(seconds,0,clip.Length);
        if(update)Apply(clip);
    }
    internal void StartIfAutomatic(){if(HasAnimation(Autoplay))Play(Autoplay);}
    public void Advance(double delta)
    {
        if(!_playing||!Clips.TryGetValue(_assigned,out var clip))return;
        double speed=GetPlayingSpeed();
        double next=_position+delta*speed;
        bool finished=false;
        if((speed>0&&next>=clip.Length)||(speed<0&&next<=0))
        {
            if(clip.LoopMode==Animation.LoopModeEnum.Linear&&clip.Length>0)
                next=(next%clip.Length+clip.Length)%clip.Length;
            else if(clip.LoopMode==Animation.LoopModeEnum.Pingpong&&clip.Length>0)
            {
                double period=2d*clip.Length;
                double phase=(next%period+period)%period;
                if(phase>=clip.Length)_customSpeed=-_customSpeed;
                next=phase>=clip.Length?period-phase:phase;
            }
            else {next=Math.Clamp(next,0,clip.Length);finished=true;}
        }
        _position=next;Apply(clip);
        if(finished){_playing=false;AnimationFinished?.Invoke(_assigned);}
    }
    private void Apply(Animation clip)
    {
        var root=GetNode<Node>(RootNode==""?".":RootNode);
        if(_applied!=_assigned||_resolvedRoot!=root||_resolvedRevision!=Tree?.Revision)
        {
            _applied=_assigned;_resolvedRoot=root;_resolvedRevision=Tree?.Revision??-1;
            _bindings.Clear();
            foreach(var track in clip.Tracks)
            {
                var target=root.GetNode<Node>(track.Target==""?".":track.Target);
                _bindings.Add((PropertyTweener.Access(target,track.Property).Item2,track));
            }
        }
        foreach(var (set,track) in _bindings)
        {
            var keys=track.Keys;
            if(keys.Length==0)continue;
            int start=0,end=keys.Length-1;
            while(start<end)
            {
                int mid=(start+end+1)/2;
                if(keys[mid].Time<=_position)start=mid;else end=mid-1;
            }
            var a=keys[start];var b=keys[Math.Min(start+1,keys.Length-1)];
            float t=track.Nearest||a.Time==b.Time?0:(float)Math.Clamp((_position-a.Time)/(b.Time-a.Time),0,1);
            float x=a.X+(b.X-a.X)*t,y=a.Y+(b.Y-a.Y)*t;
            set(track.Vector?new Vector2(x,y):x);
        }
    }
}
