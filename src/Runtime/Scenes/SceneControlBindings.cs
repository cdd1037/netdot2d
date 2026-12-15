using Godot;
using NetDot2D.Pack;

namespace NetDot2D.Runtime;

internal sealed partial class SceneBinder
{
    private void BindControl(Control c, NodeRecord r)
    {
        if (r.Ui is { } u)
        {
            if (u.Anchors.Length != 4 || u.Offsets.Length != 4) throw new InvalidDataException("invalid UI geometry");
            // Geometry is mutable. Copy into this instance's existing storage.
            u.Anchors.CopyTo(c.Anchors, 0);
            u.Offsets.CopyTo(c.Offsets, 0);
            c.Minimum = new(u.MinWidth, u.MinHeight);
            c.Scale = new(u.ScaleX, u.ScaleY); c.Rotation = u.Rotation; c.PivotOffset = new(u.PivotX, u.PivotY);
            c.HorizontalFlags = u.Horizontal; c.VerticalFlags = u.Vertical; c.Stretch = u.Stretch;
            c.FocusMode = (Control.FocusModeEnum)u.FocusMode;
            if (u.FocusNeighbors is { } neighbors)
            {
                if (neighbors.Length != 4) throw new InvalidDataException("expected four focus neighbor paths");
                for (int i = 0; i < 4; i++) c.SetFocusNeighbor((Side)i, neighbors[i]);
            }
            c.Visible = u.Visible; c.MouseFilter = (Control.MouseFilterEnum)u.Mouse;
            if (u.ThemeType is { } variation) c.ThemeTypeVariation = variation;
            if (u.Tooltip is { } tooltip) c.TooltipText = tooltip;
            c.MouseDefaultCursorShape = (Control.CursorShape)u.Cursor;
            c.ClipContents = u.Clip; c.MouseForcePassScrollEvents = u.PassScroll;
            if (u.ClipChildren is < 0 or > 2) throw new InvalidDataException("invalid clip_children mode");
            c.ClipChildren = (CanvasItem.ClipChildrenMode)u.ClipChildren;
            c.GrowHorizontal = (Control.GrowDirection)u.GrowX; c.GrowVertical = (Control.GrowDirection)u.GrowY;
            if (u.Common is { } common) BindCommon(c, common);
            if (c is BoxContainer box)
            {
                if (u.BoxAlignment is < 0 or > 2) throw new InvalidDataException("invalid box alignment");
                box.Separation = u.Separation; box.Alignment = (BoxContainer.AlignmentMode)u.BoxAlignment; box.ReverseSort = u.BoxReverseSort;
            }
        }
        else
        {
            c.Offsets = [r.X, r.Y, r.X + r.Width, r.Y + r.Height];
            if (c is Button) c.FocusMode = Control.FocusModeEnum.All;
        }
    }

