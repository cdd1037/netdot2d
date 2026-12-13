using System.Buffers.Binary;
using System.Globalization;
using Godot;
using NetDot2D.Pack;

namespace NetDot2D.Cli.Authoring;

internal sealed partial class SourceExporter
{
    private readonly Dictionary<Section,(Vector2I Size, TileRecord[] Tiles)> _tileSets=new(ReferenceEqualityComparer.Instance);

    private TileMapRecord ReadTileMap(AuthoredValue? tileSet,Value? data,bool enabled,bool visible)
    {
        byte[] bytes=ReadTileBytes(data);
        if(bytes.Length!=0&&(bytes.Length<2||BinaryPrimitives.ReadUInt16LittleEndian(bytes)!=0||(bytes.Length-2)%12!=0))
            throw data!.Error("unsupported TileMapLayer tile_map_data format");
        int count=bytes.Length<2?0:(bytes.Length-2)/12;
        if(count>2_000_000)throw data!.Error("TileMapLayer exceeds two million cells");
        if(tileSet is null||tileSet.Value.Data is null)
        {
            if(count!=0)throw data!.Error("TileMapLayer has occupied cells but no TileSet");
            return new(0,0,enabled,visible,[],[]);
        }

        var (resource,document)=Resource(tileSet,"TileSet");
        if(!_tileSets.TryGetValue(resource,out var common))
            _tileSets.Add(resource,common=ReadTileSet(resource,document));
        var (size,tiles)=common;
        if(count==0)return new(size.X,size.Y,enabled,visible,tiles,[]);
        List<TileRecord> oriented=[..tiles];
        Dictionary<(int Source,int X,int Y,int Alt),int> ids=new(tiles.Length);
        for(int i=0;i<tiles.Length;i++)
        {
            var tile=tiles[i];
            ids.Add((tile.Source,tile.AtlasX,tile.AtlasY,tile.Alternate),i);
        }
        int[] cells=new int[count*3];
        HashSet<Vector2I> seen=new(count);
        for(int i=0;i<count;i++)
        {
            var record=bytes.AsSpan(2+12*i,12);
            var pos=new Vector2I(BinaryPrimitives.ReadInt16LittleEndian(record),BinaryPrimitives.ReadInt16LittleEndian(record[2..]));
            if(!seen.Add(pos))throw data!.Error($"duplicate tile cell at {pos}");
            int source=ReadU16(record,4),x=ReadU16(record,6),y=ReadU16(record,8),alt=ReadU16(record,10);
            var key=(source,x,y,alt);
            if(!ids.TryGetValue(key,out int index))
            {
                const int H=4096,V=8192,T=16384;
                if(!ids.TryGetValue((source,x,y,alt&~(H|V|T)),out int baseIndex))
                    throw data!.Error($"undefined atlas tile ({source}, {x}, {y}, {alt}) at {pos}");
                var tile=tiles[baseIndex];
                bool transposed=(alt&T)!=0;
                bool transpose=tile.Transpose!=transposed;
                if(transpose&&size.X!=size.Y)throw data!.Error("transposed atlas tiles require square cells");
                index=oriented.Count;
                ids.Add(key,index);
                oriented.Add(tile with
                {
                    Alternate=alt, Transpose=transpose,
                    FlipX=((alt&H)!=0)!=(transposed?tile.FlipY:tile.FlipX),
                    FlipY=((alt&V)!=0)!=(transposed?tile.FlipX:tile.FlipY),
                });
            }
            cells[i*3]=pos.X;cells[i*3+1]=pos.Y;cells[i*3+2]=index;
        }
        return new(size.X,size.Y,enabled,visible,oriented.ToArray(),cells);
    }

    private static int ReadU16(ReadOnlySpan<byte> data,int offset)=>BinaryPrimitives.ReadUInt16LittleEndian(data[offset..]);

