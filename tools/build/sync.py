"""Maintain an isolated build copy without touching unchanged files or its Godot cache."""
from pathlib import Path
from shutil import copy2
import sys
src,dest=map(Path,sys.argv[1:3])
dest.mkdir(parents=True,exist_ok=True)
roots = set(sys.argv[3:])
skip={'.godot','bin','obj'}
def visible(r):
    return not any(x in skip for x in r.parts)
known=set()
for item in src.rglob('*'):
    rel=item.relative_to(src)
    if (roots and rel.parts[0] not in roots) or not item.is_file() or not visible(rel) or item.suffix in ('.import','.uid'):continue
    known.add(rel); target=dest/rel
    if not target.exists() or target.read_bytes()!=item.read_bytes():
        target.parent.mkdir(parents=True,exist_ok=True);copy2(item,target)
for item in dest.rglob('*'):
    rel=item.relative_to(dest)
    if item.is_file() and visible(rel) and item.suffix not in ('.import','.uid') and rel not in known:item.unlink()
