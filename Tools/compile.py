#!/usr/bin/env python3
"""Offline compiler for a deliberately small Godot canvas_item profile."""
import ctypes as C
import ctypes.util
import json
import pathlib
import re
import sys

HEADER = "#version 450\n#define PI 3.14159265358979323846\n#define TAU 6.28318530717958647692\n#define E 2.71828182845904523536\n"
DECL = re.compile(
    r"\s*(?:(shader_type)\s+(\w+)\s*;|(render_mode)\s+([\w,\s]+);"
    r"|(uniform)\s+float\s+([A-Za-z_]\w*)(?:\s*=\s*([-+]?\d+(?:\.\d+)?(?:[Ee][-+]?\d+)?))?\s*;"
    r"|(void)\s+(vertex|fragment)\s*\(\s*\)\s*\{)"
)
BLOCKED = re.compile(r"\b(?:SCREEN_UV|SCREEN_PIXEL_SIZE|hint_screen_texture|TIME|"
                     r"LIGHT\w*|MODEL_MATRIX|CANVAS_MATRIX|SCREEN_MATRIX|INSTANCE_CUSTOM|"
                     r"TEXTURE_PIXEL_SIZE|VERTEX_ID|FRAGCOORD|textureLod|discard)\b")
def parse(src, path):
    src = re.sub(r"//[^\n]*|/\*.*?\*/",lambda m: re.sub(r"[^\n]"," ",m[0]),src,flags=re.S)
    at = 0
    names, defaults, modes, bodies = [], [], None, {}
    shader_type = None
    while src[at:].strip():
        m = DECL.match(src,at)
        if not m:
            pos=at+len(src[at:])-len(src[at:].lstrip())
            raise ValueError(f"{path}:{src.count(chr(10),0,pos)+1}: declaration outside supported shader profile")
        at = m.end()
        if m[1]:
            if shader_type is not None or m[2] != "canvas_item": raise ValueError(f"{path}: expected one shader_type canvas_item")
            shader_type=m[2]
        elif m[3]:
            if modes is not None: raise ValueError(f"{path}: duplicate render_mode")
            modes=[x.strip() for x in m[4].split(",")]
        elif m[5]:
            if m[6] in names or len(names)>=4 or m[6] != m[6].lower() or m[6].startswith("s2_"):
                raise ValueError(f"{path}: unsupported/duplicate uniform {m[6]}")
            names.append(m[6]); defaults.append(float(m[7] if m[7] is not None else 0))
        else:
            begin, depth = at, 1
            while at < len(src) and depth:
                depth += (src[at]=="{")-(src[at]=="}")
                at+=1
            if depth or m[9] in bodies: raise ValueError(f"{path}: invalid {m[9]} declaration")
            body=src[begin:at-1]
            blocked=BLOCKED.search(body)
            if "#" in body or blocked:
                name=blocked[0] if blocked else "preprocessor"
                location=begin+(blocked.start() if blocked else body.index("#"))
                raise ValueError(f"{path}:{src.count(chr(10),0,location)+1}: unsupported {name}")
            bodies[m[9]]=(body,src.count("\n",0,begin)+1)
    if shader_type is None: raise ValueError(f"{path}: missing shader_type")
    modes=modes or []
    blend_modes={"blend_mix":0,"blend_add":1,"blend_disabled":2}
    blends=[blend_modes[m] for m in modes if m in blend_modes]
    for m in modes:
        if m not in blend_modes and m!="unshaded": raise ValueError(f"{path}: unsupported render mode {m}")
    if len(blends)>1: raise ValueError(f"{path}: multiple blend modes")
    return names, defaults,bodies,blends[0] if blends else 0