    private static byte[] ReadTileBytes(Value? data)
    {
        if(data is null)return [];
        if(data.Data is not Call {Name:"PackedByteArray"} bytes)
            throw data.Error("expected PackedByteArray for tile_map_data");
        if(bytes.Args is [{Data:string encoded}])
        {
            if(encoded.Length>32_000_004)throw data.Error("TileMapLayer exceeds two million cells");
            try{return Convert.FromBase64String(encoded);}
            catch(FormatException){throw data.Error("invalid base64 tile_map_data");}
        }
        if(bytes.Args.Length>24_000_002)throw data.Error("TileMapLayer exceeds two million cells");
        byte[] result=new byte[bytes.Args.Length];
        for(int i=0;i<result.Length;i++)
        {
            var input=bytes.Args[i];
            int value=input.Int();
            if((uint)value>255)throw input.Error("tile_map_data byte outside 0..255");
            result[i]=(byte)value;
        }
        return result;
    }

    private (Vector2I,TileRecord[]) ReadTileSet(Section set,TextScene document)
    {
        var size=TileVector(set.Properties.GetValueOrDefault("tile_size"),new(16,16));
        if(size.X<=0||size.Y<=0)throw new InvalidDataException($"{set.At}: invalid TileSet tile_size");
        List<TileRecord> tiles=[];
        foreach(var (key,value) in set.Properties)
        {
            if(key=="tile_size"||key is "resource_name" or "resource_local_to_scene" or "metadata/_edit_lock_")continue;
            if(key is "tile_shape" or "tile_layout" or "tile_offset_axis")
            {
                if(value.Int()!=0)throw value.Error("only orthogonal TileSet grids are supported");
                continue;
            }
            if(!key.StartsWith("sources/",StringComparison.Ordinal)||!TileNumber(key.AsSpan(8),ushort.MaxValue-1,out int id))
                throw value.Error($"unsupported TileSet property {key}");
            var (atlas,doc)=Resource(new(value,document),"TileSetAtlasSource");
            ReadTileAtlas(atlas,doc,id,size,tiles);
        }
        return (size,tiles.ToArray());
    }

