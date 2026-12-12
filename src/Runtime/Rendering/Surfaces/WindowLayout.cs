using Godot;

namespace NetDot2D.Runtime;

internal sealed partial class PlayerHost
{
    private long _layoutRevision=-1,_sharedLayoutRevision=-1,_rootLayoutRevision=-1;

    private void SyncInputLayout()
    {
        RefreshTree();
        if(_layoutRevision==Control.LayoutRevision)return;
        // Capture the revision before callbacks: a sort signal can invalidate a
        // surface that has already been arranged in this pass.
        _layoutRevision=Control.LayoutRevision;
        var tree=_tree!;
        if(_sharedLayoutRevision!=Control.SharedLayoutRevision)
        {
            ArrangeAllSurfaces();
            return;
        }
        if(_rootLayoutRevision!=tree.Root.LayoutRevision)ArrangeRootSurface();
        foreach(var child in _childWindows.Values.ToArray())
        {
            var window=child.Node;
            if(child.LayoutRevision==window.LayoutRevision||_childWindows.GetValueOrDefault(window)!=child||
                !window.IsDialogBranchVisible())continue;
            child.LayoutRevision=window.LayoutRevision;
            Layout2D.ArrangeSurface(window,window.GetVisibleRect().Size);
        }
    }
    private void ArrangeRootSurface()
    {
        var tree=_tree!;
        _rootLayoutRevision=tree.Root.LayoutRevision;
        Layout2D.ArrangeSurface(tree.Root,tree.ViewportSize);
    }
    private void ArrangeAllSurfaces()
    {
        var tree=_tree!;
        _sharedLayoutRevision=Control.SharedLayoutRevision;
        _rootLayoutRevision=tree.Root.LayoutRevision;
        foreach(var child in _childWindows.Values)child.LayoutRevision=child.Node.LayoutRevision;
        Layout2D.Arrange(tree.Root,tree.ViewportSize);
    }
}