def stage_source(names,bodies,is_vertex,default=False):
    defs="".join(f"#define {name} s2_values[{i}]\n" for i,name in enumerate(names))
    body,line = bodies.get("vertex" if is_vertex else "fragment",("",1))
    piece=f"#line {line}\n{body}\n#line 10000\n"
    if is_vertex:
        return HEADER+"""
layout(set=1,binding=0,std140) uniform Geometry {vec4 s2_rect; vec4 s2_canvas; vec4 s2_values; vec4 s2_basis; vec4 s2_uv_rect;};
layout(location=0) out vec2 s2_uv;
layout(location=1) out vec4 s2_color;
vec2 VERTEX; vec2 UV; vec4 COLOR;
"""+defs+"void s2_user(){\n"+piece+"""}
void main(){
 const vec2 corners[6]=vec2[6](vec2(0,0),vec2(1,0),vec2(0,1),vec2(0,1),vec2(1,0),vec2(1,1));
 vec2 corner=corners[gl_VertexIndex];
 UV=s2_uv_rect.xy+corner*s2_uv_rect.zw;VERTEX=s2_rect.xy+corner*s2_rect.zw;COLOR=vec4(1);
 s2_user();
 s2_uv=UV;s2_color=COLOR;
 vec2 p=(mat2(s2_basis.xy,s2_basis.zw)*VERTEX+s2_canvas.zw)/s2_canvas.xy;
 gl_Position=vec4(2*p.x-1,1-2*p.y,0,1);
}
"""
    return HEADER+"""
layout(set=2,binding=0) uniform sampler2D TEXTURE;
layout(set=3,binding=0,std140) uniform Paint {vec4 s2_tint; vec4 s2_values; vec4 s2_clip;};
layout(location=0) in vec2 s2_uv;
layout(location=1) in vec4 s2_color;
layout(location=0) out vec4 s2_out;
vec2 UV; vec4 COLOR;
"""+defs+"void s2_user(){\n"+piece+"""}
void main(){
 UV=all(lessThanEqual(s2_clip.xy,s2_clip.zw))?clamp(s2_uv,s2_clip.xy,s2_clip.zw):s2_uv;
 COLOR=texture(TEXTURE,UV)*s2_color*s2_tint;
 s2_user();
 s2_out=COLOR;
}
"""
TILES_VERTEX=HEADER+"""
layout(set=1,binding=0,std140) uniform TileCanvas {vec4 canvas; vec4 basis;};
layout(location=0) in vec4 rect;
layout(location=1) in vec4 tex_region;
layout(location=0) out vec2 s2_uv;
layout(location=1) out vec4 s2_color;
void main(){
 const vec2 corners[6]=vec2[6](vec2(0,0),vec2(1,0),vec2(0,1),vec2(0,1),vec2(1,0),vec2(1,1));
 vec2 corner=corners[gl_VertexIndex];
 s2_uv=tex_region.xy+corner*tex_region.zw;
 s2_color=vec4(1);
 vec2 local=rect.xy+corner*rect.zw;
 vec2 p=(mat2(basis.xy,basis.zw)*local+canvas.zw)/canvas.xy;
 gl_Position=vec4(2*p.x-1,1-2*p.y,0,1);
}
"""

class Compiler:
    def __init__(self):
        s=self.s=C.CDLL(ctypes.util.find_library('shaderc') or 'libshaderc.so.1')
        s.shaderc_compiler_initialize.restype=C.c_void_p
        s.shaderc_compile_into_spv.argtypes=[C.c_void_p,C.c_char_p,C.c_size_t,C.c_int,C.c_char_p,C.c_char_p,C.c_void_p]
        s.shaderc_compile_into_spv.restype=C.c_void_p
        for name,restype in [('shaderc_result_get_compilation_status',C.c_int),('shaderc_result_get_error_message',C.c_char_p),('shaderc_result_get_length',C.c_size_t),('shaderc_result_get_bytes',C.c_void_p)]:
            f=getattr(s,name); f.argtypes=[C.c_void_p]; f.restype=restype
        s.shaderc_result_release.argtypes=[C.c_void_p]
        s.shaderc_compiler_release.argtypes=[C.c_void_p]
        self.handle=s.shaderc_compiler_initialize()
        if not self.handle: raise RuntimeError("shaderc initialization failed")
    def compile(self,stage,source,path,dest):
        raw=source.encode()
        s=self.s; r=s.shaderc_compile_into_spv(self.handle,raw,len(raw),stage,path.encode(),b"main",None)
        if not r: raise RuntimeError("shaderc compilation could not start")
        try:
            if s.shaderc_result_get_compilation_status(r):
                raise ValueError(s.shaderc_result_get_error_message(r).decode())
            dest.write_bytes(C.string_at(s.shaderc_result_get_bytes(r),s.shaderc_result_get_length(r)))
        finally: s.shaderc_result_release(r)
    def close(self): self.s.shaderc_compiler_release(self.handle)

def run(root):
    # Parse every external shader before writing the manifest.
    collected=[("default","builtin",([],[],{},0))]
    scene=json.loads((root/"scene.json").read_text())
    node_lists=[scene["Nodes"],*(scene.get("Scenes") or {}).values()]
    if any(n.get("Tiles") and n["Tiles"]["Cells"] for nodes in node_lists for n in nodes):
        collected.append(("tiles","builtin tiles",([],[],{},0)))
    for p in sorted((root/"shader-source").glob("*.gdshader")):
        path=p.with_suffix(".path").read_text()
        collected.append((p.stem,path,parse(p.read_text(),path)))
    program=root/"programs"; program.mkdir(exist_ok=True)
    c=Compiler()
    try:
        for key,path,(names,defaults,bodies,blend) in collected:
            for i,suffix in enumerate(("vert","frag")):
                c.compile(i,TILES_VERTEX if i==0 and key=="tiles" else stage_source(names,bodies,i==0),path,strpath(program,key,suffix))
            (program/(key+".json")).write_text(json.dumps(dict(Blend=blend,Names=names,Defaults=defaults),separators=(",",":"),allow_nan=False))
            print("SHADER",path,"uniforms",len(names))
    finally:c.close()
def strpath(out,key,stage): return out/(key+"."+stage+".spv")
if __name__=="__main__":
    try:run(pathlib.Path(sys.argv[1]))
    except (ValueError,OSError,RuntimeError) as e: sys.exit(str(e))
