using System.Buffers.Binary;

namespace NetDot2D.Pack;

// Packed textures are two little-endian dimensions followed by tightly packed RGBA8.
internal static class PackTexture
{
    public const string Suffix = ".rgba";
    internal const int HeaderSize = 8;
    private const int MaxSide = 4096;

    public static bool IsKey(string? key)
    {
        if (key is not { Length: 69 } || !key.EndsWith(Suffix, StringComparison.Ordinal)) return false;
        foreach (char c in key.AsSpan(0, 64))
            if (!char.IsAsciiHexDigitLower(c)) return false;
        return true;
    }

    public static byte[] Encode(int width, int height, ReadOnlySpan<byte> pixels)
    {
        if (pixels.Length != PixelLength(width, height))
            throw new InvalidDataException("invalid RGBA pixel length");
        byte[] data = new byte[HeaderSize + pixels.Length];
        WriteHeader(data, width, height);
        pixels.CopyTo(data.AsSpan(HeaderSize));
        return data;
    }

    internal static void WriteHeader(Span<byte> header, int width, int height)
    {
        BinaryPrimitives.WriteInt32LittleEndian(header, width);
        BinaryPrimitives.WriteInt32LittleEndian(header[4..], height);
    }

    public static int ReadHeader(Stream stream, out int width, out int height)
    {
        long length = stream.Length - stream.Position;
        if (length < HeaderSize || length > HeaderSize + 4L * MaxSide * MaxSide)
            throw new InvalidDataException("bad RGBA length");
        Span<byte> header = stackalloc byte[HeaderSize];
        stream.ReadExactly(header);
        width = BinaryPrimitives.ReadInt32LittleEndian(header);
        height = BinaryPrimitives.ReadInt32LittleEndian(header[4..]);
        int pixelLength = PixelLength(width, height);
        if (length != HeaderSize + pixelLength)
            throw new InvalidDataException("invalid RGBA pixel length");
        return pixelLength;
    }

    private static int PixelLength(int width, int height)
    {
        if (width is < 1 or > MaxSide || height is < 1 or > MaxSide)
            throw new InvalidDataException("invalid RGBA dimensions");
        return 4 * width * height;
    }
}
