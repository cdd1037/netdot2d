namespace Godot;

public class AnimationRootNode : GodotObject;
public class AnimationNodeAnimation : AnimationRootNode
{
    public StringName Animation {get;set;}
}

public class AnimationNodeStateMachineTransition : GodotObject
{
    public enum SwitchModeEnum { Immediate,Sync,AtEnd }
    public enum AdvanceModeEnum { Disabled,Enabled,Auto }
    public SwitchModeEnum SwitchMode {get;set;}
    public AdvanceModeEnum AdvanceMode {get;set;}=AdvanceModeEnum.Enabled;
    public bool Reset {get;set;}=true;
    public int Priority {get;set;}=1;
}

public class AnimationNodeStateMachine : AnimationRootNode
{
    internal sealed record Edge(string From,string To,AnimationNodeStateMachineTransition Rule);
    internal readonly Dictionary<string,AnimationNodeAnimation> States=new(StringComparer.Ordinal);
    internal readonly List<Edge> Transitions=[];
    private readonly Dictionary<string,Vector2> _positions=new(StringComparer.Ordinal);
    public void AddNode(StringName name,AnimationNodeAnimation node,Vector2 position=default)
    {
        if(name.Value is "" or "Start" or "End"||!States.TryAdd(name.Value,node))
            throw new ArgumentException($"invalid or duplicate state {name}");
        SetNodePosition(name,position);
    }
    public void SetNodePosition(StringName state,Vector2 position)=>_positions[state.Value]=position;
    public Vector2 GetNodePosition(StringName state)=>_positions.GetValueOrDefault(state.Value);
    internal bool Known(string name)=>name is "Start" or "End"||States.ContainsKey(name);
    public void AddTransition(StringName from,StringName to,AnimationNodeStateMachineTransition transition)
    {
        if(!Known(from.Value)||!Known(to.Value)||from==to||Transitions.Any(e=>e.From==from.Value&&e.To==to.Value))
            throw new ArgumentException($"invalid animation transition {from} -> {to}");
        Transitions.Add(new(from.Value,to.Value,transition));
    }
}

public sealed class AnimationNodeStateMachinePlayback : GodotObject
{
    internal string? Requested;
    internal string Current="Start";
    internal bool Restart,TeleportReset=true;
    private bool _playing=true;
    internal event Action? PlayingChanged,Interrupted;
    internal bool Playing {get=>_playing;set{if(_playing!=value){_playing=value;PlayingChanged?.Invoke();}}}
    internal double Position,Length;
    internal void Reset()
    {
        Current="Start";Position=0;Length=0;Playing=true;Requested=null;Restart=false;TeleportReset=true;
    }
    public StringName GetCurrentNode()=>Current;
    public double GetCurrentPlayPosition()=>Position;
    public double GetCurrentLength()=>Length;
    public bool IsPlaying()=>Playing;
    public void Travel(StringName toNode,bool resetOnTeleport=true)
    {Interrupted?.Invoke();Requested=toNode.Value;TeleportReset=resetOnTeleport;Restart=false;Playing=true;}
    public void Start(StringName node,bool reset=true)
    {Interrupted?.Invoke();Requested=node.Value;TeleportReset=reset;Restart=true;Playing=true;}
    public void Stop(){Interrupted?.Invoke();Playing=false;Requested=null;}
}

