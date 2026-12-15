using System.Buffers.Binary;
using NetDot2D.Pack;
using NetDot2D.Runtime;

internal static partial class UnitChecks
{
    private static void PackArchiveCodec()
    {
        var tmp=Directory.CreateTempSubdirectory("netdot-archive-");
        try
        {
            string source=Directory.CreateDirectory(Path.Combine(tmp.FullName,"loose")).FullName;
            File.WriteAllBytes(Path.Combine(source,PackBinary.SceneFileName),[13,14,15]);
            Directory.CreateDirectory(Path.Combine(source,"video"));
            File.WriteAllBytes(Path.Combine(source,"video","一.ogv"),[1,2,3,4]);
            File.WriteAllBytes(Path.Combine(source,"video","二.ogv"),[42,43]);
            File.WriteAllBytes(Path.Combine(source,"zero"),[]);
            string output=Path.Combine(tmp.FullName,PackArchive.DefaultFileName), repeat=Path.Combine(tmp.FullName,"repeat.ndpack");
            PackArchive.Write(source,output);
            PackArchive.Write(source,repeat);
            byte[] bytes=File.ReadAllBytes(output);
            Check(bytes.SequenceEqual(File.ReadAllBytes(repeat)),"deterministic archive bytes");
            var archive=PackArchive.Read(output);
            using(var a=archive.Open("video/一.ogv"))
            using(var b=archive.Open("video/二.ogv"))
            {
                byte[] dst=new byte[12];
                Check(a.Length==4&&a.ReadByte()==1&&b.ReadByte()==42,"independent archive cursors");
                Check(a.Seek(-2,SeekOrigin.End)==2&&a.Read(dst)==2&&dst[0]==3&&dst[1]==4&&a.ReadByte()==-1,
                    "read cannot cross into adjacent archived asset");
                try { a.Seek(1,SeekOrigin.End); throw new InvalidOperationException("out-of-range archive seek succeeded"); }
                catch(IOException) { }
            }
            var resource=PackArchive.ReadEmbedded(()=>new MemoryStream(bytes,writable:false));
            Check(resource.Path is null,"manifest resources do not have a physical path");
            using(var a=resource.Open("video/一.ogv"))
            using(var b=resource.Open("video/二.ogv"))
                Check(a.ReadByte()==1&&b.ReadByte()==42&&a.Seek(-1,SeekOrigin.End)==3&&a.ReadByte()==4&&a.ReadByte()==-1,
                    "embedded resources keep independent bounded cursors");
            Check(LaunchOptions.Parse([],tmp.FullName).Pack==output,
                "default launch selects the adjacent archive when there is no manifest resource");
            Check(LaunchOptions.Parse([],tmp.FullName,hasEmbeddedPack:true).Pack==LaunchOptions.EmbeddedPack,
                "manifest pack wins over an adjacent archive");
            Check(LaunchOptions.Parse([output],tmp.FullName,hasEmbeddedPack:true).Pack==output,
                "explicit pack overrides manifest resource");
            Check(LaunchOptions.Parse(["capture","-","out"],tmp.FullName,hasEmbeddedPack:true).Pack==LaunchOptions.EmbeddedPack,
                "capture can select the manifest pack");
            using(var zero=archive.Open("zero"))
                Check(zero.Length==0&&zero.ReadByte()==-1,"empty archive entry");
            Check(!archive.TryGet("../missing",out _),"archive lookup does not traverse paths");
            var loose = new PackFiles(source);
            foreach (string key in new[] { "../scene.ndb", "/scene.ndb", @"video\..\zero", "video//zero", "video/./zero", "bad\0name" })
            {
                Reject(() => loose.Open(key), "invalid loose pack path");
                Check(!archive.TryGet(key, out _), "invalid archive path");
            }
            using (var slice = resource.Open("video/一.ogv"))
            {
                ReadBytes(slice);
                long start = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 1024; ++i) ReadBytes(slice);
                long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
                Check(allocated == 0, $"ReadByte allocated {allocated} B on an embedded entry");
            }
            static void ReadBytes(Stream slice)
            {
                slice.Position = 0;
                for (int n = 1; n <= 4; n++) Check(slice.ReadByte() == n, "embedded byte reads");
                Check(slice.ReadByte() == -1 && slice.Position == 4, "bounded byte reads stop at EOF");
            }
            string malformed=Path.Combine(tmp.FullName,"bad.ndpack");
            int index=checked((int)BinaryPrimitives.ReadInt64LittleEndian(bytes.AsSpan(12)));
            byte[] changed=(byte[])bytes.Clone();
            BinaryPrimitives.WriteInt64LittleEndian(changed.AsSpan(index+4),21);
            File.WriteAllBytes(malformed,changed);
            Reject(()=>PackArchive.Read(malformed),"invalid archived data offset");
            changed=(byte[])bytes.Clone();
            BinaryPrimitives.WriteInt64LittleEndian(changed.AsSpan(index+12),long.MaxValue);
            File.WriteAllBytes(malformed,changed);
            Reject(()=>PackArchive.Read(malformed),"archive entry crosses index");
            File.WriteAllBytes(malformed,bytes[..^1]);
            Reject(() => PackArchive.Read(malformed), "truncated archive");
            changed = (byte[])bytes.Clone();
            changed[index + 20] = 0xff;
            Reject(() => PackArchive.ReadEmbedded(() => new MemoryStream(changed)), "invalid UTF-8 in index");
            for (int length = 0; length < 20; length++)
                Reject(() => PackArchive.ReadEmbedded(() => new MemoryStream(bytes, 0, length)), "truncated header");
            Console.WriteLine("PASS single-file resource archive index, independent bounded readers and malformed entries");
        }
        finally { tmp.Delete(true); }
    }
}
