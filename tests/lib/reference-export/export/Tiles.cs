using Godot;
using NetDot2D.Pack;

public partial class Export
{
    private TileMapRecord ReadTiles(TileMapLayer layer,string path)
    {
        var map=layer.TileSet;
        var occupied=layer.GetUsedCells();
        if(map is null)
        {
            if(occupied.Count!=0)throw new InvalidDataException($"{path}: missing TileSet");
            return new(0,0,layer.Enabled,layer.Visible,[],[]);
        }
        if(map.TileShape!=TileSet.TileShapeEnum.Square)
            throw new InvalidDataException($"{path}: only orthogonal TileSet grids are supported");
        var size=map.TileSize;
        var defs=new List<TileRecord>();
        var lookup=new Dictionary<(int,Vector2I,int),int>();
        var atlases=new Dictionary<int,string>();
        var cells=new List<int>(checked(occupied.Count*3));
        bool AddDefinition(int source,TileSetAtlasSource atlas,Vector2I uv,int alt,TileData tile,
            bool flipX,bool flipY,bool transpose,string here,out int def)
        {
            var key=(source,uv,alt);
            if(lookup.TryGetValue(key,out def))return true;
            var region=atlas.GetTileTextureRegion(uv,0);
            if(region.Size!=size||
                tile.TextureOrigin!=Vector2I.Zero||tile.Transpose||transpose||
                tile.Material is not null||tile.ZIndex!=0||tile.Modulate!=Colors.White)return false;
            TileFrameRecord[]? frames=null;
            int count=atlas.GetTileAnimationFramesCount(uv);
            if(count>1)
            {
                if(atlas.GetTileAnimationMode(uv)!=TileSetAtlasSource.TileAnimationMode.Default)return false;
                double speed=atlas.GetTileAnimationSpeed(uv),end=0;
                if(speed<=0||!double.IsFinite(speed))return false;
                frames=new TileFrameRecord[count];
                for(int frame=0;frame<count;frame++)
                {
                    var rect=atlas.GetTileTextureRegion(uv,frame);
                    double duration=atlas.GetTileAnimationFrameDuration(uv,frame);
                    if(rect.Size!=size||duration<=0||!double.IsFinite(duration))return false;
                    end+=duration;
                    frames[frame]=new(rect.Position.X,rect.Position.Y,end/speed);
                }
            }
            if(!atlases.TryGetValue(source,out var asset))
            {
                asset=Asset(atlas.Texture,here)??throw new InvalidDataException($"{here}: missing atlas PNG");
                atlases.Add(source,asset);
            }
            lookup.Add(key,def=defs.Count);
            defs.Add(new(asset,source,uv.X,uv.Y,alt,region.Position.X,region.Position.Y,
                tile.FlipH!=flipX,tile.FlipV!=flipY,frames));
            return true;
        }
        foreach(var xy in occupied.OrderBy(p=>p.Y).ThenBy(p=>p.X))
        {
            int source=layer.GetCellSourceId(xy),alt=layer.GetCellAlternativeTile(xy);
            var uv=layer.GetCellAtlasCoords(xy);
            string here=$"{path}: cell {xy}";
            if(!map.HasSource(source)||map.GetSource(source) is not TileSetAtlasSource atlas||
                !atlas.HasTile(uv)||layer.GetCellTileData(xy) is not {} tile)
                throw new InvalidDataException($"{here}: only atlas tiles are supported");
            if(!AddDefinition(source,atlas,uv,alt,tile,layer.IsCellFlippedH(xy),layer.IsCellFlippedV(xy),layer.IsCellTransposed(xy),here,out int def))
                throw new InvalidDataException($"{here}: requires a cell-sized tile with default origin, material, modulation and Z, without transpose or random animation start");
            cells.Add(xy.X);cells.Add(xy.Y);cells.Add(def);
        }
        // Include compatible atlas definitions for cells created after the scene loads.
        for(int i=0;i<map.GetSourceCount();i++)
        {
            var source=map.GetSourceId(i);
            if(map.GetSource(source) is not TileSetAtlasSource atlas)continue;
            for(int j=0;j<atlas.GetTilesCount();j++)
            {
                var uv=atlas.GetTileId(j);
                for(int k=0;k<atlas.GetAlternativeTilesCount(uv);k++)
                {
                    int alt=atlas.GetAlternativeTileId(uv,k);
                    if(atlas.GetTileData(uv,alt) is {} tile)
                        AddDefinition(source,atlas,uv,alt,tile,false,false,false,path,out _);
                }
            }
        }
        return new(size.X,size.Y,layer.Enabled,layer.Visible,defs.ToArray(),cells.ToArray());
    }
}