public class AnimationTree : AnimationMixer
{
    private readonly AnimationNodeStateMachinePlayback _playback=new();
    private readonly AnimationPose _pose=new();
    private AnimationRootNode? _treeRoot;
    private AnimationPlayer? _source;
    private readonly Dictionary<string,Animation> _clips=new(StringComparer.Ordinal);
    private bool _seekPending=true,_sourceUpdatePending;
    private bool _active=true;
    private long _advanceRevision;
    public bool Active {get=>_active;set{if(_active!=value){InvalidateAdvance();_active=value;RefreshFrameUpdates();}}}
    public AnimationTree()
    {
        _playback.PlayingChanged+=RefreshFrameUpdates;
        _playback.Interrupted+=InvalidateAdvance;
    }
    private void InvalidateAdvance(){_advanceRevision++;_pose.Invalidate();}
    private protected override void OnPoseRootChanged()=>InvalidateAdvance();
    internal override FrameWork InternalFrameWork=>Active&&_playback.Playing&&_treeRoot is AnimationNodeStateMachine
        ?AnimationFrameWork:FrameWork.None;
    internal override void UpdateInternalFrame(double delta,double rawDelta,bool physics)=>Advance(delta);
    private string _animPlayer="";
    public string AnimPlayer {get=>_animPlayer;set{if(_animPlayer!=value){InvalidateAdvance();_animPlayer=value;}}}
    public AnimationRootNode? TreeRoot
    {
        get=>_treeRoot;
        set {if(_treeRoot!=value){InvalidateAdvance();_treeRoot=value;_playback.Reset();_seekPending=true;RefreshFrameUpdates();}}
    }
    public Variant Get(string path)=>path=="parameters/playback"?_playback:default;
    public override void _EnterTree()=>BindSource(GetNodeOrNull<AnimationPlayer>(AnimPlayer));
    public override void _ExitTree()=>BindSource(null);
    private void BindSource(AnimationPlayer? source)
    {
        if(_source==source)return;
        if(_source is {} old)
        {
            old.AnimationListChanged-=QueueSourceUpdate;
            old.PoseRootChanged-=InvalidateAdvance;
        }
        _source=source;
        if(_source is {} now)
        {
            now.AnimationListChanged+=QueueSourceUpdate;
            now.PoseRootChanged+=InvalidateAdvance;
        }
        TakeSnapshot();
    }
    private void TakeSnapshot()
    {
        InvalidateAdvance();
        long revision=_advanceRevision;
        var source=_source;
        string[] names=source?.GetAnimationList()??[];
        if(revision!=_advanceRevision)return;
        _clips.Clear();
        foreach(string name in names)_clips.Add(name,source!.GetAnimation(name));
    }
    private void QueueSourceUpdate()
    {
        // AnimationTree's link to AnimationPlayer's library list is deferred. A manual advance
        // in the library-changing callback still uses the old snapshots until the event loop drains.
        if(Tree is not {} tree){TakeSnapshot();return;}
        if(_sourceUpdatePending)return;
        _sourceUpdatePending=true;
        tree.Defer(()=>
        {
            _sourceUpdatePending=false;
            if(tree==Tree)TakeSnapshot();
        });
    }
    public void Advance(double delta)
    {
        if(!Active||!_playback.Playing||_treeRoot is not AnimationNodeStateMachine machine||
            GetNodeOrNull<AnimationPlayer>(AnimPlayer) is not {} source)return;
        if(!double.IsFinite(delta)||delta<0)throw new ArgumentOutOfRangeException(nameof(delta));
        BindSource(source);
        if(!Active||!_playback.Playing||machine!=_treeRoot||source!=GetNodeOrNull<AnimationPlayer>(AnimPlayer))return;
        long revision=++_advanceRevision;
        _pose.Invalidate();
        _=source.LibraryRevision; // Probe mutable installed libraries and queue snapshot updates when needed.
        if(revision!=_advanceRevision)return;
        if(_playback.Requested is {} request&&!machine.Known(request)){_playback.Requested=null;_playback.Restart=false;}
        if(_playback.Restart&&_playback.Requested is {} restart)
        {
            Enter(restart,_playback.TeleportReset?0:_playback.Position);
            _playback.Requested=null;_playback.Restart=false;
        }
        if(_playback.Current=="Start")
        {
            if(FirstAuto("Start",true) is {} initial)Enter(initial.To,0);
            else if(_playback.Requested is {} direct){Enter(direct,0);_playback.Requested=null;}
        }

        // Godot evaluates the current state's pose before processing outgoing edges. A newly
        // entered state consumes its first evaluation seeking to the entry time, not advancing.
        string state=_playback.Current;
        var current=Clip(state);
        double end=current?.Length??0;
        double next=_playback.Position+(_seekPending?0:delta);
        bool crossedEnd=end>0&&next>=end;
        bool finished=crossedEnd&&current?.LoopMode==Animation.LoopModeEnum.None&&_playback.Position<end;
        double time=end==0?0:current?.LoopMode switch
        {
            Animation.LoopModeEnum.Linear=>AnimationPose.PositiveModulo(next,end),
            Animation.LoopModeEnum.Pingpong=>AnimationPose.PositiveModulo(next,end*2),
            _=>Math.Min(next,end)
        };
        // Publish the position before callbacks so a nested advance cannot
        // finish the same interval again. Never write old state after a callback.
        _seekPending=false;
        _playback.Position=time;_playback.Length=end;
        if(finished)
        {
            NotifyFinished(machine.States[state].Animation.Value);
            if(revision!=_advanceRevision)return;
        }
        Sample(current,current?.LoopMode==Animation.LoopModeEnum.Pingpong&&time>end?2*end-time:time);
        if(revision!=_advanceRevision)return;

        // Travel can cross multiple immediate edges in one tick. At-end edges still wait for the
        // traversed state's running clip, and every cycle is bounded by the number of states.
        for(int guard=0;_playback.Playing&&guard<machine.States.Count+2;guard++)
        {
            state=_playback.Current;
            if(_playback.Requested==state)_playback.Requested=null;
            var edge=_playback.Requested is {} destination?Route(machine,state,destination):FirstAuto(state,false);
            if(edge is null)
            {
                if(_playback.Requested is {} teleport)
                {
                    Enter(teleport,_playback.TeleportReset?0:_playback.Position);
                    _playback.Requested=null;
                }
                break;
            }
            var rule=edge.Rule;
            if(rule.SwitchMode==AnimationNodeStateMachineTransition.SwitchModeEnum.AtEnd&&_playback.Length>0&&!crossedEnd)
                break;
            Move(edge,rule,_playback.Position);
            crossedEnd=false;
            if(_playback.Requested is null)break;
        }
        if(_playback.Current=="End")_playback.Playing=false;

        Animation? Clip(string name)=>machine.States.TryGetValue(name,out var node)?_clips.GetValueOrDefault(node.Animation.Value):null;
        void Sample(Animation? clip,double position)
        {
            if(clip is not null)_pose.Apply(
                source.GetNodeOrNull<Node>(source.RootNode.Length==0?".":source.RootNode)??GetNode<Node>(RootNode.Length==0?".":RootNode),
                clip,position);
        }
        AnimationNodeStateMachine.Edge? FirstAuto(string from,bool immediate)
        {
            AnimationNodeStateMachine.Edge? best=null;
            foreach(var candidate in machine.Transitions)
                if(candidate.From==from&&candidate.Rule.AdvanceMode==AnimationNodeStateMachineTransition.AdvanceModeEnum.Auto&&
                    (!immediate||candidate.Rule.SwitchMode!=AnimationNodeStateMachineTransition.SwitchModeEnum.AtEnd)&&
                    (best is null||candidate.Rule.Priority<best.Rule.Priority))
                    best=candidate;
            return best;
        }
        void Enter(string name,double time)
        {
            _playback.Current=name;_playback.Length=Clip(name)?.Length??0;_seekPending=true;
            _playback.Position=Math.Clamp(time,0,_playback.Length);
            if(name=="End")_playback.Playing=false;
        }
        void Move(AnimationNodeStateMachine.Edge transition,AnimationNodeStateMachineTransition how,double time)
        {
            Enter(transition.To,!how.Reset||how.SwitchMode==AnimationNodeStateMachineTransition.SwitchModeEnum.Sync?time:0);
            if(_playback.Current==_playback.Requested)_playback.Requested=null;
        }
    }

    private static AnimationNodeStateMachine.Edge? Route(AnimationNodeStateMachine graph,string from,string to)
    {
        foreach(var direct in graph.Transitions)
            if(direct.From==from&&direct.To==to&&direct.Rule.AdvanceMode!=AnimationNodeStateMachineTransition.AdvanceModeEnum.Disabled)
                return direct;
        var paths=new PriorityQueue<(string Node,AnimationNodeStateMachine.Edge? First),(float Cost,int Order)>();
        var seen=new HashSet<string>(StringComparer.Ordinal);int order=0;
        paths.Enqueue((from,null),(0,order++));
        while(paths.TryDequeue(out var path,out var rank))
        {
            if(!seen.Add(path.Node))continue;
            if(path.Node==to)return path.First;
            foreach(var next in graph.Transitions)
            {
                if(next.From!=path.Node||next.Rule.AdvanceMode==AnimationNodeStateMachineTransition.AdvanceModeEnum.Disabled||seen.Contains(next.To))continue;
                float distance=graph.GetNodePosition(next.From).DistanceTo(graph.GetNodePosition(next.To));
                paths.Enqueue((next.To,path.First??next),(rank.Cost+distance*Math.Max(0,next.Rule.Priority),order++));
            }
        }
        return null;
    }
}