    private void ReadTileAtlas(Section atlas,TextScene document,int source,Vector2I size,List<TileRecord> output)
    {
        var props=atlas.Properties;
        var region=TileVector(props.GetValueOrDefault("texture_region_size"),new(16,16));
        var margins=TileVector(props.GetValueOrDefault("margins"));
        var separation=TileVector(props.GetValueOrDefault("separation"));
        if(region!=size||margins.X<0||margins.Y<0||separation.X<0||separation.Y<0)
            throw new InvalidDataException($"{atlas.At}: expected cell-sized atlas regions with nonnegative margins and separation");
        if(!props.TryGetValue("texture",out var texture)||texture.Data is null)
            throw new InvalidDataException($"{atlas.At}: TileSetAtlasSource requires a texture");
        var texturePath=External(new(texture,document));
        var asset=Texture(texturePath,out var imageSize);
        Dictionary<Vector2I,Dictionary<string,Value>> groups=[];
        foreach(var (key,value) in props)
        {
            if(key is "texture" or "texture_region_size" or "margins" or "separation" or "use_texture_padding" or "resource_name" or "resource_local_to_scene")continue;
            int colon=key.IndexOf(':'),slash=key.IndexOf('/');
            if(colon<1||slash<=colon+1||!TileNumber(key.AsSpan(0,colon),ushort.MaxValue-1,out int x)||
                !TileNumber(key.AsSpan(colon+1,slash-colon-1),ushort.MaxValue-1,out int y))
                throw value.Error($"unsupported TileSetAtlasSource property {key}");
            var xy=new Vector2I(x,y);
            if(!groups.TryGetValue(xy,out var group))groups.Add(xy,group=new(StringComparer.Ordinal));
            group.Add(key[(slash+1)..],value);
        }

        foreach(var (coord,group) in groups)
        {
            if(!group.ContainsKey("0"))throw new InvalidDataException($"{atlas.At}: atlas tile {coord} has no base entry");
            if(TileVector(group.GetValueOrDefault("size_in_atlas"),Vector2I.One)!=Vector2I.One)
                throw new InvalidDataException($"{atlas.At}: multi-region atlas tile {coord} is not supported");
            int columns=group.GetValueOrDefault("animation_columns")?.Int()??0;
            var frameGap=TileVector(group.GetValueOrDefault("animation_separation"));
            double speed=group.GetValueOrDefault("animation_speed")?.Number()??1;
            int frameCount=group.GetValueOrDefault("animation_frames_count")?.Int()??1;
            if(columns<0||frameGap.X<0||frameGap.Y<0||speed<=0||frameCount is <1 or >4096||
               (group.GetValueOrDefault("animation_mode")?.Int()??0)!=0)
                throw new InvalidDataException($"{atlas.At}: invalid or randomized atlas animation {coord}");
            var durations=new Dictionary<int,double>();
            var alternatives=new SortedDictionary<int,int>(); // flags 1=H, 2=V, 4=transpose
            foreach(var (key,value) in group)
            {
                if(key is "size_in_atlas" or "animation_columns" or "animation_separation" or "animation_speed" or "animation_frames_count" or "animation_mode" or "next_alternative_id")continue;
                if(key.StartsWith("animation_frame_",StringComparison.Ordinal)&&key.EndsWith("/duration",StringComparison.Ordinal)&&
                    TileNumber(key.AsSpan(16,key.Length-25),4095,out int frame))
                {
                    double duration=value.Number();
                    if(duration<=0)throw value.Error("expected positive atlas animation duration");
                    durations.Add(frame,duration);frameCount=Math.Max(frameCount,frame+1);
                    continue;
                }
                int slash=key.IndexOf('/');
                if(!TileNumber(key.AsSpan(0,slash<0?key.Length:slash),4095,out int alt))
                    throw value.Error($"unsupported atlas tile property {key}");
                int bits=alternatives.GetValueOrDefault(alt);
                if(slash<0){_=value.Int();alternatives[alt]=bits;continue;}
                var property=key[(slash+1)..];
                int flag=property switch {"flip_h"=>1,"flip_v"=>2,"transpose"=>4,_=>0};
                if(flag!=0)alternatives[alt]=value.Bool()?bits|flag:bits&~flag;
                else if(property=="texture_origin" && TileVector(value)==Vector2I.Zero ||
                        property=="z_index" && value.Int()==0 || property=="material" && value.Data is null ||
                        property=="modulate" && Color(value).All(c=>c==1))
                    continue;
                else throw value.Error($"unsupported atlas tile property {property}");
            }
            Vector2I Origin(int frame)
            {
                long x=(long)coord.X+(frame%(columns>0?columns:4096))*(1L+frameGap.X);
                long y=(long)coord.Y+(columns>0?frame/columns:0)*(1L+frameGap.Y);
                long stepX=region.X+(long)separation.X,stepY=region.Y+(long)separation.Y;
                long maxX=imageSize.X-(long)size.X-margins.X,maxY=imageSize.Y-(long)size.Y-margins.Y;
                if(maxX<0||maxY<0||x>maxX/stepX||y>maxY/stepY)
                    throw new InvalidDataException($"{atlas.At}: atlas tile {coord}, frame {frame}, is outside the texture");
                return new((int)(margins.X+x*stepX),(int)(margins.Y+y*stepY));
            }
            var origin=Origin(0);
            TileFrameRecord[]? frames=null;
            if(frameCount>1)
            {
                frames=new TileFrameRecord[frameCount];
                double end=0;
                for(int frame=0;frame<frames.Length;frame++)
                {
                    var uv=Origin(frame);
                    double next=end+durations.GetValueOrDefault(frame,1)/speed;
                    if(!double.IsFinite(next)||next<=end)throw new InvalidDataException($"{atlas.At}: atlas animation duration is outside range");
                    frames[frame]=new(uv.X,uv.Y,end=next);
                }
            }
            foreach(var (alt,bits) in alternatives)
            {
                if((bits&4)!=0&&size.X!=size.Y)throw new InvalidDataException($"{atlas.At}: transposed atlas tiles require square cells");
                output.Add(new(asset,source,coord.X,coord.Y,alt,origin.X,origin.Y,(bits&1)!=0,(bits&2)!=0,frames,(bits&4)!=0));
            }
        }
    }

    private static Vector2I TileVector(Value? v,Vector2I fallback=default)
    {
        if(v is null)return fallback;
        var call=v.AsCall("Vector2i",2);
        return new(call.Args[0].Int(),call.Args[1].Int());
    }

    private static bool TileNumber(ReadOnlySpan<char> raw,int max,out int n)=>
        int.TryParse(raw,NumberStyles.None,CultureInfo.InvariantCulture,out n)&&n>=0&&n<=max;
}
