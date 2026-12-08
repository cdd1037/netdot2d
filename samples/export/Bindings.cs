using Godot;
using NetDot2D.Pack;

public partial class Export
{
    private static bool IsId(string s)=>s.Length>0 && (char.IsAsciiLetter(s[0])||s[0]=='_') &&
        s.All(c=>char.IsAsciiLetterOrDigit(c)||c=='_');
    private void WriteBindings()
    {
        using var writer=File.CreateText(Path.Combine(_out,"Bindings.g.cs"));
        writer.WriteLine("#nullable enable\nusing System.IO;\nusing Godot;\nusing NetDot2D.Pack;\nnamespace NetDot2D.Runtime;\ninternal static class Bindings {\n public static Node Create(NodeRecord r, Assets a) {\n switch(r.Script) {");
        foreach(var (script,fields) in _scripts)
        {
            writer.WriteLine($"case \"{script}\": {{ var n=new global::{string.Join('.',script.Split('.').Select(s=>"@"+s))}();");
            foreach(var (property,kind) in fields)
                writer.WriteLine(kind switch
                {
                    "Number"=>$" n.@{property}=r.Fields[\"{property}\"].Number;",
                    "String"=>$" n.@{property}=r.Fields[\"{property}\"].Text ?? string.Empty;",
                    "NodePath"=>$" n.@{property}=new NodePath(r.Fields[\"{property}\"].Text ?? string.Empty);",
                    "Scene"=>$" n.@{property}=r.Fields[\"{property}\"].Text is {{ }} path{property} ? GD.Load<PackedScene>(path{property})! : null!;",
                    _=>$" n.@{property}=a.Load(r.Fields[\"{property}\"].Asset);"
                });
            writer.WriteLine(" return n; }");
        }
        writer.WriteLine("default: throw new InvalidDataException(r.Name+\": unknown script \"+r.Script);\n }\n }\n}");
        if(_pressedBindings.Count==0)return;
        writer.WriteLine("internal static partial class SceneConnections { static partial void ConnectPacked(BaseButton source, Node dest, string method, ref bool connected) { switch(dest,method) {");
        int binding=0;
        foreach(var (script,method) in _pressedBindings)
        {
            string qualified="global::"+string.Join('.',script.Split('.').Select(s=>"@"+s));
            writer.WriteLine($"case ({qualified} target, \"{method}\"): source.Pressed += () => CallPressed{binding++}(target); connected=true; break;");
        }
        writer.WriteLine("}}");
        binding=0;
        foreach(var (script,method) in _pressedBindings)
        {
            string qualified="global::"+string.Join('.',script.Split('.').Select(s=>"@"+s));
            writer.WriteLine($"[System.Runtime.CompilerServices.UnsafeAccessor(System.Runtime.CompilerServices.UnsafeAccessorKind.Method,Name=\"{method}\")] private static extern void CallPressed{binding++}({qualified} target);");
        }
        writer.WriteLine("}");
    }
}
