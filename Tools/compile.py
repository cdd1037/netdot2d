#!/usr/bin/env python3
"""Offline compiler for a deliberately small Godot canvas_item profile."""
import ctypes as C
import ctypes.util
import json
import pathlib
import re
import sys

HEADER = "#version 450\n#define PI 3.14159265358979323846\n#define TAU 6.28318530717958647692\n#define E 2.71828182845904523536\n"
NUMBER = r"[-+]?(?:\d+(?:\.\d*)?|\.\d+)(?:[Ee][-+]?\d+)?"
DECL = re.compile(
    r"\s*(?:shader_type\s+(?P<shader>\w+)\s*;|render_mode\s+(?P<mode>[\w,\s]+);"
    r"|uniform\s+(?P<type>float|vec[234]|sampler2D)\s+(?P<name>[A-Za-z_]\w*)"
    r"(?:\s*:\s*(?P<hint>[\w,\s]+?))?(?:\s*=\s*(?P<default>[^;]+))?\s*;"
    r"|varying\s+(?P<vtype>float|vec[234])\s+(?P<vname>[A-Za-z_]\w*)\s*;"
    r"|void\s+(?P<stage>vertex|fragment)\s*\(\s*\)\s*\{"
    r"|(?P<helper>(?:bool|float|int|vec[234])\s+(?P<helpername>[A-Za-z_]\w*)\s*\([^(){};]*\))\s*\{)"
)
BLOCKED = re.compile(r"\b(?:SCREEN_UV|SCREEN_PIXEL_SIZE|hint_screen_texture|TIME|"
                     r"LIGHT\w*|MODEL_MATRIX|CANVAS_MATRIX|SCREEN_MATRIX|INSTANCE_CUSTOM|"
                     r"TEXTURE_PIXEL_SIZE|VERTEX_ID|FRAGCOORD|textureLod|discard)\b")
def parse(src, path):
    src = re.sub(r"//[^\n]*|/\*.*?\*/",lambda m: re.sub(r"[^\n]"," ",m[0]),src,flags=re.S)
    at = 0
    names, defaults, vector_names, vector_kinds, vector_defaults = [], [], [], [], []
    modes, bodies, helpers, helper_names = None, {}, [], set()
    shader_type = None
    samplers, varyings, declarations = [], [], set()
    while src[at:].strip():
        m = DECL.match(src,at)
        if not m:
            pos=at+len(src[at:])-len(src[at:].lstrip())
            raise ValueError(f"{path}:{src.count(chr(10),0,pos)+1}: declaration outside supported shader profile")
        at = m.end()
        if m["shader"]:
            if shader_type is not None or m["shader"] != "canvas_item":
                raise ValueError(f"{path}: expected one shader_type canvas_item")
            shader_type=m["shader"]
        elif m["mode"]:
            if modes is not None: raise ValueError(f"{path}: duplicate render_mode")
            modes=[x.strip() for x in m["mode"].split(",")]
        elif m["vtype"]:
            name=m["vname"]
            if name in declarations or name.startswith("s2_") or len(varyings)>=4:
                raise ValueError(f"{path}: unsupported/duplicate varying {name}")
            declarations.add(name)
            varyings.append((name,m["vtype"]))
        elif m["type"]:
            kind,name,default=m["type"],m["name"],(m["default"] or "").strip()
            if name in declarations or name != name.lower() or name.startswith("s2_"):
                raise ValueError(f"{path}: unsupported/duplicate uniform {name}")
            declarations.add(name)
            hints=[h.strip() for h in (m["hint"] or "").split(",") if h.strip()]
            if kind=="sampler2D":
                filters={"filter_nearest","filter_linear"}
                if default or len(samplers)>=4 or len(set(hints))!=len(hints) or len(filters.intersection(hints))>1 or any(h not in filters|{"repeat_disable"} for h in hints):
                    raise ValueError(f"{path}: unsupported sampler2D declaration {name}")
                samplers.append((name,"filter_nearest" not in hints))
                continue
            if hints and (kind!="vec4" or hints!=["source_color"]):
                raise ValueError(f"{path}: unsupported uniform hints for {name}")
            if kind=="float":
                if len(names)>=4 or default and not re.fullmatch(NUMBER,default):
                    raise ValueError(f"{path}: unsupported float uniform {name}")
                names.append(name)
                defaults.append(float(default or 0))
            else:
                n=int(kind[-1])
                if len(vector_names)>=6: raise ValueError(f"{path}: too many vector uniforms")
                if default:
                    vector=re.fullmatch(kind+r"\s*\((.*)\)",default,re.S)
                    parts=[p.strip() for p in vector[1].split(",")] if vector else []
                    if len(parts) not in (1,n) or not all(re.fullmatch(NUMBER,p) for p in parts):
                        raise ValueError(f"{path}: unsupported default for {name}")
                    values=[float(p) for p in parts]
                    if len(values)==1: values*=n
                else:
                    values=[0.0]*n
                vector_names.append(name)
                vector_kinds.append("color" if m["hint"] else kind)
                vector_defaults.extend(values+[0.0]*(4-n))
        else:
            begin, depth = at, 1
            while at < len(src) and depth:
                depth += (src[at]=="{")-(src[at]=="}")
                at+=1
            tag=m["stage"] or m["helpername"]
            if depth or tag in bodies or tag in helper_names or tag.startswith("s2_") or tag=="main":
                raise ValueError(f"{path}: invalid {tag} declaration")
            body=src[begin:at-1]
            blocked=BLOCKED.search(body)
            if "#" in body or blocked:
                name=blocked[0] if blocked else "preprocessor"
                location=begin+(blocked.start() if blocked else body.index("#"))
                raise ValueError(f"{path}:{src.count(chr(10),0,location)+1}: unsupported {name}")
            if m["helper"]:
                helper_names.add(tag)
                helpers.append(f'#line {src.count(chr(10),0,begin)+1}\n{m["helper"]}{{{body}}}\n')
            else:
                bodies[tag]=(body,src.count("\n",0,begin)+1)
    if shader_type is None: raise ValueError(f"{path}: missing shader_type")
    modes=modes or []
    blend_modes={"blend_mix":0,"blend_add":1,"blend_disabled":2}
    blends=[blend_modes[m] for m in modes if m in blend_modes]
    for m in modes:
        if m not in blend_modes and m!="unshaded": raise ValueError(f"{path}: unsupported render mode {m}")
    if len(blends)>1: raise ValueError(f"{path}: multiple blend modes")
    return names,defaults,vector_names,vector_kinds,vector_defaults,bodies,helpers,blends[0] if blends else 0,samplers,varyings

