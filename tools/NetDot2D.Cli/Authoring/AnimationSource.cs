using Godot;
using NetDot2D.Pack;

namespace NetDot2D.Cli.Authoring;

internal sealed partial class SourceExporter
{
    private readonly Dictionary<string,AnimationClipRecord[]> _frameSets=new(StringComparer.Ordinal);
    private readonly Dictionary<string,AnimationLibraryRecord> _animationLibraries=new(StringComparer.Ordinal);

    private static Value? PopAnimation(Dictionary<string,AuthoredValue> properties,string key)=>
        properties.Remove(key,out var value)?value.Value:null;
    private static Dictionary<string,Value> AnimationMap(Value value)=>
        value.Data as Dictionary<string,Value>??throw value.Error("expected a dictionary");
    private static Value[] AnimationArray(Value value)=>value.Data switch
    {
        Value[] array=>array,
        Call { Name:"PackedFloat32Array" or "PackedFloat64Array" } packed=>packed.Args,
        _=>throw value.Error("expected an animation array")
    };
    private static TValue AnimationEnum<TValue>(Value? value,int fallback,int max,Func<int,TValue> make)
    {
        int n=value?.Int()??fallback;
        return n>=0&&n<=max?make(n):throw value!.Error("unsupported animation mode");
    }
    private static void RequireSharedAnimation(Section resource)
    {
        if(resource.Properties.GetValueOrDefault("resource_local_to_scene") is {} local&&local.Bool())
            throw local.Error("scene-local animation resources are not supported");
    }

    private SpriteAnimationRecord ReadSpriteAnimation(Dictionary<string,AuthoredValue> properties,bool visible)
    {
        Value? Get(string key)=>PopAnimation(properties,key);
        string? id=null;
        AnimationClipRecord[] clips=[];
        if(properties.Remove("sprite_frames",out var reference)&&reference.Value.Data is not null)
        {
            var (resource,doc)=Resource(reference,"SpriteFrames");
            RequireSharedAnimation(resource);
            id=resource.At;
            if(!_frameSets.TryGetValue(id,out clips!))
            {
                clips=resource.Properties.GetValueOrDefault("animations") is {} data
                    ?AnimationArray(data).Select(value=>ReadFrameClip(value,doc)).ToArray()
                    :[new("default",5,1,[])];
                if(clips.Select(x=>x.Name).Distinct(StringComparer.Ordinal).Count()!=clips.Length)
                    throw reference.Value.Error("duplicate SpriteFrames animation");
                _frameSets.Add(id,clips);
            }
        }

        var offset=Get("offset")?.AsCall("Vector2",2).Args;
        return new(Get("animation")?.Text()??"default",Get("autoplay")?.Text()??"",
            Get("frame")?.Int()??0,Get("frame_progress")?.Float()??0,Get("speed_scale")?.Float()??1,
            Get("centered")?.Bool()??true,offset?[0].Float()??0,offset?[1].Float()??0,
            Get("flip_h")?.Bool()??false,Get("flip_v")?.Bool()??false,visible,clips,id);
    }

    private AnimationClipRecord ReadFrameClip(Value at,TextScene doc)
    {
        var data=AnimationMap(at);
        string name=data.GetValueOrDefault("name")?.Text()??throw at.Error("SpriteFrames animation needs a name");
        double fps=data.GetValueOrDefault("speed")?.Number()??5;
        if(name.Length==0||fps<0)throw at.Error("invalid SpriteFrames animation name or speed");
        var loop=data.GetValueOrDefault("loop");
        int mode=loop?.Data is bool b?(b?1:0):AnimationEnum(loop,1,2,x=>x);
        var frames=data.GetValueOrDefault("frames") is {} items
            ?AnimationArray(items).Select(item=>ReadSpriteFrame(item,doc)).ToArray():[];
        return new(name,fps,mode,frames);
    }

