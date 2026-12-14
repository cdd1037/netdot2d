namespace Godot;

public class Animation : Resource
{
    public enum LoopModeEnum { None,Linear,Pingpong }
    public enum ValueKind { Scalar,Vector,Color,Boolean,Integer,Texture }
    public double Length {get;set;}=1;
    public LoopModeEnum LoopMode {get;set;}
    internal readonly List<ValueTrack> Tracks=[];
    public readonly record struct Key(double Time,float X,float Y,float Z=0,float W=0,float Ease=1,Texture2D? Texture=null);
    internal sealed record ValueTrack(string Target,string Property,bool Step,ValueKind Kind,Key[] Keys,bool Wrap);
    public void BindTrack(string target,string property,bool nearest,bool vector,Key[] keys)=>
        BindTrack(target,property,nearest,vector?ValueKind.Vector:ValueKind.Scalar,keys,false);
    public void BindTrack(string target,string property,bool step,ValueKind kind,Key[] keys,bool wrap)
    {
        if(!Enum.IsDefined(kind)||keys.Any(k=>!double.IsFinite(k.Time)||!float.IsFinite(k.X)||!float.IsFinite(k.Y)||
            !float.IsFinite(k.Z)||!float.IsFinite(k.W)||!float.IsFinite(k.Ease)))
            throw new ArgumentException("invalid animation track keys");
        for(int i=1;i<keys.Length;i++)if(keys[i].Time<keys[i-1].Time)
            throw new ArgumentException("animation track keys are out of order");
        Tracks.Add(new(target,property,step||kind is ValueKind.Boolean or ValueKind.Texture,kind,keys,wrap));
    }
}

public class AnimationLibrary : Resource
{
    private readonly Dictionary<string,Animation> _clips=new(StringComparer.Ordinal);
    internal int Revision {get;private set;}
    public Error AddAnimation(string name,Animation animation)
    {
        if(string.IsNullOrEmpty(name)||name.Contains('/')||!_clips.TryAdd(name,animation))return Error.Failed;
        Revision++;return Error.Ok;
    }
    public void RemoveAnimation(string name){if(_clips.Remove(name))Revision++;}
    public bool HasAnimation(string name)=>_clips.ContainsKey(name);
    public Animation? GetAnimation(string name)=>_clips.GetValueOrDefault(name);
    public string[] GetAnimationList()=>_clips.Keys.Order(StringComparer.Ordinal).ToArray();
}

