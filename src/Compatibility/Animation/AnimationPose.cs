namespace Godot;

internal sealed class AnimationPose
{
    private Node? _root;
    private Animation? _clip;
    private long _revision=-1;
    private long _evaluation;
    private int _trackCount;
    private readonly List<(Action<object?> Set,Animation.ValueTrack Track)> _bindings=[];

    internal void Invalidate()=>_evaluation++;

    public void Apply(Node root,Animation clip,double time)
    {
        long evaluation=++_evaluation;
        if(root!=_root||clip!=_clip||_revision!=(root.Tree?.Revision??-1)||_trackCount!=clip.Tracks.Count)
        {
            _root=root;_clip=clip;_revision=root.Tree?.Revision??-1;_trackCount=clip.Tracks.Count;
            _bindings.Clear();
            foreach(var track in clip.Tracks)
            {
                var target=root.GetNode<Node>(track.Target.Length==0?".":track.Target);
                _bindings.Add((Accessor(target,track.Property),track));
            }
        }
        foreach(var (set,track) in _bindings)
        {
            var keys=track.Keys;
            if(keys.Length==0)continue;
            int left=0,right=keys.Length-1;
            while(left<right)
            {
                int mid=(left+right+1)/2;
                if(keys[mid].Time<=time)left=mid;else right=mid-1;
            }
            var a=keys[left];var b=keys[Math.Min(left+1,keys.Length-1)];
            double sample=time;
            if(track.Wrap&&clip.LoopMode==Animation.LoopModeEnum.Linear&&keys.Length>1&&
                (time<keys[0].Time||time>keys[^1].Time))
            {
                a=keys[^1];b=keys[0] with {Time=keys[0].Time+clip.Length};
                if(time<keys[0].Time)sample+=clip.Length;
            }
            float amount=track.Step||a.Time==b.Time?0:Ease((float)Math.Clamp((sample-a.Time)/(b.Time-a.Time),0,1),a.Ease);
            float x=Lerp(a.X,b.X,amount),y=Lerp(a.Y,b.Y,amount);
            set(track.Kind switch
            {
                Animation.ValueKind.Vector=>new Vector2(x,y),
                Animation.ValueKind.Color=>new Color(x,y,Lerp(a.Z,b.Z,amount),Lerp(a.W,b.W,amount)),
                Animation.ValueKind.Boolean=>a.X!=0,
                Animation.ValueKind.Integer=>(int)MathF.Round(x,MidpointRounding.AwayFromZero),
                Animation.ValueKind.Texture=>a.Texture,
                _=>x
            });
            // A setter can change playback without evaluating another pose. A
            // superseded evaluation must not write any remaining tracks.
            if(evaluation!=_evaluation)return;
        }
    }
    private static float Lerp(float a,float b,float t)=>a+(b-a)*t;
    internal static double PositiveModulo(double n,double length)
    {
        var remainder=n%length;
        return remainder<0?(remainder+length)%length:remainder;
    }
    private static float Ease(float sample,float curve)
    {
        if(curve>0)return curve<1?1-MathF.Pow(1-sample,1/curve):MathF.Pow(sample,curve);
        if(curve<0)return sample<.5f?MathF.Pow(sample*2,-curve)*.5f:(1-MathF.Pow(1-(sample-.5f)*2,-curve))*.5f+.5f;
        return 0;
    }
    private static Action<object?> Accessor(Node target,string property)
    {
        string[] parts=property.Split(':');
        if(parts.Length is <1 or >2)throw new NotSupportedException($"animation property {property}");
        string part=parts[0],component=parts.Length==2?parts[1]:"";
        if(target is CanvasItem item)
        {
            if(part is "modulate" or "self_modulate")
            {
                bool self=part=="self_modulate";
                return value=>
                {
                    var current=self?item.SelfModulate:item.Modulate;
                    var color=component switch {
                        "a"=>new(current.R,current.G,current.B,(float)value!),
                        "b"=>new(current.R,current.G,(float)value!,current.A),
                        "g"=>new(current.R,(float)value!,current.B,current.A),
                        "r"=>new((float)value!,current.G,current.B,current.A),
                        ""=>(Color)value!,_=>throw new NotSupportedException($"animation color component {component}")
                    };
                    if(self)item.SelfModulate=color;else item.Modulate=color;
                };
            }
            if(part=="visible"&&component=="")return value=>item.Visible=(bool)value!;
        }
        if(target is Sprite2D sprite)
        {
            if(part=="texture"&&component=="")return value=>sprite.Texture=(Texture2D?)value;
            if(part=="frame"&&component=="")return value=>sprite.Frame=(int)value!;
            if(part=="offset")return VectorProperty(()=>sprite.Offset,v=>sprite.Offset=v);
        }
        if(target is Control c)
        {
            if(part=="position")return VectorProperty(()=>c.Position,v=>c.Position=v);
            if(part=="scale")return VectorProperty(()=>c.Scale,v=>c.Scale=v);
            if(part=="size")return VectorProperty(()=>c.Size,v=>c.Size=v);
            if(part=="pivot_offset")return VectorProperty(()=>c.PivotOffset,v=>c.PivotOffset=v);
            if(part=="rotation"&&component=="")return v=>c.Rotation=(float)v!;
        }
        var (_,set)=PropertyTweener.Access(target,property);return v=>set(v!);
        Action<object?> VectorProperty(Func<Vector2> get,Action<Vector2> set)=>component switch
        {
            ""=>value=>set((Vector2)value!),
            "x"=>value=>set(new((float)value!,get().Y)),
            "y"=>value=>set(new(get().X,(float)value!)),
            _=>throw new NotSupportedException($"animation vector component {component}")
        };
    }
}

public static partial class Mathf
{
    public static int Clamp(int value,int min,int max)=>Math.Clamp(value,min,max);
    public static float Clamp(float value,float min,float max)=>Math.Clamp(value,min,max);
}
