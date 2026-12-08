using Godot;
using Slim2D.Pack;

namespace Slim2D.Runner;

internal sealed unsafe partial class Assets
{
    private readonly Dictionary<SpriteAnimationRecord,SpriteFrames> _animationFrames=new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string,AnimationLibrary> _namedAnimations=new(StringComparer.Ordinal);
    public AnimationLibrary? LoadNamedAnimation(IReadOnlyDictionary<string,AnimationLibraryRecord>? libraries,string path)
    {
        if(!PackResourcePath.IsAnimationLibrary(path))return null;
        if(!_overlayAnimationNames.TryGetValue(path,out var packed)&&(libraries is null||!libraries.TryGetValue(path,out packed)))return null;
        if(_namedAnimations.TryGetValue(path,out var library))return library;
        library=BuildLibrary(packed,path);
        _namedAnimations.Add(path,library);
        return library;
    }
    public void BindAnimationPlayer(AnimationPlayer player,AnimationPlayerRecord data,IReadOnlyDictionary<string,AnimationLibraryRecord>? bank)
    {
        player.RootNode=data.Root;player.Autoplay=data.Autoplay;player.SpeedScale=data.Speed;
        player.CallbackModeProcess=(AnimationMixer.AnimationCallbackModeProcess)data.Process;
        if(data.Libraries is {} libraries)
        {
            foreach(var item in libraries)
            {
                var library=item switch
                {
                    {Path:{} path,Inline:null}=>LoadNamedAnimation(bank,path),
                    {Path:null,Inline:{} inline}=>BuildLibrary(inline,""),
                    _=>null
                };
                if(library is null||player.AddAnimationLibrary(item.Name,library)!=Error.Ok)
                    throw new InvalidDataException("invalid animation player library "+item.Name);
            }
        }
        foreach(var clip in data.Clips)player.BindClip(clip.Name,BuildClip(clip));
    }
    private AnimationLibrary BuildLibrary(AnimationLibraryRecord data,string path)
    {
        var library=new AnimationLibrary{ResourcePath=path};
        foreach(var clip in data.Clips)
            if(library.AddAnimation(clip.Name,BuildClip(clip))!=Error.Ok)
                throw new InvalidDataException("invalid animation library clip "+clip.Name);
        return library;
    }
    private Animation BuildClip(TrackClipRecord clip)
    {
        if(!double.IsFinite(clip.Length)||clip.Length<=0||clip.Loop is <0 or >2)
            throw new InvalidDataException("invalid animation clip");
        var animation=new Animation{Length=clip.Length,LoopMode=(Animation.LoopModeEnum)clip.Loop};
        foreach(var track in clip.Tracks)
        {
            var kind=track.Vector?Animation.ValueKind.Vector:(Animation.ValueKind)track.Kind;
            animation.BindTrack(track.Target,track.Property,track.Nearest,kind,
                track.Keys.Select(k=>new Animation.Key(k.Time,k.X,k.Y,k.Z,k.W,k.Ease,Load(k.Texture))).ToArray(),track.Wrap);
        }
        return animation;
    }
    public static void BindAnimationTree(AnimationTree tree,AnimationTreeRecord data)
    {
        if(data.Process is <0 or >2)throw new InvalidDataException("invalid animation tree process mode");
        var machine=new AnimationNodeStateMachine();
        machine.SetNodePosition("Start",new(data.StartX,data.StartY));machine.SetNodePosition("End",new(data.EndX,data.EndY));
        foreach(var state in data.States)machine.AddNode(state.Name,new(){Animation=state.Clip},new(state.X,state.Y));
        foreach(var edge in data.Transitions)
        {
            if(edge.Switch is <0 or >2||edge.Advance is <0 or >2)throw new InvalidDataException("invalid animation state transition");
            machine.AddTransition(edge.From,edge.To,new()
            {
                SwitchMode=(AnimationNodeStateMachineTransition.SwitchModeEnum)edge.Switch,
                AdvanceMode=(AnimationNodeStateMachineTransition.AdvanceModeEnum)edge.Advance,
                Reset=edge.Reset,Priority=edge.Priority
            });
        }
        tree.RootNode=data.Root;tree.AnimPlayer=data.Player;tree.TreeRoot=machine;tree.Active=data.Active;
        tree.CallbackModeProcess=(AnimationMixer.AnimationCallbackModeProcess)data.Process;
    }
    public void BindAnimation(AnimatedSprite2D sprite,SpriteAnimationRecord data)
    {
        if(data.Clips.Length>0)
        {
            if(!_animationFrames.TryGetValue(data,out var frames))
            {
                frames=new();
                frames.RemoveAnimation("default");
                foreach(var clip in data.Clips)
                {
                    if(clip.Loop is <0 or >2)throw new InvalidDataException("unknown animation loop");
                    frames.AddAnimation(clip.Name);frames.SetAnimationSpeed(clip.Name,clip.Fps);
                    frames.SetAnimationLoopMode(clip.Name,(SpriteFrames.LoopMode)clip.Loop);
                    foreach(var frame in clip.Frames)frames.AddFrame(clip.Name,Load(frame.Texture),frame.Duration);
                }
                _animationFrames.Add(data,frames);
            }
            sprite.SpriteFrames=frames;
            if(frames.HasAnimation(data.Animation))sprite.Animation=data.Animation;
        }
        sprite.Autoplay=data.Autoplay;sprite.SetFrameAndProgress(data.Frame,data.Progress);sprite.SpeedScale=data.Speed;
        sprite.Centered=data.Centered;sprite.Offset=new(data.OffsetX,data.OffsetY);sprite.FlipH=data.FlipX;
        sprite.FlipV=data.FlipY;sprite.Visible=data.Visible;
    }
}
