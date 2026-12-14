namespace Godot;

internal static class SceneLifecycle
{
    internal static void SelectWindowSurfaces(Node root,SceneTree tree)
    {
        if(root is Window window && window!=tree.Root)
        {
            window.UsesNativeSurface=(window.ForceNative||!tree.Root.GuiEmbedSubwindows)&&window is not (AcceptDialog or FileDialog or PopupPanel);

        }
        foreach(var child in root.Children)SelectWindowSurfaces(child,tree);
    }
    internal static void Start(Node root,SceneTree tree)
    {
        Enter(root,tree);
        // A child added from its parent's _EnterTree enters immediately, but
        // the parent's ready traversal will notify it after entry completes.
        if(root.Parent is null||root.Parent.ReadyInTree)Ready(root,tree);
    }
    private static void Enter(Node node,SceneTree tree)
    {
        if(node.Tree==tree)return;
        if(node is Window window)window.PrepareEmbedded(tree);
        node.Tree=tree;
        node.EnterAncestorScopes(tree);
        node.FrameDepth=(node.Parent?.FrameDepth??-1)+1;
        node.SurfaceViewport=node switch
        {
            SubViewport viewport=>viewport,
            Window {UsesNativeSurface:true} nativeWindow=>nativeWindow,
            _=>node.Parent?.SurfaceViewport??tree.Root
        };
        if(node is Window {UsesNativeSurface:true} native)tree.NativeWindowEntered?.Invoke(native);
        if(node is CanvasItem item)item.PrepareVisibility();
        if(node is Camera2D camera)node.GetViewport()?.AddCamera(camera);
        if(node is CanvasItem canvas)canvas.QueueRedraw();
        node.RegisterGroups(tree,true);
        node.RefreshFrameUpdates();
        node.RefreshInputRegistration();
        if(node is Control control)
        {
            tree.PrepareControl?.Invoke(control);
            control.InitializeAnchoredGeometry();
        }
        if(node.Tree!=tree)return;
        node.OnEnteringTree();
        node._EnterTree();
        if(node.Tree!=tree)return;
        tree.NotifyNodeAdded(node);
        foreach(var n in node.Children)if(n.Parent==node)Enter(n,tree);
        if(node is Window {ManagedEmbedded:true,Visible:true} embedded)tree.RaiseEmbedded(embedded);
    }
    private static void Ready(Node node,SceneTree tree)
    {
        if(node.Tree!=tree)return;
        node.ReadyInTree=true;
        foreach(var n in node.Children)if(n.Parent==node&&n.Tree==tree)Ready(n,tree);
        if(node.Tree==tree&&!node.ReadyNotified)
        {
            node.ReadyNotified=true;
            if(node is Timer timer)timer.StartIfAutomatic();
            if(node is AnimatedSprite2D sprite)sprite.StartIfAutomatic();
            if(node is AnimationPlayer animation)animation.StartIfAutomatic();
            node._Ready();
            if(node.Tree==tree)node.NotifyReady();
        }
    }
    internal static void Exit(Node node)
    {
        if(node.Tree is not {} tree||node.ExitingTree)return;
        node.ExitingTree=true;
        try
        {
            tree.NotifyGuiBranchUnavailable(node);
            var children=node.Children;
            for(int i=children.Count-1;i>=0;i--)
                if(children[i].Parent==node&&children[i].Tree==tree)Exit(children[i]);
            node.OnLeavingTree();
            node._ExitTree();node.NotifyTreeExiting();
            if(node is Window window)
            {
                window.RemoveEmbedded();
                if(window.UsesNativeSurface)tree.NativeWindowExited?.Invoke(window);
            }
            if(node is Control control)control.ReleaseFocus();
            if(node is Camera2D camera)node.GetViewport()?.RemoveCamera(camera);
            tree.NotifyNodeRemoved(node);
            node.RegisterGroups(tree,false);
            tree.FrameUpdates.Update(node,FrameWork.None);
            tree.InputUpdates.Update(node,InputWork.None);
            node.Tree=null;node.SurfaceViewport=null;node.ReadyInTree=false;
            node.LeaveAncestorScopes();
        }
        finally{node.ExitingTree=false;}
    }
}
