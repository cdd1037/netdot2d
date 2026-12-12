namespace Godot;

public partial class Node
{
    private Dictionary<StringName,bool>? _groups;
    internal IEnumerable<StringName> PersistentGroups=>_groups is null?[]:_groups.Where(x=>x.Value).Select(x=>x.Key);

    public void AddToGroup(StringName group,bool persistent=false)
    {
        if(string.IsNullOrEmpty(group.Value))throw new ArgumentException("Group name cannot be empty.",nameof(group));
        if(Freed||!(_groups??=[]).TryAdd(group,persistent))return;
        Tree?.RegisterGroupMember(this,group);
    }
    public void RemoveFromGroup(StringName group)
    {
        if(_groups?.Remove(group)==true)Tree?.UnregisterGroupMember(this,group);
    }
    public bool IsInGroup(StringName group)=>_groups?.ContainsKey(group)==true;
    public Collections.Array<StringName> GetGroups()=>_groups is null?[]:new(_groups.Keys);

    internal void RegisterGroups(SceneTree tree,bool entering)
    {
        if(_groups is null)return;
        foreach(var group in _groups.Keys)
        {
            if(entering)tree.RegisterGroupMember(this,group);
            else tree.UnregisterGroupMember(this,group);
        }
    }
}

public sealed partial class SceneTree
{
    [Flags]
    public enum GroupCallFlags { Default=0,Reverse=1,Deferred=2,Unique=4 }

    private readonly Dictionary<StringName,HashSet<Node>> _groups=[];
    internal void RegisterGroupMember(Node node,StringName group)
    {
        if(!_groups.TryGetValue(group,out var nodes))_groups[group]=nodes=[];
        nodes.Add(node);
    }
    internal void UnregisterGroupMember(Node node,StringName group)
    {
        if(_groups.TryGetValue(group,out var nodes)&&nodes.Remove(node)&&nodes.Count==0)_groups.Remove(group);
    }
    public bool HasGroup(StringName group)=>_groups.ContainsKey(group);
    public int GetNodeCountInGroup(StringName group)=>_groups.TryGetValue(group,out var members)?members.Count:0;
    public Node? GetFirstNodeInGroup(StringName group)
    {
        if(!_groups.TryGetValue(group,out var nodes))return null;
        Node? first=null;
        foreach(var node in nodes)
            if(first is null||Node.CompareTreeOrder(node,first)<0)first=node;
        return first;
    }
    public Collections.Array<Node> GetNodesInGroup(StringName group)
    {
        if(!_groups.TryGetValue(group,out var nodes))return [];
        var snapshot=new Collections.Array<Node>(nodes);
        snapshot.Sort(Node.CompareTreeOrder);
        return snapshot;
    }

    public void NotifyGroup(StringName group,int notification)=>NotifyGroupFlags(GroupCallFlags.Default,group,notification);
    public void NotifyGroupFlags(GroupCallFlags callFlags,StringName group,int notification)
    {
        var snapshot=GetNodesInGroup(group);
        if((callFlags&GroupCallFlags.Reverse)!=0)snapshot.Reverse();
        foreach(var node in snapshot)
        {
            if(node.Tree!=this)continue;
            if((callFlags&GroupCallFlags.Deferred)!=0)
                Defer(()=>{if(!node.IsFreed)node._Notification(notification);});
            else node._Notification(notification);
        }
    }
}
