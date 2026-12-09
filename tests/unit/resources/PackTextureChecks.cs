using System.Buffers.Binary;
using NetDot2D.Pack;

internal static partial class UnitChecks
{
    private static void PackTextureCodec()
    {
        byte[] rgba=[10,20,30,40,50,60,70,80];
        byte[] bytes=PackTexture.Encode(2,1,rgba);
        Check(bytes.AsSpan(0,8).SequenceEqual(new byte[]{2,0,0,0,1,0,0,0})&&
            bytes.AsSpan(8).SequenceEqual(rgba),"packed RGBA wire format");
        using var stream=new MemoryStream(bytes);
        Check(PackTexture.ReadHeader(stream,out int width,out int height)==8&&width==2&&height==1&&
            stream.Position==8,"packed texture payload position");
        byte[] swapped=(byte[])bytes.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(swapped,1);
        BinaryPrimitives.WriteInt32LittleEndian(swapped.AsSpan(4),2);
        using var taller=new MemoryStream(swapped);
        Check(PackTexture.ReadHeader(taller,out width,out height)==8&&width==1&&height==2,"intact portrait texture");
        byte[] badWidth=(byte[])bytes.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(badWidth,4097);
        foreach(var invalid in new[]{bytes[..7],bytes[..^1],bytes.Concat(new byte[]{0}).ToArray(),badWidth})
        {
            using var bad=new MemoryStream(invalid);
            try
            {
                PackTexture.ReadHeader(bad,out _,out _);
                throw new InvalidOperationException("invalid packed RGBA accepted");
            }
            catch(InvalidDataException){}
        }
        Check(PackTexture.IsKey(new string('a',64)+PackTexture.Suffix)&&
            !PackTexture.IsKey(new string('A',64)+PackTexture.Suffix)&&
            !PackTexture.IsKey("../"+new string('a',61)+PackTexture.Suffix),"packed texture keys");
        foreach(var name in new[]{"tile.png","icon.SVG","photo.jpg","photo.JPEG","poster.WeBp"})
            Check(PackResourcePath.IsTexture("res://images/"+name),"named texture allows "+name);
        foreach(var path in new[]{"res://../tile.jpg","res://images//icon.svg","res://images/tile.webp.import","res://icon.gif","user://tile.png"})
            Check(!PackResourcePath.IsTexture(path),"reject unsupported named texture path "+path);
        Console.WriteLine("PASS packed RGBA format, dimensions and malformed payloads");
    }
}