public class AnimationMixer : Node
{
    public static class SignalName {public const string AnimationFinished="animation_finished";}
    public enum AnimationCallbackModeProcess { Physics,Idle,Manual }
    private AnimationCallbackModeProcess _callbackMode=AnimationCallbackModeProcess.Idle;
    public AnimationCallbackModeProcess CallbackModeProcess
    {get=>_callbackMode;set{if(_callbackMode!=value){_callbackMode=value;RefreshFrameUpdates();}}}
    internal FrameWork AnimationFrameWork=>_callbackMode switch
    {
        AnimationCallbackModeProcess.Idle=>FrameWork.IdleInternal,
        AnimationCallbackModeProcess.Physics=>FrameWork.FixedInternal,
        _=>FrameWork.None
    };
    private string _rootNode="..";
    public string RootNode
    {get=>_rootNode;set{if(_rootNode!=value){_rootNode=value;OnPoseRootChanged();PoseRootChanged?.Invoke();}}}
    internal event Action? PoseRootChanged;
    private protected virtual void OnPoseRootChanged(){}
    private readonly Dictionary<string,Animation> _clips=new(StringComparer.Ordinal);
    protected Dictionary<string,Animation> Clips {get{RefreshLibraries();return _clips;}}
    private readonly Dictionary<string,AnimationLibrary> _libraries=new(StringComparer.Ordinal);
    private readonly Dictionary<string,int> _versions=new(StringComparer.Ordinal);
    private int _libraryRevision;
    internal int LibraryRevision {get{RefreshLibraries();return _libraryRevision;}}
    internal event Action? AnimationListChanged;
    public event Action<string>? AnimationFinished;
    protected void NotifyFinished(string name)=>AnimationFinished?.Invoke(name);
    public bool HasAnimation(StringName name)=>HasAnimation(name.Value);
    public Animation GetAnimation(StringName name)=>GetAnimation(name.Value);
    public bool HasAnimationLibrary(StringName name)=>HasAnimationLibrary(name.Value);
    public Error AddAnimationLibrary(StringName name,AnimationLibrary library)=>AddAnimationLibrary(name.Value,library);
    public void RemoveAnimationLibrary(StringName name)=>RemoveAnimationLibrary(name.Value);
    public bool HasAnimation(string name)=>Clips.ContainsKey(name);
    public Animation GetAnimation(string name)=>Clips[name];
    public string[] GetAnimationList()=>Clips.Keys.Order(StringComparer.Ordinal).ToArray();
    public bool HasAnimationLibrary(string name)=>_libraries.ContainsKey(name);
    public AnimationLibrary? GetAnimationLibrary(string name)=>_libraries.GetValueOrDefault(name);
    public string[] GetAnimationLibraryList()=>_libraries.Keys.Order(StringComparer.Ordinal).ToArray();
    public Error AddAnimationLibrary(string name,AnimationLibrary library)
    {
        if(name.Contains('/')||!_libraries.TryAdd(name,library))return Error.Failed;
        SyncLibraries();return Error.Ok;
    }
    public void RemoveAnimationLibrary(string name)
    {
        if(_libraries.Remove(name))SyncLibraries();
    }
    private void RefreshLibraries()
    {
        foreach(var (name,library) in _libraries)
            if(_versions.GetValueOrDefault(name)!=library.Revision){SyncLibraries();return;}
    }
    private void SyncLibraries()
    {
        _clips.Clear();_versions.Clear();
        foreach(var (name,library) in _libraries)
        {
            _versions.Add(name,library.Revision);
            foreach(string local in library.GetAnimationList())
                _clips.Add(name.Length==0?local:name+"/"+local,library.GetAnimation(local)!);
        }
        _libraryRevision++;AnimationListChanged?.Invoke();
    }
}