def stage_source(names,vector_names,vector_kinds,bodies,helpers,is_vertex,samplers,varyings):
    direction="out" if is_vertex else "in"
    varying_defs="".join(f"layout(location={i+2}) {direction} {kind} {name};\n"
                         for i,(name,kind) in enumerate(varyings))
    sampler_defs="".join(f"layout(set=2,binding={i+1}) uniform sampler2D {name};\n"
                          for i,(name,_) in enumerate(samplers))
    defs="".join(f"#define {name} s2_values[{i}]\n" for i,name in enumerate(names))
    vector_member=" vec4 s2_vectors[6];" if vector_names else ""
    swizzle={"vec2":".xy","vec3":".xyz","vec4":"","color":""}
    defs+="".join(f"#define {name} s2_vectors[{i}]{swizzle[kind]}\n"
                  for i,(name,kind) in enumerate(zip(vector_names,vector_kinds)))+"".join(helpers)
    body,line = bodies.get("vertex" if is_vertex else "fragment",("",1))
    piece=f"#line {line}\n{body}\n#line 10000\n"
    if is_vertex:
        return HEADER+"""
layout(set=1,binding=0,std140) uniform Geometry {vec4 s2_rect; vec4 s2_canvas; vec4 s2_values; vec4 s2_basis; vec4 s2_uv_rect;"""+vector_member+"""};
layout(location=0) out vec2 s2_uv;
layout(location=1) out vec4 s2_color;
vec2 VERTEX; vec2 UV; vec4 COLOR;
"""+varying_defs+defs+"void s2_user(){\n"+piece+"""}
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
layout(set=3,binding=0,std140) uniform Paint {vec4 s2_tint; vec4 s2_values; vec4 s2_clip;"""+vector_member+"""};
layout(location=0) in vec2 s2_uv;
layout(location=1) in vec4 s2_color;
layout(location=0) out vec4 s2_out;
vec2 UV; vec4 COLOR;
"""+sampler_defs+varying_defs+defs+"void s2_user(){\n"+piece+"""}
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

SOLID_VERTEX=HEADER+"""
layout(set=1,binding=0,std140) uniform SolidCanvas {vec4 canvas; vec4 basis;};
layout(location=0) in vec4 vertex;
layout(location=0) out float coverage;
void main(){
 vec2 p=(mat2(basis.xy,basis.zw)*vertex.xy+canvas.zw)/canvas.xy;
 gl_Position=vec4(2*p.x-1,1-2*p.y,0,1);
 coverage=vertex.z;
}
"""
SOLID_FRAGMENT=HEADER+"""
layout(set=3,binding=0,std140) uniform SolidPaint {vec4 tint;};
layout(location=0) in float coverage;
layout(location=0) out vec4 color;
void main(){ color=vec4(tint.rgb, tint.a * coverage); }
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
    collected=[(key,"builtin "+key,([],[],[],[],[],{},[],0,[],[])) for key in ("default","solid")]
    # Internal texture-mask pipeline; external canvas shaders retain their
    # existing language/profile and do not inherit the mask's discard logic.
    radial_names=["mask01","mask23","mask45","mask67","mask_rect"]
    radial_parts={
        "vertex":("s2_local=(VERTEX-mask_rect.xy)/mask_rect.zw;",1),
        "fragment":("""
bool inside=false;
for (int i=1; i<7 && i+1<int(s2_values.x); ++i) {
    vec2 a=mask01.xy;
    vec2 b=s2_point(i);
    vec2 c=s2_point(i+1);
    if (s2_cross(b-a,c-a)>0.0 && s2_cross(b-a,s2_local-a)>=0.0
        && s2_cross(c-b,s2_local-b)>=0.0 && s2_cross(a-c,s2_local-c)>=0.0) inside=true;
}
if (!inside) discard;
""",1)}
    radial_helpers=["""
vec2 s2_point(int i) {
    vec4 pair=s2_vectors[i/2];
    return i%2==0?pair.xy:pair.zw;
}
float s2_cross(vec2 a,vec2 b){return a.x*b.y-a.y*b.x;}
"""]
    collected.append(("radial","builtin radial",([],[],radial_names,["vec4"]*5,[0.0]*20,
                      radial_parts,radial_helpers,0,[],[("s2_local","vec2")])))
    scene=json.loads((root/"scene.json").read_text())
    node_lists=[scene["Nodes"],*(scene.get("Scenes") or {}).values()]
    if any(n.get("Tiles") and n["Tiles"]["Cells"] for nodes in node_lists for n in nodes):
        collected.append(("tiles","builtin tiles",([],[],[],[],[],{},[],0,[],[])))
    for p in sorted((root/"shader-source").glob("*.gdshader")):
        path=p.with_suffix(".path").read_text()
        collected.append((p.stem,path,parse(p.read_text(),path)))
    program=root/"programs"; program.mkdir(exist_ok=True)
    c=Compiler()
    try:
        for key,path,(names,defaults,vector_names,vector_kinds,vector_defaults,bodies,helpers,blend,samplers,varyings) in collected:
            for i,suffix in enumerate(("vert","frag")):
                if key=="solid":source=(SOLID_VERTEX,SOLID_FRAGMENT)[i]
                elif i==0 and key=="tiles":source=TILES_VERTEX
                else:source=stage_source(names,vector_names,vector_kinds,bodies,helpers,i==0,samplers,varyings)
                c.compile(i,source,path,strpath(program,key,suffix))
            (program/(key+".json")).write_text(json.dumps(dict(Blend=blend,Names=names,Defaults=defaults,VectorNames=vector_names,VectorKinds=vector_kinds,VectorDefaults=vector_defaults,SamplerNames=[n for n,_ in samplers],SamplerLinear=[linear for _,linear in samplers]),separators=(",",":"),allow_nan=False))
            print("SHADER",path,"uniforms",len(names)+len(vector_names)+len(samplers))
    finally:c.close()
def strpath(out,key,stage): return out/(key+"."+stage+".spv")
if __name__=="__main__":
    try:run(pathlib.Path(sys.argv[1]))
    except (ValueError,OSError,RuntimeError) as e: sys.exit(str(e))
