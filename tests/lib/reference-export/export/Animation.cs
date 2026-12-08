using Godot;
using NetDot2D.Pack;

public partial class Export
{
    private static bool IsAnimationLibraryPath(string path)=>PackResourcePath.IsAnimationLibrary(path);
    private void AddNamedLibrary(string path,AnimationLibrary library)
    {
        if(!_animationLibraries.ContainsKey(path))_animationLibraries.Add(path,ReadAnimationLibrary(library,path));
    }
    private AnimationPlayerRecord ReadAnimationPlayer(AnimationPlayer player,string here)
    {
        var bindings=new List<AnimationLibraryBinding>();
        foreach(var name in player.GetAnimationLibraryList())
        {
            var library=player.GetAnimationLibrary(name);
            string path=library.ResourcePath;
            if(IsAnimationLibraryPath(path)){AddNamedLibrary(path,library);bindings.Add(new(name,path,null));}
            else bindings.Add(new(name,null,ReadAnimationLibrary(library,here+":"+name)));
        }
        return new(player.RootNode.ToString(),player.Autoplay,player.SpeedScale,(int)player.CallbackModeProcess,[],bindings.ToArray());
    }
    private AnimationLibraryRecord ReadAnimationLibrary(AnimationLibrary library,string here)
    {
        if(library.ResourceLocalToScene)throw new InvalidDataException($"{here}: scene-local animation libraries are unsupported");
        var clips=new List<TrackClipRecord>();
        foreach(var name in library.GetAnimationList())
        {
            var animation=library.GetAnimation(name);
            if(!double.IsFinite(animation.Length)||animation.Length<=0)
                throw new InvalidDataException($"{here}:{name}: invalid animation duration");
            var tracks=new List<ValueTrackRecord>();
            for(int i=0;i<animation.GetTrackCount();i++)
            {
                if(!animation.TrackIsEnabled(i))continue;
                string path=animation.TrackGetPath(i).ToString(),location=$"{here}:{name}:{path}";
                string[] parts=path.Split(':',2);
                string property=parts.Length>1?parts[1]:"";
                string[] components=property.Split(':');
                string prop=components[0];
                string component=components.Length==2?components[1]:"";
                int kind=(prop,component) switch
                {
                    ("position" or "global_position" or "scale" or "offset" or "size" or "pivot_offset","")=>1,
                    ("position" or "global_position" or "scale" or "offset" or "size" or "pivot_offset","x" or "y")=>0,
                    ("rotation" or "rotation_degrees" or "skew","")=>0,
                    ("modulate" or "self_modulate","")=>2,
                    ("modulate" or "self_modulate","r" or "g" or "b" or "a")=>0,
                    ("visible","")=>3,("frame","")=>4,("texture","")=>5,
                    _=>-1
                };
                var inter=animation.TrackGetInterpolationType(i);
                if(animation.TrackGetType(i)!=Animation.TrackType.Value||kind<0||components.Length>2||
                    inter is not (Animation.InterpolationType.Linear or Animation.InterpolationType.Nearest))
                    throw new InvalidDataException($"{location}: unsupported animation track type, interpolation or property");
                var update=animation.ValueTrackGetUpdateMode(i);
                if(update is not (Animation.UpdateMode.Continuous or Animation.UpdateMode.Discrete))
                    throw new InvalidDataException($"{location}: unsupported value-track update mode");
                var keys=new TrackKeyRecord[animation.TrackGetKeyCount(i)];
                for(int k=0;k<keys.Length;k++)
                {
                    double time=animation.TrackGetKeyTime(i,k);
                    float ease=animation.TrackGetKeyTransition(i,k);
                    var value=animation.TrackGetKeyValue(i,k);
                    keys[k]=kind switch
                    {
                        0 or 4 when value.VariantType is Variant.Type.Float or Variant.Type.Int=>new(time,value.AsSingle(),0,Ease:ease),
                        1 when value.VariantType==Variant.Type.Vector2=>new(time,value.AsVector2().X,value.AsVector2().Y,Ease:ease),
                        2 when value.VariantType==Variant.Type.Color=>new(time,value.AsColor().R,value.AsColor().G,value.AsColor().B,value.AsColor().A,ease),
                        3 when value.VariantType==Variant.Type.Bool=>new(time,value.AsBool()?1:0,0),
                        5 when value.VariantType==Variant.Type.Nil||value.AsGodotObject() is Texture2D=>new(time,0,0,Texture:Asset(value.AsGodotObject() as Texture2D,location,true)),
                        _=>throw new InvalidDataException($"{location}: wrong key value type {value.VariantType}")
                    };
                }
                tracks.Add(new(parts[0],property,inter==Animation.InterpolationType.Nearest||update==Animation.UpdateMode.Discrete,kind==1,keys,kind,
                    animation.TrackGetInterpolationLoopWrap(i)));
            }
            clips.Add(new(name,animation.Length,(int)animation.LoopMode,tracks.ToArray()));
        }
        return new(clips.ToArray());
    }
    private static AnimationTreeRecord ReadAnimationTree(AnimationTree tree,string here)
    {
        if(tree.TreeRoot is not AnimationNodeStateMachine machine||
            machine.StateMachineType!=AnimationNodeStateMachine.StateMachineTypeEnum.Root||
            string.IsNullOrEmpty(tree.AnimPlayer.ToString()))
            throw new InvalidDataException($"{here}: only AnimationTree root state machines driving an AnimationPlayer are supported");
        var states=new List<AnimationStateRecord>();
        foreach(var entry in machine.GetNodeList())
        {
            string name=entry.ToString();
            if(name is "Start" or "End")continue;
            if(machine.GetNode(entry) is not AnimationNodeAnimation node||node.UseCustomTimeline||
                node.PlayMode!=AnimationNodeAnimation.PlayModeEnum.Forward)
                throw new InvalidDataException($"{here}:{name}: expected a forward animation state without custom timeline");
            var at=machine.GetNodePosition(name);states.Add(new(name,node.Animation,at.X,at.Y));
        }
        var transitions=new List<AnimationTransitionRecord>();
        for(int i=0;i<machine.GetTransitionCount();i++)
        {
            var t=machine.GetTransition(i);
            if(t.XfadeTime!=0||!string.IsNullOrEmpty(t.AdvanceCondition.ToString())||!string.IsNullOrEmpty(t.AdvanceExpression))
                throw new InvalidDataException($"{here}: crossfade and conditional state transitions are unsupported");
            transitions.Add(new(machine.GetTransitionFrom(i),machine.GetTransitionTo(i),(int)t.SwitchMode,(int)t.AdvanceMode,t.Reset,t.Priority));
        }
        var start=machine.GetNodePosition("Start");var end=machine.GetNodePosition("End");
        return new(tree.RootNode.ToString(),tree.AnimPlayer.ToString(),tree.Active,(int)tree.CallbackModeProcess,states.ToArray(),transitions.ToArray(),
            start.X,start.Y,end.X,end.Y);
    }
    private SpriteAnimationRecord ReadAnimation(AnimatedSprite2D sprite,string here)
    {
        if(sprite.SpriteFrames?.ResourceLocalToScene==true)
            throw new InvalidDataException($"{here}: per-scene mutable SpriteFrames is unsupported");
        var frames=sprite.SpriteFrames;
        var clips=new List<AnimationClipRecord>();
        if(frames is not null)
        foreach(var name in frames.GetAnimationNames())
        {
            var images=new AnimationFrameRecord[frames.GetFrameCount(name)];
            for(int i=0;i<images.Length;i++)
                images[i]=new(Asset(frames.GetFrameTexture(name,i),$"{here}:{name}[{i}]",true),frames.GetFrameDuration(name,i));
            clips.Add(new(name,frames.GetAnimationSpeed(name),(int)frames.GetAnimationLoopMode(name),images));
        }
        return new(sprite.Animation,sprite.Autoplay,sprite.Frame,sprite.FrameProgress,sprite.SpeedScale,
            sprite.Centered,sprite.Offset.X,sprite.Offset.Y,sprite.FlipH,sprite.FlipV,sprite.Visible,clips.ToArray());
    }
}
