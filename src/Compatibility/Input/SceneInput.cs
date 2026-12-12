using System.Collections.Concurrent;

namespace Godot;

[Flags]
internal enum InputWork : byte
{
    None=0,Raw=1,Shortcut=2,UnhandledKey=4,Unhandled=8,
}

public partial class Node
{
    private static readonly ConcurrentDictionary<Type,InputWork> InputOverrides=new();
    private InputWork _inputExplicit,_inputValues;
    internal InputRegistration? InputRegistration {get;set;}

    private InputWork EffectiveInput=>
        (InputOverrides.GetOrAdd(GetType(),static (_,node)=>ReadInputOverrides(node),this)&~_inputExplicit)|_inputValues;

    // Use the bound delegates, like frame updates: no method-name reflection or
    // trim/AOT annotations needed to keep game script callbacks reachable.
    private static InputWork ReadInputOverrides(Node node)=>
        Override(node._Input,InputWork.Raw)|Override(node._ShortcutInput,InputWork.Shortcut)|
        Override(node._UnhandledKeyInput,InputWork.UnhandledKey)|Override(node._UnhandledInput,InputWork.Unhandled);
    private static InputWork Override(Action<InputEvent> callback,InputWork work)
    {
        try{return callback.Method.DeclaringType==typeof(Node)?InputWork.None:work;}
        catch(NotSupportedException){return work;}
    }
    internal void RefreshInputRegistration()=>Tree?.InputUpdates.Update(this,EffectiveInput);
    private void SetInputWork(InputWork work,bool enabled)
    {
        _inputExplicit|=work;
        _inputValues=enabled?_inputValues|work:_inputValues&~work;
        RefreshInputRegistration();
    }
    public bool IsProcessingInput()=>(EffectiveInput&InputWork.Raw)!=0;
    public bool IsProcessingShortcutInput()=>(EffectiveInput&InputWork.Shortcut)!=0;
    public bool IsProcessingUnhandledKeyInput()=>(EffectiveInput&InputWork.UnhandledKey)!=0;
    public bool IsProcessingUnhandledInput()=>(EffectiveInput&InputWork.Unhandled)!=0;
    public void SetProcessInput(bool enable)=>SetInputWork(InputWork.Raw,enable);
    public void SetProcessShortcutInput(bool enable)=>SetInputWork(InputWork.Shortcut,enable);
    public void SetProcessUnhandledKeyInput(bool enable)=>SetInputWork(InputWork.UnhandledKey,enable);
    public void SetProcessUnhandledInput(bool enable)=>SetInputWork(InputWork.Unhandled,enable);
}

internal sealed class InputRegistration(Node node)
{
    internal Node Node {get;}=node;
    internal InputWork Work;
}

internal sealed class SceneInputRegistry
{
    private readonly HashSet<InputRegistration>[] _members=[[],[],[],[]];
    private readonly InputRegistration[]?[] _snapshots=new InputRegistration[4][];
    private static readonly InputWork[] Channels=[InputWork.Raw,InputWork.Shortcut,InputWork.UnhandledKey,InputWork.Unhandled];
    internal static int Index(InputWork phase)=>phase switch
    {
        InputWork.Raw=>0,InputWork.Shortcut=>1,InputWork.UnhandledKey=>2,InputWork.Unhandled=>3,
        _=>throw new ArgumentOutOfRangeException(nameof(phase))
    };
    internal void Update(Node node,InputWork work)
    {
        var registration=node.InputRegistration;
        if(registration is null)
        {
            if(work==InputWork.None)return;
            node.InputRegistration=registration=new(node);
        }
        var changes=registration.Work^work;
        registration.Work=work;
        if(changes==InputWork.None)return;
        for(int i=0;i<Channels.Length;i++)
        {
            var phase=Channels[i];
            if((changes&phase)==0)continue;
            if((work&phase)!=0)_members[i].Add(registration);
            else _members[i].Remove(registration);
            _snapshots[i]=null;
        }
        if(work==InputWork.None)node.InputRegistration=null;
    }
    internal void OrderChanged()=>Array.Clear(_snapshots);
    internal InputRegistration[] Snapshot(InputWork phase)
    {
        int i=Index(phase);
        if(_snapshots[i] is {} existing)return existing;
        var snapshot=_members[i].ToArray();
        Array.Sort(snapshot,static (a,b)=>Node.CompareTreeOrder(b.Node,a.Node));
        return _snapshots[i]=snapshot;
    }
    internal void Clear()
    {
        foreach(var members in _members)members.Clear();
        OrderChanged();
    }
}
