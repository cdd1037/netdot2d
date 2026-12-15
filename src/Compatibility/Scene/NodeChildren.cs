using NetDot2D;

namespace Godot;

public partial class Node
{
    public enum InternalMode { Disabled, Front, Back }
    private InternalMode _internal;
    private Node[]? _publicChildren;
    // Only enumeration needs a stable snapshot. Count and indexed access can
    // use the live Front / public / Back partitions even after a structural edit.
    private (int First, int Count) ChildRange(bool includeInternal)
    {
        int count = _children.Count;
        if (includeInternal || count == 0 ||
            (_children[0]._internal == InternalMode.Disabled && _children[^1]._internal == InternalMode.Disabled))
            return (0, count);
        int first = FindInternalBoundary(InternalOrder(InternalMode.Disabled));
        return (first, FindInternalBoundary(InternalOrder(InternalMode.Back)) - first);
    }

    public IReadOnlyList<Node> GetChildren(bool includeInternal = false)
    {
        if (includeInternal) return Children;
        if (_publicChildren is not null) return _publicChildren;
        var (first, count) = ChildRange(false);
        if (count == _children.Count) return Children;
        var snapshot = new Node[count];
        _children.CopyTo(first, snapshot, 0, count);
        return _publicChildren = snapshot;
    }

    public int GetChildCount(bool includeInternal = false) => ChildRange(includeInternal).Count;

    public Node GetChild(int index, bool includeInternal = false)
    {
        var (first, count) = ChildRange(includeInternal);
        if (index < 0) index += count;
        if ((uint)index >= (uint)count) throw new ArgumentOutOfRangeException(nameof(index));
        return _children[first + index];
    }

    public int GetIndex(bool includeInternal = false)
    {
        if (Parent is null) return -1;
        return includeInternal ? FrameSiblingOrder : FrameSiblingOrder - Parent.FindInternalBoundary(InternalOrder(_internal));
    }
    public bool IsAncestorOf(Node node)
    {
        for (var parent = node.Parent; parent is not null; parent = parent.Parent) if (parent == this) return true;
        return false;
    }
    public void MoveChild(Node child, int index)
    {
        if (child.Parent != this) throw new InvalidOperationException("not a child");
        int order = InternalOrder(child._internal);
        int first = FindInternalBoundary(order);
        int count = FindInternalBoundary(order + 1) - first;
        if (index < 0) index += count;
        if (index == count) index--;
        if ((uint)index >= (uint)count) throw new ArgumentOutOfRangeException(nameof(index));
        int oldIndex = child.FrameSiblingOrder, newIndex = first + index;
        if (newIndex == oldIndex) return;
        _children.RemoveAt(oldIndex); _children.Insert(newIndex, child);
        UpdateFrameSiblingOrder(Math.Min(oldIndex, newIndex));
        Tree?.FrameUpdates.OrderChanged();
        Tree?.InputUpdates.OrderChanged();
        InvalidateChildren(); Tree?.Changed();
    }
    private void UpdateFrameSiblingOrder(int start)
    {
        for (int i = start; i < _children.Count; i++) _children[i].FrameSiblingOrder = i;
    }
    private void InvalidateChildren(Node? removed = null)
    {
        _snapshot = null;
        _publicChildren = null;
        OnChildrenChanged(removed);
    }

    internal virtual void OnChildrenChanged(Node? removed) { }
    public T GetChild<T>(int index, bool includeInternal = false) where T : Node => (T)GetChild(index, includeInternal);
    public Node? Parent { get; private set; }
    public Node? GetParent() => Parent;
    public T? GetParent<T>() where T : Node => Parent as T;
    public IReadOnlyList<Node> Children => _snapshot ??= _children.ToArray();
    private Node[]? _snapshot;
    private readonly List<Node> _children = [];
    // Small branches use the list. Wide branches allocate a name index once.
    private const int ChildNameIndexThreshold = 16;
    private Dictionary<string, Node>? _childrenByName;
    private static long _nextAutomaticName;
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, string> NativeClassNames = new();

    private Dictionary<string, Node>? ChildNameIndex()
    {
        if (_childrenByName is null && _children.Count >= ChildNameIndexThreshold)
        {
            _childrenByName = new(_children.Count, StringComparer.Ordinal);
            foreach (var child in _children) IndexChildName(child);
        }
        return _childrenByName;
    }
    private void IndexChildName(Node child) => _childrenByName?.Add(child.Name, child);

