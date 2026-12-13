namespace NetDot2D.Cli;

internal static class MacBridgeExports
{
    // The arm64 package contains a thin Mach-O dylib. Inspect its external
    // definitions rather than trying to load it on a different build host.
    internal static bool Contains(string path, string symbol)
    {
        try
        {
            using var reader = new BinaryReader(File.OpenRead(path));
            var file = reader.BaseStream;
            if (reader.ReadUInt32() != 0xfeedfacf || reader.ReadUInt32() != 0x0100000c)
                throw new InvalidDataException("Expected a macOS arm64 Mach-O bridge.");
            file.Position = 16;
            uint commands = reader.ReadUInt32(), bytes = reader.ReadUInt32();
            long end = 32L + bytes;
            if (end > file.Length || commands > bytes / 8)
                throw new InvalidDataException("Invalid Mach-O load commands.");
            file.Position = 32;
            for (uint i = 0; i < commands; i++)
            {
                long start = file.Position;
                uint kind = reader.ReadUInt32(), size = reader.ReadUInt32();
                if (size < 8 || start + size > end)
                    throw new InvalidDataException("Invalid Mach-O load command.");
                if (kind == 2 && size == 24) // LC_SYMTAB, nlist_64 entries
                {
                    uint entries = reader.ReadUInt32(), count = reader.ReadUInt32();
                    uint strings = reader.ReadUInt32(), length = reader.ReadUInt32();
                    if (entries + 16L * count > file.Length || strings + (long)length > file.Length)
                        throw new InvalidDataException("Invalid Mach-O symbol table.");
                    var name = System.Text.Encoding.ASCII.GetBytes(symbol + "\0");
                    for (uint j = 0; j < count; j++)
                    {
                        file.Position = entries + 16L * j;
                        uint index = reader.ReadUInt32();
                        byte type = reader.ReadByte();
                        if (type != 0x0f || index + (long)name.Length > length)
                            continue; // Require a defined, non-private external section symbol.
                        file.Position = strings + (long)index;
                        if (reader.ReadBytes(name.Length).AsSpan().SequenceEqual(name))
                            return true;
                    }
                    return false;
                }
                file.Position = start + size;
            }
            return false;
        }
        catch (Exception e) when (e is EndOfStreamException or InvalidDataException)
        {
            throw new UsageException($"Invalid macOS native bridge: {path}: {e.Message}");
        }
    }
}
