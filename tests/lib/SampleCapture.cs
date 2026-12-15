using Godot;

namespace NetDot2D.Runtime;

// Linked only into sample test builds. Keep fixture controls out of game arguments.
internal sealed unsafe partial class PlayerHost
{
    partial void BeforeCapture()
    {
        switch (Environment.GetEnvironmentVariable("NETDOT2D_TEST_CAPTURE"))
        {
            case null or "":
                return;
            case "clicks":
                Pointer(true, 40, 140);
                Pointer(false, 190, 145);
                Click(40, 140);
                Click(40, 140);
                break;
#if NETDOT2D_TEXT
            case "text":
                var text = _tree!.CurrentScene!.GetNode<Demo.TextProbe>("TextLayer/Example");
                text.Report("small");
                Click(270, 55);
                text.Report("changed");
                Resize(448, 264);
                text.Report("large");
                break;
#endif
            case "ui":
                var ui = _tree!.CurrentScene!.GetNode<Demo.UiProbe>("Hud/Panel");
                ui.Report("small");
                Resize(448, 264);
                ui.Report("large");
                ui.BeginFocus();
                MoveGuiFocus();
                MoveGuiFocus();
                PressFocusedButton();
                ReleaseFocusedButton();
                MoveGuiFocus(reverse: true);
                PressFocusedButton();
                ReleaseFocusedButton();
                break;
            default:
                throw new InvalidDataException("Unknown or unavailable sample capture interaction.");
        }

        void Pointer(bool down, float x, float y) => MouseButtonEvent(MouseButton.Left, down, new(x, y), 0);
        void Click(float x, float y)
        {
            Pointer(true, x, y);
            Pointer(false, x, y);
        }
    }
}
