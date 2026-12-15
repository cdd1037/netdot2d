using Godot;

namespace NetDot2D.Runtime;

// This plan is rebuilt with the scene tree. Only Y-sort anchors are visited every frame;
// movement without an order change does not rewrite the draw array.
internal sealed class CanvasOrder
{
    private readonly CanvasItem[] _items;
    private readonly record struct DynamicPart(Part Part, int Offset, SortGroup[] Groups);
    private readonly DynamicPart[] _dynamic;

    private CanvasOrder(Part[] parts)
    {
        _items = new CanvasItem[parts.Sum(p => p.Count)];
        var dynamic = new List<DynamicPart>();
        var groups = new List<SortGroup>();
        int offset = 0;
        foreach (var part in parts)
        {
            if (part is SortGroup)
            {
                part.CollectGroups(groups);
                if (groups.Count > 0) dynamic.Add(new(part, offset, groups.ToArray()));
                groups.Clear();
            }
            part.Emit(_items, ref offset);
        }
        _dynamic = dynamic.ToArray();
    }

    internal CanvasItem[] Resolve()
    {
        foreach (var part in _dynamic)
        {
            bool changed = false;
            foreach (var group in part.Groups) changed |= group.Refresh();
            if (!changed) continue;
            int offset = part.Offset;
            part.Part.Emit(_items, ref offset);
        }
        return _items;
    }

    private readonly record struct Bucket(Viewport View, int Layer, int Z);
    private sealed record Anchor(CanvasItem Item, Anchor? Parent)
    {
        internal Transform2D Transform => Parent is null ? Transform2D.Identity : Parent.Transform * Item.GetTransform();
        internal float Y => Parent is null ? 0 : (Parent.Transform * Item.SortLocalOrigin).Y;
    }

    private abstract class Part
    {
        internal abstract int Count { get; }
        internal abstract void Emit(CanvasItem[] items, ref int offset);
        internal virtual void CollectGroups(List<SortGroup> groups) { }
    }

    private sealed class ItemPart(CanvasItem item) : Part
    {
        internal override int Count => 1;
        internal override void Emit(CanvasItem[] items, ref int offset) => items[offset++] = item;
    }

    private sealed class SortGroup : Part
    {
        private struct Entry(Anchor anchor, Part[] content, int index)
        {
            internal readonly Anchor Anchor = anchor;
            internal readonly Part[] Content = content;
            internal readonly int Index = index;
            internal float Y;
        }

        private static readonly Comparer<Entry> Order = Comparer<Entry>.Create(static (a, b) =>
        {
            // Exact comparison is transitive even for chains of almost-equal positions.
            int byY = a.Y.CompareTo(b.Y);
            return byY != 0 ? byY : a.Index.CompareTo(b.Index);
        });

        private readonly Entry[] _entries;
        internal override int Count { get; }
        internal SortGroup(List<(Anchor Anchor, List<Part> Content)> entries)
        {
            _entries = entries.Select((entry, i) => new Entry(entry.Anchor, entry.Content.ToArray(), i)).ToArray();
            Count = _entries.Sum(entry => entry.Content.Sum(p => p.Count));
            Refresh();
        }

        internal bool Refresh()
        {
            for (int i = 0; i < _entries.Length; i++) _entries[i].Y = _entries[i].Anchor.Y;
            bool changed = false;
            int budget = _entries.Length;
            for (int i = 1; i < _entries.Length; i++)
            {
                if (Order.Compare(_entries[i - 1], _entries[i]) <= 0) continue;
                changed = true;
                int end = i;
                while (end > 0 && Order.Compare(_entries[end - 1], _entries[end]) > 0)
                {
                    (_entries[end - 1], _entries[end]) = (_entries[end], _entries[end - 1]);
                    if (--budget != 0) { end--; continue; }
                    Array.Sort(_entries, Order);
                    return true;
                }
            }
            return changed;
        }

        internal override void CollectGroups(List<SortGroup> groups)
        {
            if (_entries.Length > 1) groups.Add(this);
            foreach (var entry in _entries)
                foreach (var part in entry.Content) part.CollectGroups(groups);
        }

