#!/usr/bin/env bash
# Compare libpng PNG loading and saving against official Godot.
set -euo pipefail
here=$(cd "$(dirname "$0")/../../.." && pwd)
: "${GODOT:?Official Godot 4.8 stable .NET executable}"
work=$(mktemp -d)
echo "PNG formats evidence: $work"
mkdir -p "$work"/{official,slim,png}
source "$here/tests/lib/runtime.sh"
check_build_bridge "$work"
check_runtime_path "$work"
export XDG_DATA_HOME="$work/user-data"
python3 - "$work/png" <<'PY'
from pathlib import Path
import struct
import sys
import zlib

out = Path(sys.argv[1])
passes = ((0,0,8,8),(4,0,8,8),(0,4,4,8),(2,0,4,4),(0,2,2,4),(1,0,2,2),(0,1,1,2))
palette = bytes((198,17,36,13,176,67,36,59,209,227,195,81))

def chunk(name, data):
    return struct.pack(">I",len(data))+name+data+struct.pack(">I",zlib.crc32(name+data))

def pack(samples, depth):
    if depth==16:
        return struct.pack(">"+len(samples)*"H",*samples)
    if depth==8:
        return bytes(samples)
    result=bytearray((len(samples)*depth+7)//8)
    for j,x in enumerate(samples):
        result[j*depth//8] |= x << (8-depth-j*depth%8)
    return result

def paeth(a,b,c):
    return min((a,b,c),key=lambda n:abs(a+b-c-n))

def png(name, color, depth, width=11, height=9, interlace=False, plte=None, key=None, sample=None,
        extra=b"", omit_last=False, oracle=False):
    n={0:1,2:3,3:1,4:2,6:4}[color]
    bpp=max(1,(n*depth+7)//8)
    if sample is None:
        sample=lambda x,y,j:(x*733+y*1049+j*6053+2490)%(1<<depth)
    stream=bytearray()
    for x0,y0,dx,dy in (passes if interlace else ((0,0,1,1),)):
        if x0>=width or y0>=height:
            continue
        prev=None
        for pn,y in enumerate(range(y0,height,dy)):
            row=pack([sample(x,y,j) for x in range(x0,width,dx) for j in range(n)],depth)
            f=(pn+x0+y0)%5
            stream.append(f)
            for i,v in enumerate(row):
                a=row[i-bpp] if i>=bpp else 0
                b=prev[i] if prev is not None else 0
                c=prev[i-bpp] if prev is not None and i>=bpp else 0
                q=(0,a,b,(a+b)//2,paeth(a,b,c))[f]
                stream.append((v-q)&255)
            prev=row
    z=zlib.compress((stream[:-2] if omit_last else stream)+extra)
    result=b"\x89PNG\r\n\x1a\n"+chunk(b"IHDR",struct.pack(">IIBBBBB",width,height,depth,color,0,0,interlace))
    if plte is not None:
        result+=chunk(b"PLTE",plte)
    if key is not None:
        result+=chunk(b"tRNS",key)
    result+=chunk(b"IDAT",z[:len(z)//2])+chunk(b"IDAT",z[len(z)//2:])+chunk(b"IEND",b"")
    path=out/(name+".png")
    path.write_bytes(result)
    if oracle:
        pixels=bytearray()
        chroma=struct.unpack(">3H",key) if key is not None else None
        for y in range(height):
            for x in range(width):
                v=tuple(sample(x,y,j) for j in range(n))
                pixels.extend((value+128)//257 for value in v)
                if chroma is not None:
                    pixels.append(0 if v==chroma else 255)
        (out/(name+".expected")).write_bytes(pixels)
    return path

for depth in (1,2,4,8):
    colors=min(4,1<<depth)
    png(f"palette{depth}",3,depth,interlace=depth in (2,4),plte=palette[:3*colors],
        key=None if depth==1 else b"\x00\x80",sample=lambda x,y,j:(x+y)%colors)
png("gray2-key",0,2,key=b"\x00\x02")
png("gray4",0,4)
png("gray-alpha",4,8,interlace=True)
png("gray16-tiny",0,16,width=1,height=1,interlace=True)
png("gray-alpha16",4,16)
png("rgb8-key",2,8,key=struct.pack(">3H",10,20,30),sample=lambda x,y,j:(10,20,30)[j] if (x+y)%2==0 else (72,98,33)[j])
rgbkey=struct.pack(">3H",25700,25900,25701)
def rgb_sample(x,y,j):
    return ((25700,25900,25701) if (x+y)%2==0 else (25701,25900,25701))[j]
png("rgb16-key",2,16,key=rgbkey,sample=rgb_sample)
png("rgba8-adam7",6,8,interlace=True)
png("rgba16",6,16)
# Use a generated pre-interlace raster as the oracle for these 16-bit Adam7
# inputs, independently of the official build's sample ordering.
png("rgb16-key-adam7",2,16,interlace=True,key=rgbkey,sample=rgb_sample,oracle=True)
png("rgba16-adam7",6,16,interlace=True,oracle=True)
png("bad-index",3,2,plte=palette[:6],sample=lambda *_:3)
png("bad-pass",6,8,interlace=True,omit_last=True)
png("bad-key",0,2,key=b"\x00\x04")
png("bad-no-palette",3,2)
png("bad-inflated-tail",2,8,extra=b"unexpected")
crc=bytearray((out/"palette4.png").read_bytes())
crc[-1]^=1
(out/"bad-crc.png").write_bytes(crc)
PY
cat > "$work/Probe.cs" <<'CS'
using Godot;
using System.Security.Cryptography;

public static class Probe
{
    private static void CheckEncoding(string dir,bool compat)
    {
        foreach(var (format,channels) in new[]{
            (Image.Format.L8,1),(Image.Format.La8,2),(Image.Format.Rgb8,3),(Image.Format.Rgba8,4)})
        {
            byte[] samples=Enumerable.Range(0,6*channels).Select(i=>(byte)(i*53)).ToArray();
            using var source=Image.CreateFromData(3,2,false,format,samples);
            byte[] bytes=source.SavePngToBuffer();
            using var result=new Image();
            using var fromFile=new Image();
            string path="user://截图-"+format+".png";
            Directory.CreateDirectory(Path.GetDirectoryName(ProjectSettings.GlobalizePath(path))!);
            if(source.SavePng(path)!=Error.Ok||result.LoadPngFromBuffer(bytes)!=Error.Ok||
               fromFile.Load(path)!=Error.Ok||!result.GetData().SequenceEqual(fromFile.GetData()))
                throw new Exception("PNG file/buffer save failed: "+format);
            if(result.GetFormat()!=format||fromFile.GetFormat()!=format||result.GetWidth()!=3||result.GetHeight()!=2||
               !samples.SequenceEqual(result.GetData())||!source.GetData().SequenceEqual(samples))
                throw new Exception("PNG save changed source, pixels, or dimensions: "+format);
            string peer=Path.Combine(dir,"encoded-"+format+".png");
            if(compat) File.WriteAllBytes(peer,bytes);
            else
            {
                using var runtimeOutput=new Image();
                if(runtimeOutput.Load(peer)!=Error.Ok)
                    throw new Exception("Godot could not read the runtime PNG: "+format);
                if(runtimeOutput.GetFormat()!=format||!runtimeOutput.GetData().SequenceEqual(samples))
                    throw new Exception("Runtime PNG differs when decoded by Godot: "+format);
            }
            Console.WriteLine("PNG_ENCODE "+format+" round-tripped file and buffer");
        }
        using var empty=new Image();
        if(empty.SavePngToBuffer().Length!=0||empty.SavePng(Path.Combine(dir,"empty.png"))==Error.Ok)
            throw new Exception("Empty PNG should not be saved");
        using var sample=Image.CreateEmpty(1,1,false,Image.Format.Rgba8);
        if(sample.SavePng(Path.Combine(dir,"missing-directory","bad.png"))==Error.Ok||
           compat&&sample.SavePng("res://not-writable.png")!=Error.FileNoPermission)
            throw new Exception("Invalid save destination accepted");
        Console.WriteLine("PNG_ENCODE invalid writes rejected");
    }
    public static void Run(string dir,bool negative)
    {
        CheckEncoding(dir,negative);
        static string Digest(byte[] b)=>Convert.ToHexString(SHA256.HashData(b));
        using var img=new Image();
        foreach(string path in Directory.GetFiles(dir,"*.png").Order(StringComparer.Ordinal))
        {
            string name=Path.GetFileNameWithoutExtension(path);
            if(name.StartsWith("bad-",StringComparison.Ordinal)||name.StartsWith("encoded-",StringComparison.Ordinal))continue;
            if(img.Load(path)!=Error.Ok)throw new InvalidDataException("Cannot load "+name);
            byte[] raw=img.GetData();
            string expected=Path.ChangeExtension(path,".expected");
            if(File.Exists(expected))
            {
                bool matches=raw.SequenceEqual(File.ReadAllBytes(expected));
                if(negative)
                {
                    if(!matches)throw new InvalidDataException("Wrong Adam7 sample order: "+name);
                    Console.WriteLine("PNG_ADAM7 "+name+" matches original raster");
                }
                else Console.WriteLine($"PNG_REFERENCE_ADAM7 {name} matches raster: {matches}");
                continue;
            }
            img.Convert(Image.Format.Rgba8);
            Console.WriteLine($"PNG_FORMAT {name} {img.GetWidth()}x{img.GetHeight()} {raw.Length}:{Digest(raw)} {Digest(img.GetData())}");
        }
        using var la=Image.CreateFromData(1,1,false,Image.Format.La8,[42,17]);
        la.Convert(Image.Format.Rgba8);
        if(!la.GetData().SequenceEqual(new byte[]{42,42,42,17}))throw new Exception("Grayscale alpha conversion");
        if(negative)
        {
            byte[] original=img.GetData();
            foreach(string path in Directory.GetFiles(dir,"bad-*.png"))
                if(img.LoadPngFromBuffer(File.ReadAllBytes(path))!=Error.FileCorrupt||!img.GetData().SequenceEqual(original))
                    throw new Exception("Bad PNG was accepted or corrupted the previous image: "+path);
            Console.WriteLine("PNG_NEGATIVE bad index, pass, transparency, palette, stream tail and CRC rejected");
        }
    }
}
CS
cp "$work/Probe.cs" "$work/official/Probe.cs"
cat > "$work/official/Check.csproj" <<'XML'
<Project Sdk="Godot.NET.Sdk/4.8.0">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><EnableDynamicLoading>true</EnableDynamicLoading></PropertyGroup>
</Project>
XML
cat > "$work/official/project.godot" <<'PROJECT'
config_version=5
[application]
config/name="Check"
run/main_scene="res://Check.tscn"
[dotnet]
project/assembly_name="Check"
[rendering]
renderer/rendering_method="gl_compatibility"
PROJECT
cat > "$work/official/Check.tscn" <<'SCENE'
[gd_scene format=3]
[ext_resource type="Script" path="res://Check.cs" id="1"]
[node name="Check" type="Node"]
script = ExtResource("1")
SCENE
cat > "$work/official/Check.cs" <<'CS'
using Godot;

public partial class Check:Node
{
    public override void _Ready()
    {
        try { Probe.Run(OS.GetCmdlineUserArgs()[0],false); GetTree().Quit(); }
        catch(Exception error) { GD.PushError(error.ToString());GetTree().Quit(1); }
    }
}
CS
cp "$work/Probe.cs" "$work/slim/Probe.cs"
cat > "$work/slim/Check.csproj" <<XML
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><OutputType>Exe</OutputType></PropertyGroup>
  <ItemGroup><ProjectReference Include="$here/src/Compatibility/NetDot2D.Compatibility.csproj" /></ItemGroup>
</Project>
XML
cat > "$work/slim/Program.cs" <<'CS'
using Godot;
ProjectSettings.ConfigurePaths(args[0],null);
Probe.Run(args[0],true);
using var image=Image.CreateFromData(1,1,false,Image.Format.La8,[42,17]);
using var texture=ImageTexture.CreateFromImage(image);
if(!texture.Pixels.SequenceEqual(new byte[]{42,42,42,17}))throw new Exception("LA8 texture upload");
Console.WriteLine("PNG_LA8 grayscale alpha expanded intact for textures");
CS
dotnet build "$work/official/Check.csproj" -p:UseSharedCompilation=false >"$work/official-build.log"
dotnet run --project "$work/slim/Check.csproj" --artifacts-path "$work/slim-out" -p:UseSharedCompilation=false -- "$work/png" >"$work/slim.log"
timeout 30 "$GODOT" --headless --path "$work/official" --editor --import >"$work/import.log" 2>&1
timeout 30 "$GODOT" --headless --path "$work/official" res://Check.tscn -- "$work/png" >"$work/official.log" 2>&1
grep '^PNG_ENCODE ' "$work/official.log" >"$work/official.encode"
grep '^PNG_ENCODE ' "$work/slim.log" >"$work/slim.encode"
test "$(wc -l < "$work/slim.encode")" -eq 5
diff -u "$work/official.encode" "$work/slim.encode"
cat "$work/slim.encode"
grep '^PNG_FORMAT ' "$work/official.log" >"$work/official.trace"
grep '^PNG_FORMAT ' "$work/slim.log" >"$work/slim.trace"
test "$(wc -l < "$work/slim.trace")" -eq 13
diff -u "$work/official.trace" "$work/slim.trace"
grep '^PNG_NEGATIVE ' "$work/slim.log"
grep '^PNG_LA8 ' "$work/slim.log"
test "$(grep -c '^PNG_ADAM7 ' "$work/slim.log")" -eq 2
grep '^PNG_ADAM7 ' "$work/slim.log"
echo 'PASS PNG samples match official Godot or the exact generated 16-bit Adam7 oracle'
