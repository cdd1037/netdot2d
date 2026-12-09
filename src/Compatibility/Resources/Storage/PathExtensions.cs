namespace Godot;

public static class StringExtensions
{
    public static string PathJoin(this string path,string file)
    {
        if(path.Length==0||file.Length==0)return path+file;
        return path.EndsWith('/')||path.EndsWith('\\')?path+file:path+"/"+file;
    }

    public static string GetBaseDir(this string path)
    {
        int slash=Math.Max(path.LastIndexOf('/'),path.LastIndexOf('\\'));
        if(slash<0)return "";
        if(slash==0||(slash==2&&path[1]==':')||(slash>=2&&path.AsSpan(slash-2,3).SequenceEqual("://")))
            return path[..(slash+1)];
        return path[..slash];
    }
}