        internal override void Emit(CanvasItem[] items, ref int offset)
        {
            foreach (var entry in _entries)
                foreach (var part in entry.Content) part.Emit(items, ref offset);
        }
    }

    private static int? OwnLayer(Node node) => node switch
    {
        AcceptDialog dialog => dialog.OverlayLayer,
        PopupPanel => 9_000,
        Window { ManagedEmbedded: true } window => window.EmbeddedLayer,
        CanvasLayer layer => layer.Layer,
        _ => null
    };

    internal static int LayerOf(Node node)
    {
        for (Node? current = node; current is not null; current = current.Parent)
            if (OwnLayer(current) is int layer) return layer;
        return 0;
    }

    // Carry the layer down the traversal instead of walking each item's ancestors.
    internal static Dictionary<Viewport, CanvasOrder> Build(Node root)
    {
        var buckets = new Dictionary<Bucket, List<Part>>();
        int rootLayer = LayerOf(root);
        foreach (var child in root.Children) Collect(child, buckets, 0, rootLayer);
        return buckets.GroupBy(entry => entry.Key.View).ToDictionary(group => group.Key, group =>
            new CanvasOrder(group.OrderBy(entry => entry.Key.Layer).ThenBy(entry => entry.Key.Z)
                .SelectMany(entry => entry.Value).ToArray()));

        void Collect(Node node, Dictionary<Bucket, List<Part>> into, int inheritedZ, int layer)
        {
            if (node is not CanvasItem item || item.ProspectiveViewport() is not { } view)
            {
                layer = OwnLayer(node) ?? layer;
                foreach (var child in node.Children) Collect(child, into, 0, layer);
                return;
            }

            int z = Z(item, inheritedZ);
            var key = new Bucket(view, layer, z);
            if (item.YSortEnabled)
            {
                var pending = new Dictionary<Bucket, List<(Anchor Anchor, List<Part> Content)>>();
                CollectSorted(item, new Anchor(item, null), key, pending, into);
                foreach (var (bucket, entries) in pending)
                {
                    var parts = Get(into, bucket);
                    if (entries.Count == 1) parts.AddRange(entries[0].Content);
                    else parts.Add(new SortGroup(entries));
                }
                return;
            }

            foreach (var child in item.Children)
                if (child is CanvasItem { ShowBehindParent: true }) Collect(child, into, z, layer);
            Get(into, key).Add(new ItemPart(item));
            foreach (var child in item.Children)
                if (child is not CanvasItem { ShowBehindParent: true }) Collect(child, into, z, layer);
        }

        void CollectSorted(CanvasItem item, Anchor anchor, Bucket key,
            Dictionary<Bucket, List<(Anchor Anchor, List<Part> Content)>> pending, Dictionary<Bucket, List<Part>> into)
        {
            Get(pending, key).Add((anchor, [new ItemPart(item)]));
            foreach (var child in item.Children)
            {
                if (child is not CanvasItem next || next.ProspectiveViewport() != key.View)
                {
                    Collect(child, into, key.Z, key.Layer);
                    continue;
                }

                int z = Z(next, key.Z);
                var childKey = key with { Z = z };
                var childAnchor = new Anchor(next, anchor);
                if (next.YSortEnabled) CollectSorted(next, childAnchor, childKey, pending, into);
                else
                {
                    var subtree = new Dictionary<Bucket, List<Part>>();
                    Collect(next, subtree, key.Z, key.Layer);
                    foreach (var (bucket, parts) in subtree)
                    {
                        if (bucket.View == key.View && bucket.Layer == key.Layer)
                            Get(pending, bucket).Add((childAnchor, parts));
                        else Get(into, bucket).AddRange(parts);
                    }
                }
            }
        }
    }

    private static int Z(CanvasItem item, int inherited) => item.ZIndex + (item.ZAsRelative ? inherited : 0);
    private static List<T> Get<K, T>(Dictionary<K, List<T>> buckets, K key) where K : notnull
    {
        if (!buckets.TryGetValue(key, out var list)) buckets[key] = list = [];
        return list;
    }
}