    private static void BindTabTitles(NodeRecord[] records, Node[] nodes)
    {
        for (int i = 0; i < records.Length; i++)
            if (records[i].Ui?.Common?.Tab is { } tab && nodes[i] is TabContainer tabs)
            {
                if (tab.Titles.Length != tabs.GetTabCount() || tab.Disabled.Length != tab.Titles.Length || (tab.Hidden is { } hidden && hidden.Length != tab.Titles.Length) || tab.Current < -1 || tab.Current >= tab.Titles.Length)
                    throw new InvalidDataException("invalid scene tabs");
                for (int t = 0; t < tab.Titles.Length; t++)
                {
                    tabs.SetTabTitle(t, tab.Titles[t]);
                    tabs.SetTabDisabled(t, tab.Disabled[t]);
                    tabs.SetTabHidden(t, tab.Hidden?[t] ?? false);
                }
                if (tab.Titles.Length > 0) tabs.CurrentTab = tab.Current;
            }
    }
    internal void BindRichTextLabel(RichTextLabel richLabel, NodeRecord node)
    {
        if (node.Ui?.Common is not { } common) return;
        if (common.RichText is { } rich)
        {
            var focus = richLabel.FocusMode; richLabel.Text = rich.Text; richLabel.BbcodeEnabled = rich.Bbcode; richLabel.FitContent = rich.Fit;
            richLabel.ScrollActive = rich.Scroll; richLabel.ScrollFollowing = rich.Follow; richLabel.AutowrapMode = (TextServer.AutowrapMode)rich.Wrap;
            richLabel.SelectionEnabled = rich.Selectable; richLabel.FocusMode = focus; richLabel.VisibleCharacters = rich.Characters;
            richLabel.VisibleCharactersBehavior = (TextServer.VisibleCharactersBehavior)rich.VisibleBehavior;
            richLabel.HorizontalAlignment = (HorizontalAlignment)rich.Alignment;
            if (rich.FontFit is { } fit)
            {
                richLabel.MinimumFontSize = fit.Minimum; richLabel.MaximumFontSize = fit.Maximum; richLabel.ResizeFontToFit = fit.Enabled;
            }
        }
#if NETDOT2D_TEXT
        if(common.Caption is {} caption)_text!.BindRichCaption(richLabel,caption);
#endif
    }
    internal void BindLineEdit(LineEdit line, NodeRecord node)
    {
        if (node.Ui?.Common?.LineEdit is not { } entry) return;
        line.MaxLength = entry.MaxLength; line.Text = entry.Text; line.PlaceholderText = entry.Placeholder;
        line.Editable = entry.Editable; line.SelectAllOnFocus = entry.SelectAll; line.ContextMenuEnabled = entry.ContextMenu;
        line.ClearButtonEnabled = entry.Clear; line.Alignment = (HorizontalAlignment)entry.Alignment; line.KeepEditingOnTextSubmit = entry.KeepEditing;
    }
    internal void BindOptionButton(OptionButton options, NodeRecord node)
    {
        if (node.Ui?.Common?.Option is not { } option) return;
        options.AllowReselect = option.AllowReselect; options.FitToLongestItem = option.Fit;
        foreach (var item in option.Items)
        {
            if (item.Separator) options.GetPopup().AddSeparator(item.Text);
            else if (_assets.Load(item.Icon) is { } icon) options.AddIconItem(icon, item.Text, item.Id);
            else options.AddItem(item.Text, item.Id);
            options.SetItemId(options.ItemCount - 1, item.Id); options.SetItemDisabled(options.ItemCount - 1, item.Disabled);
        }
        options.Selected = option.Selected;
    }
    internal void BindSpinBox(SpinBox spin, NodeRecord node)
    {
        if (node.Ui?.Common?.Spin is not { } number) return;
        spin.Format = number.Format; spin.PluralFormat = number.PluralFormat;
        spin.FormatAutoTranslateMode = (Node.AutoTranslateModeEnum)number.FormatAutoTranslateMode;
        spin.Editable = number.Editable; spin.SelectAllOnFocus = number.SelectAll;
        spin.UpdateOnTextChanged = number.Update; spin.CustomArrowStep = number.Arrow; spin.Alignment = (HorizontalAlignment)number.Alignment;
    }
    internal void BindFileDialog(FileDialog dialog, NodeRecord node)
    {
        if (node.FileDialog is not { } spec) return;
        dialog.FileMode = (FileDialog.FileModeEnum)spec.Mode; dialog.Access = (FileDialog.AccessEnum)spec.Access;
        if (!string.IsNullOrEmpty(spec.Title)) dialog.Title = spec.Title;
        dialog.UseNativeDialog = spec.Native; dialog.Filters = spec.Filters;
    }
    internal void BindTree(Tree tree, NodeRecord node)
    {
        if (node.Ui?.Common is not { } common) return;
        if (common.Tree is { } treeSpec)
        {
            if (treeSpec.Columns is < 1 or > 512 || treeSpec.SelectMode is < 0 or > 2) throw new InvalidDataException("invalid scene Tree");
            tree.Columns = treeSpec.Columns; tree.HideRoot = treeSpec.HideRoot;
            tree.ColumnTitlesVisible = treeSpec.ColumnTitles; tree.SelectMode = (Tree.SelectModeEnum)treeSpec.SelectMode;
        }
#if NETDOT2D_TEXT
        if(common.Caption is {} caption)_text!.BindDirectCaption(tree,caption);
#endif
    }
    private void BindCommon(Control control, CommonUiRecord record)
    {
        if (record.Panel is { } panelStyle && control is PanelContainer container)
        {
            if (panelStyle.Color.Length != 4 || panelStyle.Color.Any(x => !float.IsFinite(x)) ||
                panelStyle.Margins.Length != 4 || panelStyle.Margins.Any(x => !float.IsFinite(x) || x < 0))
                throw new InvalidDataException("invalid panel stylebox");
            container.ExportedFallback = new StyleBoxFlat
            {
                BgColor = new(panelStyle.Color[0], panelStyle.Color[1], panelStyle.Color[2], panelStyle.Color[3]),
                ContentMarginLeft = panelStyle.Margins[0],
                ContentMarginTop = panelStyle.Margins[1],
                ContentMarginRight = panelStyle.Margins[2],
                ContentMarginBottom = panelStyle.Margins[3],
            };
        }
        if (record.Scroll is { } scroll && control is ScrollContainer sc)
        {
            if (scroll.Horizontal is < 0 or > 5 || scroll.Vertical is < 0 or > 5 ||
               !float.IsFinite(scroll.HThickness) || !float.IsFinite(scroll.VThickness))
                throw new InvalidDataException("invalid scroll settings");
            sc.ClipContents = true;
            sc.HorizontalScrollMode = (ScrollContainer.ScrollMode)scroll.Horizontal;
            sc.VerticalScrollMode = (ScrollContainer.ScrollMode)scroll.Vertical;
            sc.ScrollHorizontal = scroll.X; sc.ScrollVertical = scroll.Y;
            sc.FollowFocus = scroll.Follow; sc.ScrollHorizontalByDefault = scroll.HorizontalDefault; sc.DrawFocusBorder = scroll.DrawFocusBorder;
            sc.HThickness = scroll.HThickness; sc.VThickness = scroll.VThickness;
            sc.HSeparation = scroll.HSeparation; sc.VSeparation = scroll.VSeparation;
            sc.GetHScrollBar().CustomStep = scroll.HStep; sc.GetVScrollBar().CustomStep = scroll.VStep;
        }
        if (record.Color is { } c)
        {
            if (c.Length != 4 || c.Any(x => !float.IsFinite(x))) throw new InvalidDataException("invalid control color");
            Color t = new(c[0], c[1], c[2], c[3]);
            if (control is ColorRect rect) rect.Color = t;
            if (control is Panel panel) panel.Background = t;
        }
        if (record.Image is { } i && control is TextureRect image)
        {
            if (i.Expand is < 0 or > 1 || i.Stretch is < 0 or > 6) throw new InvalidDataException("unsupported texture mode");
            image.Texture = _assets.Load(i.Asset); image.ExpandMode = (TextureRect.ExpandModeEnum)i.Expand;
            image.StretchMode = (TextureRect.StretchModeEnum)i.Stretch; image.FlipH = i.FlipH; image.FlipV = i.FlipV;
        }
        if (record.Container is { } ctn)
        {
            if (control is MarginContainer m && ctn.Margins is [var l, var t, var r, var b])
            { m.MarginLeft = l; m.MarginTop = t; m.MarginRight = r; m.MarginBottom = b; }
            if (control is CenterContainer center) center.UseTopLeft = ctn.TopLeft;
            if (control is GridContainer g) { g.Columns = ctn.Columns; g.HSeparation = ctn.HSeparation; g.VSeparation = ctn.VSeparation; }
        }
        if (record.Theme is { } theme) control.Theme = BindTheme(theme);
        if (record.Overrides is { } overrides) foreach (var item in overrides) BindThemeItem(control, null, item);
        if (record.TextureButton is { } pic && control is TextureButton textureButton)
        {
            textureButton.TextureNormal = _assets.Load(pic.Normal); textureButton.TexturePressed = _assets.Load(pic.Pressed);
            textureButton.TextureHover = _assets.Load(pic.Hover); textureButton.TextureDisabled = _assets.Load(pic.Disabled);
            textureButton.TextureFocused = _assets.Load(pic.Focused); textureButton.StretchMode = (TextureButton.StretchModeEnum)pic.Stretch;
            textureButton.IgnoreTextureSize = pic.IgnoreSize; textureButton.FlipH = pic.FlipH; textureButton.FlipV = pic.FlipV;
        }
        if (record.Button is { } btt && control is BaseButton button)
        {
            if (button is Button ordinary) { ordinary.Text = btt.Text; ordinary.Alignment = (HorizontalAlignment)btt.Alignment; ordinary.Flat = btt.Flat; }
            button.Disabled = btt.Disabled; button.ToggleMode = btt.Toggle;
            button.SetPressedNoSignal(btt.Pressed); button.ActionMode = (BaseButton.ActionModeEnum)btt.Action;
        }
        if (record.FlowAlignment is { } alignment && control is HFlowContainer flow) flow.Alignment = (HFlowContainer.AlignmentMode)alignment;
        if (record.Tab is { } tab && control is TabContainer tabs)
        {
            if (tab.Position is < 0 or > 1) throw new InvalidDataException("invalid scene tab position");
            tabs.TabsVisible = tab.Visible; tabs.UseHiddenTabsForMinSize = tab.HiddenForMinimum;
            tabs.TabsPosition = (TabContainer.TabPosition)tab.Position;
        }
        if (record.Range is { } range && control is Godot.Range value)
        {
            value.MinValue = range.Min; value.MaxValue = range.Max; value.Step = range.Step; value.Page = range.Page;
            value.Rounded = range.Rounded; value.AllowGreater = range.AllowGreater; value.AllowLesser = range.AllowLesser;
            value.SetValueNoSignal(range.Value);
            if (control is Slider s)
            {
                s.Editable = range.Editable; s.Scrollable = range.Scrollable; s.TickCount = Math.Clamp(range.Ticks, 0, 1024);
                s.TicksOnBorders = range.TicksOnBorders; s.TicksPosition = (Slider.TickPosition)range.TicksPosition; s.CenterGrabber = range.CenterGrabber; s.GrabberSpan = range.Grabber;
            }
            if (control is ProgressBar p) { p.ShowPercentage = range.Percentage; p.FillMode = range.Fill; p.Indeterminate = range.Indeterminate; }
        }
#if NETDOT2D_TEXT
        if(record.Caption is {} caption)_text!.BindCaption(control,caption);
#endif
    }
}
