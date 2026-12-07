using Godot;

namespace Demo.Expedition;

internal readonly record struct Checkpoint(int X,int Y,bool Found,int Speed)
{
    internal static readonly Checkpoint Initial=new(48,64,false,80);
}
internal static class ExpeditionSave
{
    internal static bool ResumeRequested;
    private static string PathName=>ProjectSettings.GlobalizePath("user://signal-trail/checkpoint.txt");
    internal static bool TryRead(out Checkpoint result)
    {
        result=Checkpoint.Initial;
        string path=PathName;
        if(!File.Exists(path))return false;
        var fields=File.ReadAllText(path).TrimEnd('\n','\r').Split('|');
        if(fields.Length!=5||fields[0]!="1"||!int.TryParse(fields[1],out int x)||!int.TryParse(fields[2],out int y)||
           fields[3] is not ("0" or "1")||!int.TryParse(fields[4],out int speed)||
           x is <16 or >368||y is <16 or >240||speed is <40 or >120)return false;
        result=new(x,y,fields[3]=="1",speed);
        return true;
    }
    internal static void Write(Checkpoint save)
    {
        string path=PathName;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp=path+".new";
        File.WriteAllText(temp,FormattableString.Invariant($"1|{save.X}|{save.Y}|{(save.Found?1:0)}|{save.Speed}\n"));
        File.Move(temp,path,true);
    }
}
