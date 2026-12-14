using System;
using Godot;

public partial class Probe:Node2D
{
    private int _frames,_stop;
    private TileMapLayer _away=null!;
    public override void _Ready()
    {
        _stop=int.Parse(OS.GetCmdlineUserArgs()[0]);
        _away=GetNode<TileMapLayer>("Away");
        _away.SetCell(new(1,0),3,new Vector2I(1,0));
        var map=GetNode<TileMapLayer>("Layer");
        if(map.GetUsedCells().Count!=4||map.GetCellSourceId(new(-17,0))!=3||
           map.GetCellAlternativeTile(new(-16,0))!=4096||
           map.LocalToMap(new Vector2(-.01f,-.01f))!=new Vector2I(-1,-1))
            throw new Exception("TileMapLayer lost signed positions or orientation");
        var script=GetNode<TileMapLayer>("ScriptLayer");
        // Unused base and alternatives remain available to scenes that paint cells at runtime.
        script.SetCell(new(-17,0),3,new Vector2I(1,0));
        script.SetCell(new(-16,0),3,new Vector2I(0,0),2|16384|4096);
        script.SetCell(new(0,0),3,new Vector2I(0,0),16384);
        script.EraseCell(new(-17,0));
        if(script.GetCellSourceId(new(-17,0))!=-1||script.GetCellAlternativeTile(new(0,0))!=16384)
            throw new Exception("TileMapLayer C# cell state differs from authored cells");
    }

    public override void _Process(double delta)
    {
        ++_frames;
        if(_frames==10)_away.Position=new(44,24);
        if(_frames==12)
        {
            RemoveChild(_away);
            _away.EraseCell(new(1,0));
            _away.Position=new(44,24);
            AddChild(_away);
        }
        if(_frames>=_stop)GetTree()!.Quit();
    }
}
