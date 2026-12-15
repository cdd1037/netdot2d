using Godot;

internal static partial class UnitChecks
{
    private static void RangeTheme()
    {
        using var scene = new SceneTree(_ => null) { ViewportSize = new(300, 150) };
        var root = new Control();
        var h = new HScrollBar { Size = new(100, 24), MaxValue = 100, Value = 40, CustomStep = 3, Page = 10 };
        var v = new VScrollBar { Size = new(24, 100), MaxValue = 100, Value = 40, CustomStep = 3, Page = 10 };
        var slider = new HSlider { Size = new(100, 20), FocusMode = Control.FocusModeEnum.All };
        Check(!slider.CenterGrabber && slider.GrabberSpan == 16 &&
              slider.GetCombinedMinimumSize() == new Vector2(8, 16) &&
              new VSlider().GetCombinedMinimumSize() == new Vector2(16, 8),
              "default slider geometry agrees with Godot 4.8");
        var stepped = new HSlider { Size = new(140, 21), Step = 25 };
        stepped.BeginDrag(22, 10);
        stepped.EndDrag();
        Check(stepped.Value == 0, "the first step includes the leading half-grabber");
        stepped.AddThemeConstantOverride("center_grabber", 1);
        stepped.BeginDrag(22, 10);
        stepped.EndDrag();
        Check(stepped.Value == 25, "centered grabber uses the whole track");
        var split = new HSplitContainer { Size = new(280, 100), SplitOffsets = [100], Theme = new Theme() };
        var grip = new Texture2D("split", 6, 12);
        split.Theme.SetConstant("autohide", "SplitContainer", 1);
        split.Theme.SetIcon("grabber", "SplitContainer", grip);
        split.Theme.SetConstant("separation", "SplitContainer", 2);
        var left = new Control { CustomMinimumSize = new(50, 0) };
        var right = new Control { CustomMinimumSize = new(50, 0), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        split.AddChild(left); split.AddChild(right);
        foreach (var c in new Control[] { h, v, slider, split }) root.AddChild(c);
        scene.Start(root);
        new UiFocus([slider]).Attach();
        slider.GrabFocus(hideFocus: true);
        Check(!slider.GrabberHighlighted, "hidden focus does not highlight slider");
        slider.GrabFocus();
        Check(slider.GrabberHighlighted, "visible focus highlights slider");
        slider.Editable = false;
        Check(!slider.GrabberHighlighted, "disabled slider never uses highlight");

        foreach (var b in new ScrollBar[] { h, v })
        {
            var normal = new Texture2D("normal", 5, 7);
            var hovered = new Texture2D("hovered", 7, 8);
            var pressed = new Texture2D("pressed", 8, 9);
            b.AddThemeIconOverride("decrement", normal); b.AddThemeIconOverride("increment", normal);
            b.AddThemeIconOverride("decrement_highlight", hovered); b.AddThemeIconOverride("decrement_pressed", pressed);
            Vector2 At(float a, float cross = 2) => b.Vertical ? new(cross, a) : new(a, cross);
            Check(b.PartAt(At(1)) == ScrollPart.Decrement && b.PartAt(At(99)) == ScrollPart.Increment &&
                  b.PartAt(At(b.GrabberStart)) == ScrollPart.Grab && b.PartAt(At(-1)) == ScrollPart.None,
                  "scrollbar geometry parses both axes using common hit parts");
            Check(b.ArrowIcon(ScrollPart.Decrement, ScrollPart.Decrement, ScrollPart.None) == hovered &&
                  b.ArrowIcon(ScrollPart.Decrement, ScrollPart.Increment, ScrollPart.Decrement) == pressed &&
                  b.ArrowIcon(ScrollPart.Increment, ScrollPart.Increment, ScrollPart.None) == normal,
                  "arrow state and missing variants use shared precedence");
            Check(b.StepFor(ScrollPart.Decrement) == -3 && b.StepFor(ScrollPart.AfterGrab) == 10,
                  "arrow step and track page are independent");
        }
        Layout2D.Arrange(scene.Root, scene.ViewportSize);
        Check(split.Grip.Size.X == grip.GetWidth() && !split.DrawList().Any(c => c.Texture == grip), "split autohides its theme grabber");
        split.NotifyMouseOver(true);
        Check(split.DrawList().Any(c => c.Texture == grip && c.Rect.Position == split.Grip.Position + (split.Grip.Size - grip.GetSize()) / 2),
              "split shows an inherited grabber at the input geometry center");
        split.NotifyMouseOver(false);
        Check(!split.DrawList().Any(c => c.Texture == grip), "split invalidates drawing after hover");
        Console.WriteLine("PASS scrollbar part geometry and themes, slider focus, and split grabber autohide");
    }
}
