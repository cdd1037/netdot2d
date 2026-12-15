namespace Godot;

public record struct Color(float R, float G, float B, float A = 1)
{
    public static Color Color8(byte r, byte g, byte b, byte a = 255) => new(r / 255f, g / 255f, b / 255f, a / 255f);
    public readonly Color Lerp(Color other, float weight) => new(
        Mathf.Lerp(R, other.R, weight), Mathf.Lerp(G, other.G, weight), Mathf.Lerp(B, other.B, weight), Mathf.Lerp(A, other.A, weight));
    public static Color operator *(Color a, Color b) => new(a.R * b.R, a.G * b.G, a.B * b.B, a.A * b.A);
    public Color(Color color, float alpha) : this(color.R, color.G, color.B, alpha) { }
    public Color(string html) : this(ParseHex(html), true) { }
    private Color(uint rgba, bool _) : this((rgba >> 24) / 255f, ((rgba >> 16) & 255) / 255f, ((rgba >> 8) & 255) / 255f, (rgba & 255) / 255f) { }
    public readonly int R8 => Channel(R);
    public readonly int G8 => Channel(G);
    public readonly int B8 => Channel(B);
    public readonly int A8 => Channel(A);
    private static int Channel(float v) => Math.Clamp((int)MathF.Floor(v * 255 + .5f), 0, 255);
    public static Color FromHtml(ReadOnlySpan<char> rgba) => new(rgba.ToString());
    public static Color FromHsv(float hue, float saturation, float value, float alpha = 1)
    {
        if (saturation == 0) return new(value, value, value, alpha);
        float h = (hue - MathF.Floor(hue)) * 6;
        int i = (int)h;
        float f = h - i, p = value * (1 - saturation), q = value * (1 - saturation * f), t = value * (1 - saturation * (1 - f));
        return i switch
        {
            0 => new(value, t, p, alpha),
            1 => new(q, value, p, alpha),
            2 => new(p, value, t, alpha),
            3 => new(p, q, value, alpha),
            4 => new(t, p, value, alpha),
            _ => new(value, p, q, alpha)
        };
    }
    private static uint ParseHex(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var hex = value.AsSpan();
        if (!hex.IsEmpty && hex[0] == '#') hex = hex[1..];
        if (hex.Length is not (3 or 4 or 6 or 8) || !uint.TryParse(hex, System.Globalization.NumberStyles.AllowHexSpecifier,
            System.Globalization.CultureInfo.InvariantCulture, out uint n))
            throw new FormatException("Color expects RGB or RGBA hexadecimal");
        if (hex.Length <= 4)
        {
            uint expanded = 0;
            for (int i = hex.Length - 1; i >= 0; i--) expanded = (expanded << 8) | (((n >> (4 * i)) & 15) * 17);
            n = expanded;
        }
        return hex.Length is 3 or 6 ? (n << 8) | 255 : n;
    }
}
public static class Colors
{
    public static Color White => new(1, 1, 1);
    public static Color Black => new(0, 0, 0);
    public static Color Transparent => default;
    public static Color Red => new(1, 0, 0);
    public static Color Green => new(0, 1, 0);
    public static Color Blue => new(0, 0, 1);
    public static Color LightGray => new("d3d3d3");
    public static Color Gray => new("bebebe");
    public static Color WebGray => new("808080");
    public static Color DimGray => new("696969");
    public static Color DarkGray => new("a9a9a9");
    public static Color Silver => new("c0c0c0");
    public static Color DarkBlue => new("00008b");
    public static Color Plum => new("dda0dd");
    public static Color LightSalmon => new("ffa07a");
    public static Color CornflowerBlue => new("6495ed");
    public static Color Gold => new("ffd700");
    public static Color Magenta => new("ff00ff");
    public static Color Orange => new("ffa500");
    public static Color Yellow => new("ffff00");
    public static Color OrangeRed => new("ff4500");
    public static Color LightGreen => new("90ee90");
}