    private AnimationFrameRecord ReadSpriteFrame(Value item,TextScene doc)
    {
        var data=AnimationMap(item);
        float duration=data.GetValueOrDefault("duration")?.Float()??1;
        if(duration<=0)throw item.Error("frame duration must be positive");
        if(data.GetValueOrDefault("texture") is not {Data:not null} texture)return new(null,duration);
        var reference=new AuthoredValue(texture,doc);
        if(texture.Data is Call {Name:"ExtResource"}&&External(reference) is {} path&&PackResourcePath.IsTexture(path))
            return new(Texture(path),duration);
        var (atlas,atlasDoc)=Resource(reference,"AtlasTexture");
        var a=atlas.Properties;
        var source=a.GetValueOrDefault("atlas");
        string? asset=source is {Data:not null}?SourceTrackTexture(source,atlasDoc):null;
        float[] Rect(string key)=>a.GetValueOrDefault(key) is {} val
            ?val.AsCall("Rect2",4).Args.Select(x=>x.Float()).ToArray():[0,0,0,0];
        return new(asset,duration,Rect("region"),Rect("margin"),a.GetValueOrDefault("filter_clip")?.Bool()??false);
    }

    private string? SourceTrackTexture(Value value,TextScene doc)
    {
        if(value.Data is null)return null;
        string path=External(new(value,doc));
        return PackResourcePath.IsTexture(path)?Texture(path):throw value.Error("expected a source texture");
    }

    private AnimationPlayerRecord ReadAnimationPlayer(Dictionary<string,AuthoredValue> properties)
    {
        var libraries=new List<AnimationLibraryBinding>();
        var names=new HashSet<string>(StringComparer.Ordinal);
        if(properties.Remove("libraries",out var bulk))
            foreach(var (name,value) in AnimationMap(bulk.Value))
                Add(name,new(value,bulk.Document));
        foreach(var key in properties.Keys.Where(k=>k.StartsWith("libraries/",StringComparison.Ordinal)).ToArray())
        {
            var binding=properties[key];
            properties.Remove(key);
            Add(key["libraries/".Length..],binding);
        }

        var root=PopAnimation(properties,"root_node")?.AsCall("NodePath",1).Args[0].Text()??"..";
        var autoplay=PopAnimation(properties,"autoplay")?.Text()??"";
        var speed=PopAnimation(properties,"speed_scale")?.Float()??1;
        var callback=PopAnimation(properties,"callback_mode_process");
        var legacy=PopAnimation(properties,"playback_process_mode");
        int process=AnimationEnum(callback??legacy,1,2,x=>x);
        return new(root,autoplay,speed,process,[],libraries.Count==0?null:libraries.ToArray());

        void Add(string name,AuthoredValue reference)
        {
            if(!names.Add(name))throw reference.Value.Error("duplicate animation library "+name);
            string? path=reference.Value.Data is Call {Name:"ExtResource"}?External(reference):null;
            if(path is not null&&_animationLibraries.ContainsKey(path)){libraries.Add(new(name,path,null));return;}
            var (library,doc)=Resource(reference,"AnimationLibrary");
            RequireSharedAnimation(library);
            var entries=library.Properties.GetValueOrDefault("_data");
            var record=new AnimationLibraryRecord(entries is null?[]:AnimationMap(entries)
                .Select(entry=>ReadAnimationClip(entry.Key,new(entry.Value,doc))).ToArray());
            if(path is not null)_animationLibraries.Add(path,record);
            libraries.Add(new(name,path,path is null?record:null));
        }
    }

