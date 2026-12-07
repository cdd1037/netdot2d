using Godot;
using Slim2D.Pack;

namespace Slim2D.Runner;

internal sealed unsafe partial class Assets
{
    private readonly Dictionary<SpriteAnimationRecord,SpriteFrames> _animationFrames=new(ReferenceEqualityComparer.Instance);
    public static void BindAnimationPlayer(AnimationPlayer player,AnimationPlayerRecord data)
    {
        player.RootNode=data.Root;player.Autoplay=data.Autoplay;player.SpeedScale=data.Speed;
        player.CallbackModeProcess=(AnimationMixer.AnimationCallbackModeProcess)data.Process;
        foreach(var clip in data.Clips)
        {
            var animation=new Animation{Length=clip.Length,LoopMode=(Animation.LoopModeEnum)clip.Loop};
            foreach(var track in clip.Tracks)animation.BindTrack(track.Target,track.Property,track.Nearest,track.Vector,
                track.Keys.Select(k=>new Animation.Key(k.Time,k.X,k.Y)).ToArray());
            player.BindClip(clip.Name,animation);
        }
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
