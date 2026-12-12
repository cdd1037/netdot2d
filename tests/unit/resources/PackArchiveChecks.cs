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
            string output=Path.Combine(tmp.FullName,"game.ndpack"), repeat=Path.Combine(tmp.FullName,"repeat.ndpack");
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
            Check(LaunchOptions.Parse([],tmp.FullName,hasEmbeddedPack:true).Pack==LaunchOptions.EmbeddedPack,
                "manifest pack wins over an adjacent archive");
            Check(LaunchOptions.Parse([output],tmp.FullName,hasEmbeddedPack:true).Pack==output,
                "explicit pack overrides manifest resource");
            Check(LaunchOptions.Parse(["capture","-","out"],tmp.FullName,hasEmbeddedPack:true).Pack==LaunchOptions.EmbeddedPack,
                "capture can select the manifest pack");
            using(var zero=archive.Open("zero"))
                Check(zero.Length==0&&zero.ReadByte()==-1,"empty archive entry");
            Check(!archive.TryGet("../missing",out _),"archive lookup does not traverse paths");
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
            try { PackArchive.Read(malformed); throw new InvalidOperationException("truncated archive accepted"); }
            catch(Exception e) when(e is EndOfStreamException or InvalidDataException) { }
            if(OperatingSystem.IsLinux())
            {
                string elf=Path.Combine(tmp.FullName,"app"),embedded=Path.Combine(tmp.FullName,"embedded");
                byte[] host=new byte[257];
                // Use only the ELF magic; the codec does not execute the fixture host.
                host[0]=0x7f;host[1]=0x45;host[2]=0x4c;host[3]=0x46;
                File.WriteAllBytes(elf,host);
                File.SetUnixFileMode(elf,UnixFileMode.UserRead|UnixFileMode.UserWrite|UnixFileMode.UserExecute);
                PackArchive.EmbedInExecutable(elf,output,elf,embedded);
                Check(!PackArchive.HasExecutablePack(elf)&&PackArchive.HasExecutablePack(embedded),"discover ELF trailer");
                Check(File.GetUnixFileMode(embedded)==File.GetUnixFileMode(elf),"retain executable permissions");
                Check(File.ReadAllBytes(embedded).AsSpan(host.Length,bytes.Length).SequenceEqual(bytes),"embed untouched archive bytes");
                var bridge=PackArchive.ReadExecutableBridge(embedded)!.Value;
                using(var compressed=bridge.OpenCompressed())
                using(var native=new System.IO.Compression.BrotliStream(compressed,System.IO.Compression.CompressionMode.Decompress))
                {
                    byte[] actual=new byte[host.Length];
                    native.ReadExactly(actual);
                    Check(actual.SequenceEqual(host)&&native.ReadByte()==-1,"embedded native bridge is an independent compressed slice");
                }
                var contained=PackArchive.Read(embedded);
                Check(contained.TryGet("video/一.ogv",out var entry)&&archive.TryGet("video/一.ogv",out var original)&&
                    entry.Offset==host.Length+original.Offset&&entry.Length==4,"codec offsets are absolute in the apphost");
                using(var slice=contained.Open("video/一.ogv"))
                    Check(slice.Seek(-1,SeekOrigin.End)==3&&slice.ReadByte()==4&&slice.ReadByte()==-1,"embedded slice stays bounded");
                Check(LaunchOptions.Parse([],tmp.FullName,embedded).Pack==embedded,"embedded pack selected with no arguments");
                Check(LaunchOptions.Parse([output],tmp.FullName,embedded).Pack==output,"explicit pack still overrides embedded pack");
                Reject(()=>PackArchive.EmbedInExecutable(embedded,output,elf,repeat),"do not append a second embedded pack");

                byte[] invalid=File.ReadAllBytes(embedded);
                int embedIndex=host.Length+index;
                BinaryPrimitives.WriteInt64LittleEndian(invalid.AsSpan(embedIndex+12),long.MaxValue);
                File.WriteAllBytes(malformed,invalid);
                Reject(()=>PackArchive.Read(malformed),"embedded resource cannot reach beyond its archive");
                invalid=File.ReadAllBytes(embedded);
                BinaryPrimitives.WriteInt64LittleEndian(invalid.AsSpan(invalid.Length-"NetDot2D-ExePack2"u8.Length-3*sizeof(long)-32),long.MaxValue);
                File.WriteAllBytes(malformed,invalid);
                Check(PackArchive.HasExecutablePack(malformed),"corrupt payload still identified before opening");
                Reject(()=>PackArchive.Read(malformed),"embedded archive length cannot cross host start");
            }
            Console.WriteLine("PASS single-file resource archive index, independent bounded readers and malformed entries");
        }
        finally { tmp.Delete(true); }
    }
}
