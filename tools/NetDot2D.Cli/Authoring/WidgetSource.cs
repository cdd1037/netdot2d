using NetDot2D.Pack;

namespace NetDot2D.Cli.Authoring;

internal sealed partial class SourceExporter
{
    private static RangeUiRecord ReadRange(NodeProperties p, double step) =>
        new(p.Number("min_value"), p.Number("max_value", 100), p.Number("step", step),
            p.Number("page"), p.Number("value"), p.Bool("rounded"), p.Bool("allow_greater"), p.Bool("allow_lesser"));

    private CommonUiRecord ReadWidget(AuthoredNode node, NodeProperties p, CommonUiRecord common, ThemeItem[] overrides)
    {
        switch (node.Kind)
        {
            case "HFlowContainer":
                return common with { FlowAlignment = p.Int("alignment", 0, 0, 2) };
            case "Tree":
                return common with
                {
                    Tree = new(p.Int("columns", 1, 1, 512), p.Bool("hide_root"),
                        p.Bool("column_titles_visible"), p.Int("select_mode", 0, 0, 2)),
                    Caption = Caption(node.Kind, overrides, "", 0)
                };
            case "LineEdit":
                int alignment = p.Int("alignment", 0, 0, 2);
                return common with
                {
                    LineEdit = new(p.Text("text"), p.Text("placeholder_text"), p.Bool("editable", true),
                        p.Bool("select_all_on_focus"), p.Int("max_length", 0, 0), p.Bool("context_menu_enabled", true),
                        p.Bool("clear_button_enabled"), alignment, p.Bool("keep_editing_on_text_submit")),
                    Caption = Caption(node.Kind, overrides, "", alignment)
                };
            case "HSlider" or "VSlider":
                return common with
                {
                    Range = ReadRange(p, 1) with
                    {
                        Editable = p.Bool("editable", true),
                        Scrollable = p.Bool("scrollable", true),
                        Ticks = p.Int("tick_count", 0, 0, 1024),
                        TicksOnBorders = p.Bool("ticks_on_borders"),
                        TicksPosition = p.Int("ticks_position", 0, 0, 3)
                    }
                };
            case "ProgressBar":
                bool percentage = p.Bool("show_percentage", true);
                bool indeterminate = p.Bool("indeterminate");
                return common with
                {
                    Range = ReadRange(p, .01) with
                    {
                        Percentage = percentage,
                        Fill = p.Int("fill_mode", 0, 0, 3),
                        Indeterminate = indeterminate
                    },
                    Caption = percentage && !indeterminate ? Caption(node.Kind, overrides, "", 1) : null
                };
            case "TextureButton":
                return common with
                {
                    Button = ReadButton(p, "", 0, false, false),
                    TextureButton = new(Icon("texture_normal"), Icon("texture_pressed"), Icon("texture_hover"),
                        Icon("texture_disabled"), Icon("texture_focused"), p.Int("stretch_mode", 2, 0, 6),
                        p.Bool("ignore_texture_size"), p.Bool("flip_h"), p.Bool("flip_v"))
                };
            case "OptionButton":
                int count = p.Int("item_count", 0, 0, 65536);
                var items = new OptionItem[count];
                for (int i = 0; i < count; i++)
                {
                    string prefix = $"popup/item_{i}/";
                    items[i] = new(p.Text(prefix + "text"), p.Int(prefix + "id", i), p.Bool(prefix + "disabled"),
                        p.Bool(prefix + "separator"), Icon(prefix + "icon"));
                }
                int selected = p.Int("selected", -1, -1, count - 1);
                return common with
                {
                    Button = ReadButton(p, p.Text("text"), p.Int("alignment", 0, 0, 2), true, true),
                    Option = new(selected, p.Bool("allow_reselect"), p.Bool("fit_to_longest_item", true), items)
                };
            case "TabContainer":
                return common with { Tab = ReadTabs(node, p) };
            default:
                return common;
        }

        string? Icon(string key) =>
            p.Pop(key) is { Value.Data: not null } icon ? Texture(External(icon)) : null;
    }

    private static ButtonUiRecord ReadButton(NodeProperties p, string text, int alignment, bool toggle, bool onPress) =>
        new(text, alignment, p.Bool("flat"), p.Bool("disabled"), p.Bool("toggle_mode", toggle),
            p.Bool("button_pressed"), p.Int("action_mode", onPress ? 0 : 1, 0, 1));

    private static TabRecord ReadTabs(AuthoredNode node, NodeProperties p)
    {
        var pages = node.Children.Where(child => PackNodeProfileSource.IsControl(child.Kind)).ToArray();
        var titles = new string[pages.Length];
        var disabled = new bool[pages.Length];
        var hidden = new bool[pages.Length];
        int first = -1;
        for (int i = 0; i < pages.Length; i++)
        {
            string prefix = $"tab_{i}/";
            titles[i] = p.Text(prefix + "title", pages[i].Name);
            disabled[i] = p.Bool(prefix + "disabled");
            hidden[i] = p.Bool(prefix + "hidden");
            if (first < 0 && !disabled[i] && !hidden[i]) first = i;
        }
        return new(p.Int("current_tab", first, -1, pages.Length - 1), p.Bool("tabs_visible", true),
            p.Bool("use_hidden_tabs_for_min_size"), titles, disabled, hidden, p.Int("tabs_position", 0, 0, 1));
    }
}
