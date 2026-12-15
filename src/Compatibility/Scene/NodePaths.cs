namespace Godot;

public partial class Node
{
    public T? GetNodeOrNull<T>(string path) where T : Node => FindNode(path) as T;
    public T GetNode<T>(string path) where T : Node => (T)(FindNode(path) ?? throw new KeyNotFoundException(path));
    private Node? FindNode(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        Node? node = this;
        var remaining = path.AsSpan();
        int property = remaining.IndexOf(':');
        if (property >= 0) remaining = remaining[..property];
        if (remaining.IsEmpty) return null;
        if (remaining[0] == '/')
        {
            if (Tree is not { } tree) return null;
            node = tree.Root;
            remaining = remaining[1..];
            int slash = remaining.IndexOf('/');
            var name = slash < 0 ? remaining : remaining[..slash];
            if (!name.SequenceEqual(node.Name)) return null;
            if (slash < 0) return node;
            remaining = remaining[(slash + 1)..];
        }
        while (node is not null)
        {
            int slash = remaining.IndexOf('/');
            var part = slash < 0 ? remaining : remaining[..slash];
            if (part.SequenceEqual(".."))
                node = node.Parent;
            else if (!part.SequenceEqual("."))
                node = part.Length > 0 && part[0] == '%'
                    ? FindOwnedUnique(node, part[1..]) ?? (node.Owner is { } owner ? FindOwnedUnique(owner, part[1..]) : null)
                    : node.FindDirectChild(part);
            if (slash < 0) return node;
            remaining = remaining[(slash + 1)..];
        }
        return null;
    }
    private Node? FindDirectChild(ReadOnlySpan<char> name)
    {
        if (ChildNameIndex() is { } index)
            return index.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(name, out var childByName) ? childByName : null;
        foreach (var child in _children)
            if (child.Name is { } childName && name.SequenceEqual(childName)) return child;
        return null;
    }
    private static Node? FindOwnedUnique(Node owner, ReadOnlySpan<char> name)
    {
        foreach (var child in owner._children)
            if (FindOwnedUniqueBelow(child, owner, name) is { } found) return found;
        return null;
    }
    private static Node? FindOwnedUniqueBelow(Node node, Node owner, ReadOnlySpan<char> name)
    {
        if (node.Owner == owner && node.UniqueNameInOwner && node.Name is { } nodeName && name.SequenceEqual(nodeName))
            return node;
        foreach (var child in node._children)
            if (FindOwnedUniqueBelow(child, owner, name) is { } found) return found;
        return null;
    }
}