    private bool ChildNameIsAvailable(string name, Node? current = null) =>
        FindDirectChild(name) is not { } child || child == current;

    private static string NativeClassName(Node child) => NativeClassNames.GetOrAdd(child.GetType(), static type =>
    {
        // A C# script is not itself a native Node class in Godot.
        while (type.Assembly != typeof(Node).Assembly) type = type.BaseType!;
        return type.Name;
    });

    private static string SanitizeName(string value)
    {
        const string reserved = ".:@/\"%";
        if (value.AsSpan().IndexOfAny(reserved) < 0) return value;
        return string.Create(value.Length, value, static (name, source) =>
        {
            for (int i = 0; i < name.Length; i++) name[i] = reserved.Contains(source[i]) ? '_' : source[i];
        });
    }

    private string AutomaticChildName(Node child)
    {
        if (child.Name.Length > 0 && ChildNameIsAvailable(child.Name)) return child.Name;
        var kind = NativeClassName(child);
        string name;
        do
        {
            var id = System.Threading.Interlocked.Increment(ref _nextAutomaticName);
            name = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"@{kind}@{id}");
        } while (!ChildNameIsAvailable(name));
        return name;
    }

    private string ReadableChildName(Node child, string name)
    {
        if (name.Length == 0) name = NativeClassName(child);
        if (ChildNameIsAvailable(name, child)) return name;
        // Godot's default number separator is empty. Increment the numeric
        // tail as text to keep its padding and support arbitrarily long names.
        int suffix = name.Length;
        while (suffix > 0 && char.IsAsciiDigit(name[suffix - 1])) suffix--;
        var prefix = name[..suffix];
        var digits = name[suffix..];
        do
        {
            digits = digits.Length == 0 ? "2" : IncrementNameDigits(digits);
            name = prefix + digits;
        } while (!ChildNameIsAvailable(name, child));
        return name;
    }

    private static string IncrementNameDigits(string digits)
    {
        var result = digits.ToCharArray();
        for (int i = result.Length - 1; i >= 0; i--)
        {
            if (result[i] != '9') { result[i]++; return new(result); }
            result[i] = '0';
        }
        return "1" + new string(result);
    }

    public void Attach(string name, Node? parent)
    {
        ValidateAttachment(name, parent);
        if (parent is not null && !parent.ChildNameIsAvailable(name))
            throw new InvalidOperationException($"Invalid child name or attachment: {name}");
        AttachValidated(name, parent);
    }
    private void ValidateAttachment(string name, Node? parent)
    {
        if (string.IsNullOrEmpty(name) || name.Contains('/'))
            throw new InvalidOperationException($"Invalid child name or attachment: {name}");
        ValidateAttachment(parent);
    }
    private void ValidateAttachment(Node? parent)
    {
        if (Freed || _releasing || Parent is not null || Tree is not null || parent is { Freed: true } or { _releasing: true })
            throw new InvalidOperationException($"Invalid child attachment: {Name}");
        for (var p = parent; p is not null; p = p.Parent) if (p == this) throw new InvalidOperationException("node cycle");
    }
    private void AttachValidated(string name, Node? parent)
    {
        _name = name; Parent = parent;
        if (parent is null) return;

        int next = parent.FindInternalBoundary(InternalOrder(_internal) + 1);
        if (next == parent._children.Count) { FrameSiblingOrder = next; parent._children.Add(this); }
        else { parent._children.Insert(next, this); parent.UpdateFrameSiblingOrder(next); }
        parent.IndexChildName(this);
        parent.InvalidateChildren();
    }
    // Children are partitioned into Front, public, and Back. Ordinary appends
    // don't walk the existing siblings to find the end of their partition.
    private int FindInternalBoundary(int order)
    {
        int lo = 0, hi = _children.Count;
        if (hi == 0 || InternalOrder(_children[hi - 1]._internal) < order) return hi;
        while (lo < hi)
        {
            int m = lo + (hi - lo) / 2;
            if (InternalOrder(_children[m]._internal) < order) lo = m + 1;
            else hi = m;
        }
        return lo;
    }

    private static int InternalOrder(InternalMode mode) => mode == InternalMode.Front ? 0 : mode == InternalMode.Disabled ? 1 : 2;
    public void AddChild(Node child, bool forceReadableName = false, InternalMode @internal = InternalMode.Disabled)
    {
        ArgumentNullException.ThrowIfNull(child);
        if (ExitingTree)
        {
            GD.PushError("AddChild cannot enter a branch while it is exiting. Defer the addition instead.");
            return;
        }
        child.ValidateAttachment(this);
        string name = forceReadableName ? ReadableChildName(child, child.Name) : AutomaticChildName(child);
        child._internal = @internal; child.AttachValidated(name, this);
        if (Tree is { } tree)
        {
            SceneLifecycle.SelectWindowSurfaces(child, tree);
            tree.Changed();
            SceneLifecycle.Start(child, tree);
        }
    }
    public void Reparent(Node newParent, bool keepGlobalTransform = true)
    {
        ArgumentNullException.ThrowIfNull(newParent);
        var old = Parent ?? throw new InvalidOperationException("Reparent requires an existing parent");
        if (newParent == old) return;
        if (newParent == this || IsAncestorOf(newParent) || newParent.IsFreed || newParent.ExitingTree || newParent.IsQueuedForDeletion() || IsQueuedForDeletion())
            throw new InvalidOperationException("invalid reparent target");
        var transform = keepGlobalTransform && this is Node2D moved ? moved.GlobalTransform : (Transform2D?)null;
        var position = keepGlobalTransform && this is Control control ? control.GlobalPosition : (Vector2?)null;
        var kind = _internal;
        List<(Node Node, Node Owner)>? retainedOwners = null;
        if (old.Tree is not null) RememberCommonOwners(this);
        var cleanup = new ResourceCleanup();
        if (!old.TryRemoveChild(this, ref cleanup, reparenting: true)) return;
        cleanup.ThrowIfFailed();
        newParent.AddChild(this, @internal: kind);
        if (transform is { } basis && this is Node2D transformNode) transformNode.GlobalTransform = basis;
        if (position is { } origin && this is Control controlNode) controlNode.PositionAfterReparent(origin);
        if (retainedOwners is not null)
            foreach (var (node, owner) in retainedOwners)
                if (node.Owner is null && owner.IsAncestorOf(node)) node.Owner = owner;
        ClearForeignOwners(this);
        Control.InvalidateSharedLayout();

        void RememberCommonOwners(Node node)
        {
            // Detaching clears owners outside the branch. Keep those which
            // will still be ancestors once the branch reaches its new parent.
            if (node.Owner is { } owner && (owner == newParent || owner.IsAncestorOf(newParent)))
                (retainedOwners ??= []).Add((node, owner));
            foreach (var child in node.Children) RememberCommonOwners(child);
        }

    }

    private static void ClearForeignOwners(Node node)
    {
        if (node.Owner is { } owner && !owner.IsAncestorOf(node)) node.Owner = null;
        foreach (var child in node._children) ClearForeignOwners(child);
    }
    public void RemoveChild(Node child)
    {
        var cleanup = new ResourceCleanup();
        TryRemoveChild(child, ref cleanup);
        cleanup.ThrowIfFailed();
    }

    private bool TryRemoveChild(Node child, ref ResourceCleanup cleanup, bool reparenting = false)
    {
        if (child.Parent != this) throw new InvalidOperationException("not a child");
        // Keep the original parent visible to exit callbacks, but do not let
        // them re-enter a removal while the branch is being detached.
        if (_removingChild || child._removingChild || child.ExitingTree ||
            (ExitingTree && child.Tree is not null))
        {
            GD.PushError("RemoveChild cannot remove a node while its branch is exiting; defer the removal instead.");
            return false;
        }
        var tree = Tree;
        if (tree is not null)
        {
            _removingChild = true;
            try
            {
                // A parent is in the tree during its _EnterTree callback,
                // but its children may not have entered yet.
                if (child.Tree == tree) SceneLifecycle.Exit(child, ref cleanup);
                tree.Changed();
            }
            finally { _removingChild = false; }
        }
        int index = child.FrameSiblingOrder;
        _children.RemoveAt(index);
        _childrenByName?.Remove(child.Name);
        UpdateFrameSiblingOrder(index);
        child.Parent = null;
        cleanup.Attempt((Parent: this, Child: child), static p => p.Parent.InvalidateChildren(p.Child));
        if (tree is not null) child.NotifyBranchExited(ref cleanup);
        else if (!reparenting) ClearForeignOwners(child);
        return true;
    }
}
