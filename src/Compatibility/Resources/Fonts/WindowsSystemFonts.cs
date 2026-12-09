using System.Buffers.Binary;
using System.Text;

namespace Godot;

internal static partial class SystemFontCatalog
{
    private static void DiscoverWindows(Dictionary<string,List<Face>> families)
    {
        string system = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        string user = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Microsoft","Windows","Fonts");
        foreach (var directory in new[]{system,user})
        {
            if (!Directory.Exists(directory)) continue;
            foreach (var path in Directory.EnumerateFiles(directory))
            {
                if (Path.GetExtension(path).ToLowerInvariant() is not (".ttf" or ".otf" or ".ttc" or ".otc")) continue;
                try
                {
                    using var file = File.OpenRead(path);
                    ReadFontFile(file,path,families);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
    }

    private static ushort U16(ReadOnlySpan<byte> bytes,int at)=>BinaryPrimitives.ReadUInt16BigEndian(bytes[at..]);
    private static uint U32(ReadOnlySpan<byte> bytes,int at)=>BinaryPrimitives.ReadUInt32BigEndian(bytes[at..]);

    private static void ReadFontFile(FileStream file,string path,Dictionary<string,List<Face>> families)
    {
        Span<byte> header = stackalloc byte[12];
        file.ReadExactly(header);
        if (!header[..4].SequenceEqual("ttcf"u8))
        {
            ReadFontFace(file,path,0,0,families);
            return;
        }

        uint count = U32(header,8);
        if (count is <1 or >64) return;
        Span<byte> offsets = stackalloc byte[(int)count*4];
        file.ReadExactly(offsets);
        for (int i=0;i<count;i++) ReadFontFace(file,path,i,U32(offsets,i*4),families);
    }

    private static void ReadFontFace(FileStream file,string path,int index,uint offset,Dictionary<string,List<Face>> families)
    {
        Span<byte> header = stackalloc byte[12];
        file.Position=offset;
        file.ReadExactly(header);
        int count=U16(header,4);
        if (count is <1 or >256) return;
        Span<byte> tables=stackalloc byte[count*16];
        file.ReadExactly(tables);
        byte[]? names=null;
        int weight=80,slant=0,width=100;
        Span<byte> style=stackalloc byte[64];
        for (int i=0;i<tables.Length;i+=16)
        {
            var table=tables.Slice(i,16);
            uint start=U32(table,8),length=U32(table,12);
            if ((long)start+length>file.Length) continue;
            if (table[..4].SequenceEqual("name"u8)&&length is >=6 and <=1024*1024)
            {
                file.Position=start;
                names=new byte[(int)length];
                file.ReadExactly(names);
            }
            if (table[..4].SequenceEqual("OS/2"u8)&&length>=64)
            {
                file.Position=start;
                file.ReadExactly(style);
                weight=U16(style,4) switch { <=300=>50,>=700=>200,_=>80 };
                slant=(U16(style,62)&1)!=0?100:0;
                width=U16(style,6) switch { 1=>50,2=>63,3=>75,4=>87,6=>113,7=>125,8=>150,9=>200,_=>100 };
            }
        }
        if (names is null) return;
        int nameCount=U16(names,2),storage=U16(names,4);
        if (6+12*nameCount>names.Length||storage<6+12*nameCount||storage>names.Length) return;
        var face=new Face(path,index,weight,slant,width);
        for (int i=0;i<nameCount;i++)
        {
            var record=names.AsSpan(6+i*12,12);
            if (U16(record,0) is not (0 or 3)||U16(record,6) is not (1 or 16)) continue;
            int length=U16(record,8),start=storage+U16(record,10);
            if (length==0||length%2!=0||start+length>names.Length) continue;
            string family=Encoding.BigEndianUnicode.GetString(names.AsSpan(start,length)).Trim();
            if (family.Length==0||family.Contains('\0')) continue;
            if (!families.TryGetValue(family,out var list)) families.Add(family,list=[]);
            if (!list.Contains(face)) list.Add(face);
        }
    }
}
