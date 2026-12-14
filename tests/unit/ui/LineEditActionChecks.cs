using Godot;

internal static partial class UnitChecks
{
    private static void LineEditActionRouting()
    {
        var previous=Input.State;
        try
        {
            Input.UseState(new([new("ui_text_submit",.5f,[new(0,(int)Key.F2,2)])]));
            var edit=new LineEdit { Text="draft",KeepEditingOnTextSubmit=true };
            int calls=0;
            edit.TextSubmitted+=value=>{Check(value=="draft","submit payload changed");calls++;};
            Check(!edit.EditKey(new InputEventKey{Keycode=Key.Enter,Pressed=true})&&calls==0,
                "replacing ui_text_submit must remove the old Enter binding");
            Check(!edit.EditKey(new InputEventKey{Keycode=Key.F2,Pressed=true})&&calls==0,
                "unmodified key must not match a modified submit binding");
            Check(edit.EditKey(new InputEventKey{Keycode=Key.F2,CtrlPressed=true,Pressed=true})&&calls==1,
                "LineEdit must honor the configured submit action");
        }
        finally{Input.UseState(previous);}
        System.Console.WriteLine("PASS LineEdit honors remapped text submit");
    }
}
