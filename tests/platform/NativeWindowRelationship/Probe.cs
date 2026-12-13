using Godot;

public sealed partial class RelationshipProbe:Control
{
    private string _command="";
    private Window _child=null!;
    private int _phase;

    public override void _Ready()
    {
        _command=Environment.GetEnvironmentVariable("NETDOT2D_RELATIONSHIP_COMMAND")!;
        _child=NewWindow("RelationshipChild");
        AddChild(_child);
        _child.Show();
        CheckRoot(true);
        // Exclusive only has an effect while also transient.
        _child.Exclusive=true;
        CheckRoot(true);
        GD.Print("RELATIONSHIP 0");
    }

    private static Window NewWindow(string title)=>new()
    {
        Title=title,Visible=false,ForceNative=true,Size=new(120,70),Position=new(170,65),
    };

    public override void _Process(double delta)
    {
        if(!File.Exists(_command+(_phase+1)))return;
        switch(++_phase)
        {
            case 1:
                _child.Transient=true;
                CheckRoot(false);
                break;
            case 2:
                _child.Exclusive=false;
                CheckRoot(true);
                break;
            case 3:
                _child.Hide();
                _child.Exclusive=true;
                CheckRoot(true);
                break;
            case 4:
                _child.Show();
                CheckRoot(false);
                break;
            case 5:
                _child.Transient=false;
                CheckRoot(true);
                break;
            case 6:
                _child.Exclusive=false;
                _child.Transient=true;
                var nested=NewWindow("RelationshipNested");
                nested.Exclusive=true;
                nested.Transient=true;
                _child.AddChild(nested);
                nested.Show();
                CheckRoot(true);
                if(GetTree()!.AllowsModalInput(_child)||!GetTree()!.AllowsModalInput(nested))
                    throw new InvalidOperationException("Nested modal must only block its own native owner");
                nested.Free();
                if(!GetTree()!.AllowsModalInput(_child))
                    throw new InvalidOperationException("Free must remove the nested modal");
                break;
            case 7:
                _child.Free();
                CheckRoot(true);
                GetTree()!.Quit();
                break;
        }
        GD.Print($"RELATIONSHIP {_phase}");
    }

    private void CheckRoot(bool allowed)
    {
        if(GetTree()!.AllowsModalInput(GetWindow()!)!=allowed)
            throw new InvalidOperationException($"Phase {_phase}: expected root input allowed={allowed}");
    }
}
