using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
foreach(var path in args)
{
    using var stream=File.OpenRead(path);
    using var pe=new PEReader(stream);
    var m=pe.GetMetadataReader();
    Console.WriteLine($"{Path.GetFileName(path)} bytes={stream.Length} types={m.TypeDefinitions.Count} methods={m.MethodDefinitions.Count}");
    foreach(var h in m.TypeDefinitions)
    {
        var t=m.GetTypeDefinition(h);
        var n=m.GetString(t.Name);
        if(n is "Tree" or "TreeItem" or "RichTextLabel" or "Label" or "OptionButton" or "Button" or "VideoStreamPlayer" or "SpinBox" or "FileDialog" or "LineEdit")
            Console.WriteLine($"{m.GetString(t.Namespace)}.{n} methods={t.GetMethods().Count}");
    }
}
