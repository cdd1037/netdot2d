using Godot;
using NetDot2D.Runtime;

internal static partial class UnitChecks
{
    private static void FrameCapturePixels()
    {
        byte[] pixels = [1, 2, 3, 0, 4, 5, 6, 128, 7, 8, 9, 255, 10, 11, 12, 0];
        using var image = Image.CreateFromData(2, 2, false, Image.Format.Rgba8, pixels);
        using var output = new MemoryStream();
        PlayerHost.WritePpm(output, 2, 2, pixels);
        byte[] expected = [.. "P6\n2 2\n255\n"u8, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12];
        Check(output.ToArray().SequenceEqual(expected), "PPM drops alpha without crossing rows");
        Check(image.GetData()[3] == 0 && image.GetData()[7] == 128, "public image creation copies the input");
        using var transferred = Image.TakeRgba(2, 2, pixels);
        Check(transferred.GetData()[3] == 4, "internal readback uses the supplied pixels");
        Console.WriteLine("PASS in-place RGB capture and image snapshot ownership");
    }
}
