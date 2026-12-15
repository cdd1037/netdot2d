using NetDot2D.Cli.Authoring;
using NetDot2D.Pack;

internal static partial class UnitChecks
{
    private static void WidgetExport()
    {
        var tmp = Directory.CreateTempSubdirectory("netdot-controls-");
        try
        {
            string project = tmp.FullName;
            File.WriteAllText(Path.Combine(project, "project.godot"), """
                config_version=5
                [application]
                run/main_scene="res://Screen.tscn"
                """);

            ScenePack Export(string children)
            {
                File.WriteAllText(Path.Combine(project, "Screen.tscn"),
                    "[gd_scene format=3]\n[node name=\"Screen\" type=\"Control\"]\n" + children);
                string output = tmp.CreateSubdirectory(Guid.NewGuid().ToString("N")).FullName;
                new SourceExporter(project, output).Export(null, []);
                using var stream = File.OpenRead(Path.Combine(output, PackBinary.SceneFileName));
                return PackBinary.ReadScene(stream);
            }

            var scene = Export("""
                [node name="Tree" type="Tree" parent="."]
                columns = 4
                hide_root = true
                select_mode = 2
                column_titles_visible = true
                [node name="Input" type="LineEdit" parent="."]
                text = "word"
                placeholder_text = "Name"
                max_length = 10
                editable = false
                alignment = 2
                [node name="Switch" type="CheckButton" parent="."]
                button_pressed = true
                [node name="Slider" type="VSlider" parent="."]
                tick_count = 4
                ticks_position = 3
                value = 23
                [node name="Progress" type="ProgressBar" parent="."]
                fill_mode = 3
                show_percentage = false
                value = 33.5
                [node name="Select" type="OptionButton" parent="."]
                item_count = 2
                popup/item_0/text = "A"
                popup/item_1/text = "B"
                popup/item_1/id = 42
                selected = 1
                [node name="Default" type="Button" parent="."]
                [node name="OnDown" type="Button" parent="."]
                action_mode = 0
                [node name="Picture" type="TextureButton" parent="."]
                ignore_texture_size = true
                flip_h = true
                [node name="Tabs" type="TabContainer" parent="."]
                tabs_position = 1
                tab_0/hidden = true
                tab_1/title = "Other"
                [node name="First" type="Control" parent="Tabs"]
                [node name="Second" type="Control" parent="Tabs"]
                """);
            CommonUiRecord Widget(string name) => scene.Nodes.Single(n => n.Name == name).Ui!.Common!;
            Check(Widget("Tree").Tree is { Columns: 4, HideRoot: true, ColumnTitles: true, SelectMode: 2 }, "authored tree");
            Check(Widget("Input").LineEdit is
            {
                Text: "word", Placeholder: "Name", Editable: false, Alignment: 2,
                MaxLength: 10, ContextMenu: true, KeepEditing: false
            }, "authored line edit");
            Check(scene.Nodes.Single(n => n.Name == "Input").Ui is { Cursor: 1, FocusMode: 2 } &&
                scene.Nodes.Single(n => n.Name == "Tabs").Ui is { FocusMode: 0, Mouse: 1 } &&
                scene.Nodes.Single(n => n.Name == "Slider").Ui is { Horizontal: 0, Vertical: 1 }, "Godot 4.8 control defaults");
            Check(Widget("Switch").Button is { Toggle: true, Pressed: true, Alignment: 0 }, "authored check button");
            Check(Widget("Slider").Range is { Value: 23, Ticks: 4, TicksPosition: 3, Editable: true, CenterGrabber: false, Grabber: 16 }, "authored slider");
            Check(Widget("Progress").Range is { Value: 33.5, Step: .01, Fill: 3, Percentage: false }, "authored progress");
            Check(Widget("Select").Option is { Selected: 1, Items: [{ Text: "A" }, { Text: "B", Id: 42 }] }, "authored options");
            Check(Widget("Default").Caption is { Color: [.875f, .875f, .875f, 1], Spacing: 0, Vertical: 1 },
                "default button caption matches the reference exporter");
            Check(Widget("Default").Button?.Action == (int)Godot.BaseButton.ActionModeEnum.Release &&
                  Widget("OnDown").Button?.Action == (int)Godot.BaseButton.ActionModeEnum.Press, "default and explicit button activation");
            Check(Widget("Picture").TextureButton is { IgnoreSize: true, FlipH: true, Stretch: 2 }, "authored texture button");
            Check(Widget("Tabs").Tab is { Current: 1, Titles: ["First", "Other"], Position: 1, Hidden: [true, false] },
                "authored tabs use only direct control children");
            Reject(() => Export("""[node name="Invalid" type="Tree" parent="."]""" + "\ncolumns = 0"), "invalid Tree columns");
            Reject(() => Export("""[node name="Invalid" type="LineEdit" parent="."]""" + "\nunknown = true"), "unknown UI property");
            Console.WriteLine("PASS text export of widget defaults, ranges, selection, tabs and rejected properties");
        }
        finally { tmp.Delete(recursive: true); }
    }
}
