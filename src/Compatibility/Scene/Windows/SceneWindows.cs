namespace Godot;

public sealed partial class SceneTree
{
    internal Window? ResizingEmbeddedWindow { get; set; }
    internal Action<Window>? NativeWindowEntered { get; set; }
    internal Action<Window>? NativeWindowExited { get; set; }
    public PopupMenu? ActivePopup { get; internal set; }
    public PopupPanel? ActivePopupPanel { get; internal set; }
    private readonly List<Window> _embeddedWindows = [];
    private readonly Dictionary<Window, Window> _nativeModals = [];
    internal void SetNativeModal(Window owner, Window? child)
    {
        if (child is null) _nativeModals.Remove(owner);
        else _nativeModals[owner] = child;
    }
    internal Window? FocusedEmbeddedWindow { get; private set; }
    private Window? _notifiedEmbeddedFocus;
    private bool _notifyingEmbeddedFocus;
    internal void FocusEmbedded(Window? window)
    {
        if (FocusedEmbeddedWindow == window) return;
        FocusedEmbeddedWindow = window;
        Control.InvalidateSharedLayout(); Changed();
        if (_notifyingEmbeddedFocus) return;
        _notifyingEmbeddedFocus = true;
        try
        {
            // Signal handlers can hide or raise windows; always continue from the latest target.
            while (_notifiedEmbeddedFocus != FocusedEmbeddedWindow)
            {
                var previous = _notifiedEmbeddedFocus;
                _notifiedEmbeddedFocus = null;
                previous?.NotifyFocus(false);
                var target = FocusedEmbeddedWindow;
                _notifiedEmbeddedFocus = target;
                target?.NotifyFocus(true);
            }
        }
        finally { _notifyingEmbeddedFocus = false; }
    }
    internal void RaiseEmbedded(Window window)
    {
        if (!window.Visible || window.GetTree() != this) return;
        if (_embeddedWindows.Count == 0 || _embeddedWindows[^1] != window)
        {
            _embeddedWindows.Remove(window); _embeddedWindows.Add(window); Changed();
        }
        if (!window.Unfocusable) FocusEmbedded(window);
    }
    internal void RemoveEmbedded(Window window)
    {
        if (!_embeddedWindows.Remove(window)) return;
        if (FocusedEmbeddedWindow == window) FocusEmbedded(_embeddedWindows.LastOrDefault(w => w.Visible && !w.Unfocusable));
        Changed();
    }
    internal Window? EmbeddedAt(Vector2 point) => _embeddedWindows.LastOrDefault(window =>
        new Rect2(window.Position.X, window.Position.Y - window.FrameHeaderHeight, window.Size.X, window.Size.Y + window.FrameHeaderHeight).HasPoint(point));
    internal bool CloseEmbeddedPopupOutside(Vector2 point)
    {
        if (FocusedEmbeddedWindow is not { PopupWindow: true, Exclusive: false } popup || EmbeddedAt(point) == popup) return false;
        popup.Hide(); return true;
    }

    internal int EmbeddedLayer(Window window) => 4_000 + Math.Clamp(_embeddedWindows.IndexOf(window), 0, 999);
    private readonly List<AcceptDialog> _dialogs = [];
    public AcceptDialog? TopDialog => _dialogs.Count == 0 ? null : _dialogs[^1];
    internal bool IsTopDialog(AcceptDialog dialog)
    {
        var surface = NativeInputSurface(dialog);
        return _dialogs.LastOrDefault(window => NativeInputSurface(window) == surface) == dialog;
    }
    public AcceptDialog? ActiveDialog
    {
        get { for (int i = _dialogs.Count - 1; i >= 0; i--) if (_dialogs[i].Exclusive) return _dialogs[i]; return null; }
    }
    internal void PushDialog(AcceptDialog dialog)
    {
        var surface = NativeInputSurface(dialog);
        if (ActivePopup is { } menu && NativeInputSurface(menu) == surface) menu.ClosePopup(false);
        if (ActivePopupPanel is { } popup && NativeInputSurface(popup) == surface) popup.Hide();
        _dialogs.Remove(dialog); _dialogs.Add(dialog); OrderDialogs();
    }
    internal void RemoveDialog(AcceptDialog dialog)
    { if (_dialogs.Remove(dialog)) OrderDialogs(); }
    private void OrderDialogs()
    {
        for (int i = 0; i < _dialogs.Count; i++) _dialogs[i].OverlayLayer = 5_000 + Math.Min(i, 4_900);
        Changed(); Control.InvalidateSharedLayout();
    }
    private Window NativeInputSurface(Node node) => node.NativeWindowOwner() ?? Root;
    internal bool IsNativeModalBlocked(Node node) => _nativeModals.ContainsKey(NativeInputSurface(node));

    public bool AllowsModalInput(Node node)
    {
        var surface = NativeInputSurface(node);
        // The owner surface cannot bypass its native modal by opening an embedded
        // dialog or popup. A modal on another surface must not capture input here.
        if (_nativeModals.ContainsKey(surface)) return false;
        if (ActivePopup is { } menu && NativeInputSurface(menu) == surface)
            return node == menu || menu.IsAncestorOf(node);
        if (ActivePopupPanel is { } popup && NativeInputSurface(popup) == surface)
            return node == popup || popup.IsAncestorOf(node);

        var dialog = _dialogs.LastOrDefault(window => window.Exclusive && NativeInputSurface(window) == surface);
        if (dialog is null)
        {
            var modal = _embeddedWindows.LastOrDefault(window => window.Visible && window.Exclusive && NativeInputSurface(window) == surface);
            return modal is null || ReferenceEquals(modal, node) || modal.IsAncestorOf(node);
        }
        for (Node? parent = node; parent is not null && NativeInputSurface(parent) == surface; parent = parent.Parent)
            if (parent is AcceptDialog { Visible: true } window) return window.OverlayLayer >= dialog.OverlayLayer;
        return false;
    }
}