public class AnimationPlayer : AnimationMixer
{
    private double _position;
    private float _customSpeed=1;
    private bool _playing,_active;
    private string _assigned="";
    private long _playbackRevision;
    private readonly AnimationPose _pose=new();
    public string Autoplay {get;set;}="";
    public float SpeedScale {get;set;}=1;
    public string AssignedAnimation
    {
        get=>_assigned;
        set
        {
            long revision=_playbackRevision;
            bool exists=HasAnimation(value);
            if(revision!=_playbackRevision)return;
            if(!exists)throw new ArgumentException($"Unknown AnimationPlayer clip: {value}");
            if(_playing)Play(value);
            else {InvalidatePlayback();_assigned=value;_position=0;_active=true;}
        }
    }
    public string CurrentAnimation
    {
        get=>IsPlaying()?_assigned:"";
        set {if(value=="")Stop();else Play(value);}
    }
    public double CurrentAnimationLength=>Clips.TryGetValue(_assigned,out var clip)?clip.Length:0;
    public double CurrentAnimationPosition=>_position;
    public event Action<string>? AnimationStarted,CurrentAnimationChanged;
    public void BindClip(string name,Animation animation)
    {
        int split=name.LastIndexOf('/');
        string libraryName=split<0?"":name[..split],local=name[(split+1)..];
        var library=GetAnimationLibrary(libraryName);
        if(library is null){library=new();AddAnimationLibrary(libraryName,library);}
        if(library.AddAnimation(local,animation)!=Error.Ok)throw new ArgumentException($"Duplicate or invalid animation {name}");
    }
    internal override FrameWork InternalFrameWork=>_playing?AnimationFrameWork:FrameWork.None;
    internal override void UpdateInternalFrame(double delta,double rawDelta,bool physics)=>Advance(delta);
    public bool IsPlaying()=>_playing&&HasAnimation(_assigned);
    public float GetPlayingSpeed()=>IsPlaying()?SpeedScale*_customSpeed:0;
    public void Play(StringName name,double customBlend=-1,float customSpeed=1,bool fromEnd=false)=>Play(name.Value,customBlend,customSpeed,fromEnd);
    public void Play(string name="",double customBlend=-1,float customSpeed=1,bool fromEnd=false)
    {
        if(customBlend>0)throw new NotSupportedException("AnimationPlayer blending");
        if(name=="")name=_assigned;
        long revision=_playbackRevision;
        var clips=Clips;
        if(revision!=_playbackRevision)return;
        if(!clips.TryGetValue(name,out var clip))throw new ArgumentException($"Unknown AnimationPlayer clip: {name}");
        bool changed=_assigned!=name,wasPlaying=_playing&&clips.ContainsKey(_assigned);
        revision=InvalidatePlayback();
        _assigned=name;_customSpeed=customSpeed;_playing=true;_active=true;RefreshFrameUpdates();
        if(changed||(!fromEnd&&_position>=clip.Length)||(fromEnd&&_position<=0))_position=fromEnd?clip.Length:0;
        if(changed)CurrentAnimationChanged?.Invoke(name);
        if(revision==_playbackRevision&&(changed||!wasPlaying))AnimationStarted?.Invoke(name);
    }
    public void PlayBackwards(string name="",double customBlend=-1)=>Play(name,customBlend,-1,true);
    public void Pause(){InvalidatePlayback();_playing=false;RefreshFrameUpdates();}
    public void Stop(bool keepState=false)
    {
        long revision=_playbackRevision;
        var reset=_active&&!keepState?Clips.GetValueOrDefault(_assigned):null;
        if(revision!=_playbackRevision)return;
        revision=InvalidatePlayback();
        _position=0;_playing=false;_active=false;_customSpeed=1;RefreshFrameUpdates();
        if(reset is not null)Apply(reset);
        if(revision==_playbackRevision)CurrentAnimationChanged?.Invoke("");
    }
    public void Seek(double seconds,bool update=false,bool updateOnly=false)
    {
        long revision=_playbackRevision;
        var clip=Clips.GetValueOrDefault(_assigned);
        if(revision!=_playbackRevision||clip is null)return;
        InvalidatePlayback();
        _position=Math.Clamp(seconds,0,clip.Length);
        if(update)Apply(clip);
    }
    internal void StartIfAutomatic(){if(HasAnimation(Autoplay))Play(Autoplay);}
    public void Advance(double delta)
    {
        if(!_playing)return;
        long revision=_playbackRevision;
        var clip=Clips.GetValueOrDefault(_assigned);
        if(revision!=_playbackRevision)return;
        if(clip is null){Pause();return;}
        revision=InvalidatePlayback();
        double speed=SpeedScale*_customSpeed;
        double next=_position+delta*speed;
        bool finished=false;
        if((speed>0&&next>=clip.Length)||(speed<0&&next<=0))
        {
            if(clip.LoopMode==Animation.LoopModeEnum.Linear&&clip.Length>0)
                next=AnimationPose.PositiveModulo(next,clip.Length);
            else if(clip.LoopMode==Animation.LoopModeEnum.Pingpong&&clip.Length>0)
            {
                next=PingPongPosition(next,clip.Length,speed);
            }
            else {next=Math.Clamp(next,0,clip.Length);finished=true;}
        }
        _position=next;Apply(clip);
        if(finished&&revision==_playbackRevision){Pause();NotifyFinished(_assigned);}
    }
    private double PingPongPosition(double position,double length,double speed)
    {
        double period=2d*length,phase=AnimationPose.PositiveModulo(position,period);
        // At an exact endpoint, leave in the direction of the clip interior.
        bool mirror=phase>length;
        if(mirror||phase==length&&speed>0||phase==0&&speed<0)_customSpeed=-_customSpeed;
        return mirror?period-phase:phase;
    }
    private long InvalidatePlayback(){_pose.Invalidate();return ++_playbackRevision;}
    private protected override void OnPoseRootChanged()=>InvalidatePlayback();
    private void Apply(Animation clip)=>_pose.Apply(GetNode<Node>(RootNode.Length==0?".":RootNode),clip,_position);
}
