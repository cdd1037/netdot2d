using Godot;
using NetDot2D.Runtime;

internal static partial class UnitChecks
{
    private static void YSortPaintOrder()
    {
        using var tree=new SceneTree(_=>null);
        var root=new Node2D{YSortEnabled=true,Position=new(0,100)};
        var outer=new Node2D{Position=new(0,7)};
        var subtree=new Node2D{Position=new(0,4)};
        var attached=new Node2D{Position=new(0,900),ShowBehindParent=true};
        var nested=new Node2D{YSortEnabled=true,Position=new(0,-10),Scale=new(1,2)};
        var nestedLeaf=new Node2D{Position=new(0,7)};
        var higher=new Node2D{Position=new(0,-1000),ZIndex=1};
        var tie=new Node2D{Position=new(0,4)};
        var layer=new CanvasLayer{Layer=-1};
        var background=new Node2D{Position=new(0,100)};
        tree.Root.AddChild(root);
        root.AddChild(outer);
        root.AddChild(subtree);
        subtree.AddChild(attached);
        root.AddChild(nested);
        nested.AddChild(nestedLeaf);
        nested.AddChild(higher);
        root.AddChild(tie);
        root.AddChild(layer);
        layer.AddChild(background);

        int Layer(Node node)=>node is CanvasLayer canvas?canvas.Layer:node.Parent is {} parent?Layer(parent):0;
        var plan=CanvasOrder.Build(tree.Root,Layer)[tree.Root];
        Check(plan.Resolve().SequenceEqual([background,nested,root,attached,subtree,nestedLeaf,tie,outer,higher]),
            "Y sort uses group-local transforms, tree ties, anchored subtrees, and independent Z and canvas layer");
        var revision=tree.Revision;
        outer.Position=new(0,-20);
        Check(tree.Revision==revision&&plan.Resolve().SequenceEqual([background,outer,nested,root,attached,subtree,nestedLeaf,tie,higher]),
            "moving a Y sort anchor updates paint order without scene-tree invalidation");
        outer.Position=new(0,4.000004f);
        nestedLeaf.Position=new(0,7.000004f);
        Check(plan.Resolve().SequenceEqual([background,nested,root,attached,subtree,tie,outer,nestedLeaf,higher]),
            "near-equal Y positions are compared in a deterministic total order");
        root.YSortEnabled=false;
        Check(tree.Revision!=revision,"changing Y sort invalidates the paint plan");
    }
}
