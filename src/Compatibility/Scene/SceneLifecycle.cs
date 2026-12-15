using NetDot2D;

namespace Godot;

internal static class SceneLifecycle
{
    internal static void SelectWindowSurfaces(Node root, SceneTree tree)
    {
        if (root is Window window && window != tree.Root)
        {
            window.UsesNativeSurface = (window.ForceNative || !tree.Root.GuiEmbedSubwindows) && window is not (AcceptDialog or FileDialog or PopupPanel);
        }
        foreach (var child in root.Children) SelectWindowSurfaces(child, tree);
    }
    internal static void Start(Node root, SceneTree tree)
    {
        Enter(root, tree);
        // A child added from its parent's _EnterTree enters immediately, but
        // the parent's ready traversal will notify it after entry completes.
        if (root.Parent is null || root.Parent.ReadyInTree) Ready(root, tree);
    }
    private static void Enter(Node node, SceneTree tree)
    {
        if (node.Tree == tree) return;
        if (node is Window window) window.PrepareEmbedded(tree);
        node.Tree = tree;
        node.EnterAncestorScopes(tree);
        node.FrameDepth = (node.Parent?.FrameDepth ?? -1) + 1;
        node.SurfaceViewport = node switch
        {
            SubViewport viewport => viewport,
            Window { UsesNativeSurface: true } nativeWindow => nativeWindow,
            _ => node.Parent?.SurfaceViewport ?? tree.Root
        };
        if (node is Window { UsesNativeSurface: true } native) tree.NativeWindowEntered?.Invoke(native);
        if (node.Tree != tree) return;
        if (node is CanvasItem item) item.PrepareVisibility();
        if (node is Camera2D camera) node.GetViewport()?.AddCamera(camera);
        if (node is CanvasItem canvas) canvas.QueueRedraw();
        node.RegisterGroups(tree, true);
        node.RefreshFrameUpdates();
        node.RefreshInputRegistration();
        if (node is Control control)
        {
            tree.PrepareControl?.Invoke(control);
            control.InitializeAnchoredGeometry();
        }
        if (node.Tree != tree) return;
        node.OnEnteringTree();
        if (node.Tree != tree) return;
        node._EnterTree();
        if (node.Tree != tree) return;
        tree.NotifyNodeAdded(node);
        // A script can detach this branch from NodeAdded or from a child's
        // entry callback. Never register the remaining children as orphans.
        if (node.Tree != tree) return;
        foreach (var child in node.Children)
        {
            if (child.Parent == node) Enter(child, tree);
            if (node.Tree != tree) return;
        }
        if (node is Window { ManagedEmbedded: true, Visible: true } embedded) tree.RaiseEmbedded(embedded);
    }
    private static void Ready(Node node, SceneTree tree)
    {
        if (node.Tree != tree) return;
        node.ReadyInTree = true;
        foreach (var n in node.Children) if (n.Parent == node && n.Tree == tree) Ready(n, tree);
        if (node.Tree == tree && !node.ReadyNotified)
        {
            node.ReadyNotified = true;
            if (node is Timer timer) timer.StartIfAutomatic();
            if (node is AnimatedSprite2D sprite) sprite.StartIfAutomatic();
            if (node is AnimationPlayer animation) animation.StartIfAutomatic();
            node._Ready();
            if (node.Tree == tree) node.NotifyReady();
        }
    }
    internal static void Exit(Node node, ref ResourceCleanup cleanup)
    {
        if (node.Tree is not { } tree || node.ExitingTree) return;
        node.ExitingTree = true;
        try
        {
            cleanup.Attempt(node, static n => n.Tree!.NotifyGuiBranchUnavailable(n));
            var children = node.Children;
            for (int i = children.Count - 1; i >= 0; i--)
                if (children[i].Parent == node && children[i].Tree == tree)
                    Exit(children[i], ref cleanup);

            // Script callbacks can fail independently. Exit every descendant
            // and clear the registries before propagating the first error.
            cleanup.Attempt(node, static n => n.OnLeavingTree());
            cleanup.Attempt(node, static n => n._ExitTree());
            cleanup.Attempt(node, static n => n.NotifyTreeExiting());
            if (node is Window window)
            {
                cleanup.Attempt(window, static w => w.RemoveEmbedded());
                if (window.UsesNativeSurface)
                    cleanup.Attempt(window, static w => w.Tree!.NativeWindowExited?.Invoke(w));
            }
            if (node is Control control) cleanup.Attempt(control, static c => c.ReleaseFocus());
            if (node is Camera2D camera) cleanup.Attempt(camera, static c => c.GetViewport()?.RemoveCamera(c));
            cleanup.Attempt(node, static n => n.Tree!.NotifyNodeRemoved(n));
            node.RegisterGroups(tree, false);
            tree.FrameUpdates.Update(node, FrameWork.None);
            tree.InputUpdates.Update(node, InputWork.None);
            node.Tree = null; node.SurfaceViewport = null; node.ReadyInTree = false;
            node.LeaveAncestorScopes();
        }
        finally { node.ExitingTree = false; }
    }
}