    private TrackClipRecord ReadAnimationClip(string name,AuthoredValue reference)
    {
        var (resource,doc)=Resource(reference,"Animation");
        RequireSharedAnimation(resource);
        var properties=resource.Properties;
        double length=properties.GetValueOrDefault("length")?.Number()??1;
        if(length<=0)throw reference.Value.Error("animation length must be positive");
        int loop=AnimationEnum(properties.GetValueOrDefault("loop_mode"),0,2,x=>x);
        var tracks=new List<ValueTrackRecord>();
        for(int i=0;properties.TryGetValue($"tracks/{i}/type",out var type);i++)
        {
            Value? Get(string key)=>properties.GetValueOrDefault($"tracks/{i}/{key}");
            if(Get("enabled")?.Bool()==false)continue;
            if(type.Text()!="value")throw type.Error("only value animation tracks are supported");
            var at=Get("path")??throw type.Error("animation track needs a path");
            var path=at.AsCall("NodePath",1).Args[0].Text();
            int split=path.IndexOf(':');
            if(split<0)throw at.Error("animation track needs a property path");
            string target=path[..split], property=path[(split+1)..];
            var kind=TrackKind(property,at);
            bool nearest=AnimationEnum(Get("interp"),1,1,i=>i==0);
            bool wrap=Get("loop_wrap")?.Bool()??true;
            var keyData=Get("keys")??throw type.Error("animation track needs keys");
            var keys=AnimationMap(keyData);
            nearest|=AnimationEnum(keys.GetValueOrDefault("update"),0,1,i=>i==1)||
                kind is Animation.ValueKind.Boolean or Animation.ValueKind.Texture;
            var times=GetArray("times");
            var values=GetArray("values");
            var transitions=GetArray("transitions");
            if(times.Length!=values.Length||(transitions.Length!=0&&transitions.Length!=times.Length))
                throw keyData.Error("animation key arrays have different lengths");
            var result=new TrackKeyRecord[times.Length];
            for(int k=0;k<times.Length;k++)
            {
                double time=times[k].Number();
                if(time<0||(k>0&&time<=result[k-1].Time))throw times[k].Error("animation key times must be nonnegative and ordered");
                var value=values[k];
                float ease=transitions.Length==0?1:transitions[k].Float();
                result[k]=kind switch
                {
                    Animation.ValueKind.Vector=>Components("Vector2",2),
                    Animation.ValueKind.Color=>Components("Color",4),
                    Animation.ValueKind.Boolean=>new(time,value.Bool()?1:0,0,Ease:ease),
                    Animation.ValueKind.Texture=>new(time,0,0,Ease:ease,Texture:SourceTrackTexture(value,doc)),
                    Animation.ValueKind.Integer=>new(time,value.Int(),0,Ease:ease),
                    _=>new(time,value.Float(),0,Ease:ease)
                };
                TrackKeyRecord Components(string ctor,int count)
                {
                    var c=value.AsCall(ctor,count).Args;
                    return new(time,c[0].Float(),c[1].Float(),count==4?c[2].Float():0,count==4?c[3].Float():0,ease);
                }
            }
            tracks.Add(new(target,property,nearest,kind==Animation.ValueKind.Vector,result,(int)kind,wrap));

            Value[] GetArray(string key)=>keys.GetValueOrDefault(key) is {} value?AnimationArray(value):[];
        }
        return new(name,length,loop,tracks.ToArray());
    }

    private static Animation.ValueKind TrackKind(string property,Value at)
    {
        string[] parts=property.Split(':');
        string key=parts[0], component=parts.Length==2?parts[1]:"";
        if(parts.Length<=2&&(parts.Length==1||component.Length>0))
        {
            if(key is "position" or "scale" or "size" or "pivot_offset" or "offset")
            {
                if(component=="")return Animation.ValueKind.Vector;
                if(component is "x" or "y")return Animation.ValueKind.Scalar;
            }
            if(key is "modulate" or "self_modulate")
            {
                if(component=="")return Animation.ValueKind.Color;
                if(component is "r" or "g" or "b" or "a")return Animation.ValueKind.Scalar;
            }
            if(component=="")
            {
                if(key is "rotation" or "rotation_degrees" or "progress" or "progress_ratio" or "h_offset" or "v_offset")return Animation.ValueKind.Scalar;
                if(key=="visible")return Animation.ValueKind.Boolean;
                if(key=="frame")return Animation.ValueKind.Integer;
                if(key=="texture")return Animation.ValueKind.Texture;
            }
        }
        throw at.Error($"unsupported animation property {property}");
    }
}
