"""Build a small asset-free pack fixture with a programmatic control and a nested scene."""
import json
import sys
from pathlib import Path

pack = Path(sys.argv[1])
pack.mkdir(parents=True, exist_ok=True)


def node(kind, name, parent=-1, **fields):
    return dict(Parent=parent, Name=name, Kind=kind, Script=None, X=0, Y=0, Width=200, Height=20,
                Layer=0, Texture=None, Centered=False, Fields={}, **fields)


def bounds(box, common=None):
    return dict(Anchors=[0, 0, 0, 0], Offsets=box, Common=common)


scene = dict(Version=8, Width=320, Height=180, EntryScene="res://main.tscn")
scene["Nodes"] = [
    node("Control", "Root") | {"Script": "Fixture"},
    node("ColorRect", "Background", 0, Ui=bounds([0, 0, 320, 180], {"Color": [.3, .6, .8, 1]})),
]
scene["Scenes"] = {"res://extra.tscn": [node("OptionButton", "Options",
    Ui=bounds([10, 40, 180, 64], {"Option": {"Selected": 0, "Items": [
        {"Text": "Authored option", "Id": 23, "Separator": False, "Disabled": False}
    ]}}))]}
Path(sys.argv[2]).write_text(json.dumps(scene), encoding="utf-8")
(pack / "Bindings.g.cs").write_text(
    "using Godot;\nusing NetDot2D.Pack;\nnamespace NetDot2D.Runtime;\n"
    "internal static class Bindings { public static Node Create(NodeRecord r, Assets a) => new global::Fixture(); }\n",
    encoding="utf-8")
