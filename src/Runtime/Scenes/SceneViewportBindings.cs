using Godot;
using NetDot2D.Pack;

namespace NetDot2D.Runtime;

internal sealed partial class SceneBinder
{
    private void BindViewport(Node n, NodeRecord r)
    {
        if (n is Window window && r.Window is { } embedded)
        {
            window.Title = embedded.Title; window.Position = new(embedded.X, embedded.Y);
            window.Size = new(embedded.Width, embedded.Height); window.Borderless = embedded.Borderless;
            window.Visible = embedded.Visible;
            if (embedded.Theme is { } windowTheme) window.Theme = BindTheme(windowTheme);
            if (embedded.ThemeType is { } windowType) window.ThemeTypeVariation = windowType;
#if NETDOT2D_TEXT
            if(embedded.TitleFont is {} fallback)window.DefaultTitleFont=_text!.SceneFont(fallback,embedded.TitleFontPath);
#endif
        }
        if (n is SubViewport viewport && r.OffscreenViewport is { } offscreen)
        {
            if (offscreen.UpdateMode is < 0 or > 4) throw new InvalidDataException("invalid SubViewport update mode");
            viewport.Size = new(offscreen.Width, offscreen.Height); viewport.TransparentBg = offscreen.Transparent;
            viewport.RenderTargetUpdateMode = (SubViewport.UpdateMode)offscreen.UpdateMode; viewport.GuiDisableInput = offscreen.DisableInput;
        }
        if (n is SubViewportContainer screen && r.ViewportDisplay is { } display)
        {
            screen.Stretch = display.Stretch; screen.StretchShrink = display.Shrink;
        }
    }

    private static void BindViewportTextures(NodeRecord[] records, Node[] nodes)
    {
        for (int i = 0; i < records.Length; i++)
            if (records[i].ViewportTexture is int source)
            {
                if ((uint)source >= (uint)nodes.Length || nodes[source] is not SubViewport viewport)
                    throw new InvalidDataException("invalid ViewportTexture source");
                switch (nodes[i])
                {
                    case Sprite2D sprite: sprite.Texture = viewport.GetTexture(); break;
                    case TextureRect image: image.Texture = viewport.GetTexture(); break;
                    default: throw new InvalidDataException("invalid ViewportTexture consumer");
                }
            }
    }
}
