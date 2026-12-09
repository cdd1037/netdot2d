namespace Godot;

// Godot names the hovered icon and background differently. Declare the keys
// here once so the defaults, measurement and drawing resolve the same entries.
internal static class SpinBoxTheme
{
    public enum State { Normal,Hover,Pressed,Disabled }
    public readonly record struct Keys(string Icon,string Background,string Tint);
    public const string CombinedIcon="updown";
    public const string FieldSeparator="field_and_buttons_separator";
    public const string ButtonSeparator="up_down_buttons_separator";

    private static readonly Keys[] Up=BuildKeys("up"),Down=BuildKeys("down");
    public static ReadOnlySpan<Keys> Buttons(bool up)=>up?Up:Down;
    public static Keys Get(bool up,State state)=>Buttons(up)[(int)state];

    private static Keys[] BuildKeys(string direction)=>
    [
        MakeKeys(direction,"",""),
        MakeKeys(direction,"_hover","_hovered"),
        MakeKeys(direction,"_pressed","_pressed"),
        MakeKeys(direction,"_disabled","_disabled"),
    ];

    private static Keys MakeKeys(string direction,string iconSuffix,string backgroundSuffix)=>
        new(direction+iconSuffix,direction+"_background"+backgroundSuffix,direction+iconSuffix+"_icon_modulate");

    public static void AddDefaults(Theme theme)
    {
        const string type=nameof(SpinBox);
        theme.SetConstant("buttons_width",type,16);
        theme.SetConstant("buttons_vertical_separation",type,0);
        theme.SetConstant("field_and_buttons_separation",type,2);
        theme.SetConstant("set_min_buttons_width_from_icons",type,1);
        theme.SetConstant("icon_max_width",type,0);

        var empty=new StyleBoxEmpty();
        StyleBox[] backgrounds=[empty,BuiltInTheme.RoundedField(new(.225f,.225f,.225f,.6f)),
            BuiltInTheme.RoundedField(new(0,0,0,.6f)),empty];
        AddButton(Up,Arrow(true));
        AddButton(Down,Arrow(false));
        theme.SetStylebox(FieldSeparator,type,empty);
        theme.SetStylebox(ButtonSeparator,type,empty);

        void AddButton(Keys[] states,Texture2D arrow)
        {
            for(int i=0;i<states.Length;i++)
            {
                var keys=states[i];
                theme.SetStylebox(keys.Background,type,backgrounds[i]);
                theme.SetIcon(keys.Icon,type,arrow);
                // Godot RC2 draws the built-in glyph unmodulated.
                theme.SetColor(keys.Tint,type,Colors.White);
            }
        }
    }

    private static Texture2D Arrow(bool up)
    {
        // Rasterized masks for the 16x8 white default chevrons; no SVG dependency.
        ReadOnlySpan<byte> alpha=Convert.FromBase64String(up
            ?"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAABpZwAAAAAAAAAAAAAAAAGJ//+IAQAAAAAAAAAAAAeo//v7/6YGAAAAAAAAABLC//JHSPP/wBEAAAAAAABi/+UwAAAx5v9dAAAAAAAAAHMdAAAAAB9xAAAAAAAAAAAAAAAAAAAAAAAAAAA="
            :"AAAAAAAAAAAAAAAAAAAAAAAAAAB4HwAAAAAhdQAAAAAAAABj/+czAAA06P9fAAAAAAAAEL//9EtM9P+9DwAAAAAAAAAGpP/8/P+iBQAAAAAAAAAAAAGE//+DAAAAAAAAAAAAAAAAAGRkAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=");
        var rgba=new byte[16*8*4];
        for(int y=0;y<8;y++)
        for(int x=0;x<16;x++)
        {
            int i=(y*16+x)*4;
            rgba[i]=rgba[i+1]=rgba[i+2]=255;
            rgba[i+3]=alpha[y*16+x];
        }
        using var image=Image.CreateFromData(16,8,false,Image.Format.Rgba8,rgba);
        return ImageTexture.CreateFromImage(image);
    }
}
