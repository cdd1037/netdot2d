namespace Godot;

public partial class Node
{
    public bool HasNode(string path)=>FindNode(path) is not null;
    public Node? GetNodeOrNull(string path)=>FindNode(path);
    public Node GetNode(string path)=>FindNode(path)??throw new KeyNotFoundException(path);

    public NodePath GetPath()
    {
        if(!IsInsideTree())return new("");
        var parts=new Stack<string>();
        for(Node? node=this;node is not null;node=node.Parent)parts.Push(node.Name);
        return new("/"+string.Join('/',parts));
    }

    public NodePath GetPathTo(Node node,bool useUniquePath=false)
    {
        ArgumentNullException.ThrowIfNull(node);
        if(node==this)return new(".");
        var ancestors=new HashSet<Node>();
        for(Node? parent=this;parent is not null;parent=parent.Parent)ancestors.Add(parent);
        Node? common=node;
        while(common is not null&&!ancestors.Contains(common))common=common.Parent;
        if(common is null)return new("");

        var down=new Stack<string>();
        for(var child=node;child!=common;child=child.Parent!)
        {
            if(useUniquePath&&child.UniqueNameInOwner&&FindNode("%"+child.Name)==child)
            {
                down.Push("%"+child.Name);
                return new(string.Join('/',down));
            }
            down.Push(child.Name);
        }
        for(var parent=this;parent!=common;parent=parent.Parent!)down.Push("..");
        return new(string.Join('/',down));
    }

    public Node? FindChild(string pattern,bool recursive=true,bool owned=true)=>
        string.IsNullOrEmpty(pattern)?null:FindMatchingChildren(pattern,"",recursive,owned).FirstOrDefault();

    public Collections.Array<Node> FindChildren(string pattern,string type="",bool recursive=true,bool owned=true)=>
        string.IsNullOrEmpty(pattern)&&string.IsNullOrEmpty(type)?[]:new(FindMatchingChildren(pattern,type,recursive,owned));

    public Node? FindParent(string pattern)
    {
        if(string.IsNullOrEmpty(pattern))return null;
        for(var parent=Parent;parent is not null;parent=parent.Parent)
            if(MatchesName(parent.Name,pattern))return parent;
        return null;
    }

    private IEnumerable<Node> FindMatchingChildren(string pattern,string type,bool recursive,bool owned)
    {
        foreach(var child in Children)
        {
            if(owned&&child.Owner is null)continue;
            if((pattern.Length==0||MatchesName(child.Name,pattern))&&(type.Length==0||MatchesClass(child,type)))
                yield return child;
            if(recursive)
                foreach(var node in child.FindMatchingChildren(pattern,type,true,owned))yield return node;
        }
    }

    private static bool MatchesClass(Node child,string name)
    {
        for(Type? type=child.GetType();type is not null;type=type.BaseType)
            if(type.Name==name)return true;
        return false;
    }

    // Godot's '?' does not match a dot. '*' may also consume zero characters.
    private static bool MatchesName(string text,string pattern)
    {
        int i=0,j=0,star=-1,retry=0;
        while(i<text.Length)
        {
            if(j<pattern.Length&&pattern[j]=='*'){star=j++;retry=i;continue;}
            if(j<pattern.Length&&(pattern[j]==text[i]||pattern[j]=='?'&&text[i]!='.')){i++;j++;continue;}
            if(star<0)return false;
            j=star+1;i=++retry;
        }
        while(j<pattern.Length&&pattern[j]=='*')j++;
        return j==pattern.Length;
    }

    internal static int CompareTreeOrder(Node a,Node b)
    {
        if(ReferenceEquals(a,b))return 0;
        int leftDepth=a.FrameDepth,rightDepth=b.FrameDepth;
        int depthOrder=leftDepth.CompareTo(rightDepth);
        while(leftDepth>rightDepth){a=a.Parent!;leftDepth--;}
        while(rightDepth>leftDepth){b=b.Parent!;rightDepth--;}
        if(ReferenceEquals(a,b))return depthOrder;
        while(!ReferenceEquals(a.Parent,b.Parent)){a=a.Parent!;b=b.Parent!;}
        return a.FrameSiblingOrder.CompareTo(b.FrameSiblingOrder);
    }
}
