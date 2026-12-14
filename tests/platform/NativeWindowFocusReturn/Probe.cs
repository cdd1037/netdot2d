using System;
using System.IO;
using Godot;

public partial class Probe:Control
{
    private Window _child=null!;
    private readonly string _mode=Environment.GetEnvironmentVariable("FOCUS_RETURN_MODE")??"hide";

    public override void _Ready()
    {
        GetWindow()!.Title="FocusReturnRoot";
        _child=Open(this,"FocusReturnChild",_mode=="nested"||_mode=="branch"?OpenNested:CloseChild);
        if(_mode=="overlay")
        {
            var dialog=new AcceptDialog{Title="Embedded dialog",Visible=false};
            AddChild(dialog);
            dialog.PopupCentered(new(240,130));
        }
        Console.WriteLine("FOCUS READY");
    }

    private static Window Open(Node owner,string title,Action press)
    {
        var window=new Window {Title=title,Visible=false,ForceNative=true,Exclusive=true,Transient=true,Borderless=true};
        owner.AddChild(window);
        var button=new Button {Text="Close",Size=new(200,100)};
        button.Pressed+=press;
        window.AddChild(button);
        window.PopupCentered(new(200,100));
        return window;
    }

    private void OpenNested()
    {
        Window? confirmation=null;
        confirmation=Open(_child,"FocusReturnNested",()=>
        {
            Console.WriteLine("FOCUS CLOSING");
            if(_mode=="branch")_child.Hide();
            else confirmation!.QueueFree(); // Direct destruction.
        });
        Console.WriteLine("FOCUS NESTED");
    }

    private void CloseChild()
    {
        if(_mode=="free")_child.QueueFree();
        else _child.Hide();
        Console.WriteLine("FOCUS CLOSING");
    }

    public override void _Process(double delta)
    {
        if(_mode=="away"&&_child.Visible&&File.Exists(Environment.GetEnvironmentVariable("FOCUS_RETURN_CLOSE")))
            CloseChild();
    }
}
