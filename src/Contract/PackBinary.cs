using System.Buffers.Binary;
using System.Text;

namespace NetDot2D.Pack;

/// <summary>The binary scene and shader descriptor format used by the exporter and runtime.</summary>
public static partial class PackBinary
{
    public const string SceneFileName = "scene.ndb";
    public const string ShaderSuffix = ".ndb";
    private const uint SceneMagic = 0x09444e53; // SND, version
    private const uint ShaderMagic = 0x08444e48; // HND, version
    private const int MaxBytes = 128 * 1024 * 1024;
    private const int MaxStringBytes = 16 * 1024 * 1024;
    // Most names and keys fit on the stack. Never stack-allocate an unbounded length.
    private const int StackStringBytes = 256;
    private const int MaxEntries = 1_048_576;
    private const int MaxTotalEntries = 4 * MaxEntries;
    private static readonly UTF8Encoding Utf8 = new(false, true);

    public static ScenePack ReadScene(Stream stream) => Read(stream, SceneMagic, ReadScenePack);
    public static ShaderDescriptor ReadShader(Stream stream) => Read(stream, ShaderMagic, ReadShaderDescriptor);
    public static bool HasShaderHeader(ReadOnlySpan<byte> bytes) =>
        bytes.Length >= sizeof(uint) && BinaryPrimitives.ReadUInt32LittleEndian(bytes) == ShaderMagic;

    public static void WriteScene(Stream stream, ScenePack scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        if (scene.Version != ScenePack.CurrentVersion)
            throw new InvalidDataException($"Unsupported scene pack version {scene.Version}.");
        Write(stream, SceneMagic, scene, WriteScenePack);
    }

    public static void WriteShader(Stream stream, ShaderDescriptor shader)
    {
        ArgumentNullException.ThrowIfNull(shader);
        Write(stream, ShaderMagic, shader, WriteShaderDescriptor);
    }

    private static T Read<T>(Stream stream, uint magic, Func<Reader, T> decode)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var reader = new Reader(stream);
        try
        {
            if (reader.Fixed32() != magic)
                throw new InvalidDataException("Invalid NetDot2D binary pack type or version.");
            T value = decode(reader);
            if (stream.ReadByte() != -1)
                throw new InvalidDataException("Unexpected trailing bytes in NetDot2D binary pack.");
            return value;
        }
        catch (EndOfStreamException exception)
        {
            throw new InvalidDataException("Truncated NetDot2D binary pack.", exception);
        }
        catch (DecoderFallbackException exception)
        {
            throw new InvalidDataException("Invalid UTF-8 in NetDot2D binary pack.", exception);
        }
    }

    private static void Write<T>(Stream stream, uint magic, T value, Action<Writer, T> encode)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var writer = new Writer(stream);
        writer.Fixed32(magic);
        encode(writer, value);
    }

    // Signed integers use ZigZag varints. Floats and doubles keep exact IEEE bits.
    // A string marker is 0 for null, odd for a backreference, and otherwise (UTF-8 length + 1)*2.
    // Strings are interned across the whole document, including map keys.
    private sealed class Reader(Stream stream)
    {
        private readonly List<string> _strings = [];
        private int _remainingBytes = MaxBytes;
        private int _remainingEntries = MaxTotalEntries;

        private byte Byte()
        {
            Consume(1);
            int value = stream.ReadByte();
            return value < 0 ? throw new EndOfStreamException() : (byte)value;
        }

        private void Consume(int count)
        {
            if (count > _remainingBytes) throw new InvalidDataException("Binary pack exceeds its byte limit.");
            _remainingBytes -= count;
        }

        private void Fill(Span<byte> bytes)
        {
            Consume(bytes.Length);
            stream.ReadExactly(bytes);
        }

        public uint Fixed32()
        {
            Span<byte> bytes = stackalloc byte[4];
            Fill(bytes);
            return BinaryPrimitives.ReadUInt32LittleEndian(bytes);
        }

        public uint Mask(int bits)
        {
            uint value = UInt();
            if (bits < 32 && value >> bits != 0)
                throw new InvalidDataException("Invalid optional-field mask in binary pack.");
            return value;
        }

        public ulong WideMask(int bits)=>ReadUInt(bits);
        private uint UInt()=>(uint)ReadUInt(32);

        private ulong ReadUInt(int bits)
        {
            ulong value = 0;
            for (int shift = 0; shift < bits; shift += 7)
            {
                byte b = Byte();
                int remaining = bits - shift;
                if (remaining <= 7 && b >= (1 << remaining)) break;
                value |= (ulong)(b & 127) << shift;
                if (b < 128)
                {
                    if (shift > 0 && b == 0) break;
                    return value;
                }
            }
            throw new InvalidDataException("Invalid variable-length integer in binary pack.");
        }

        public int Int()
        {
            uint value = UInt();
            return (int)(value >> 1) ^ -(int)(value & 1);
        }

        public float Float() => BitConverter.Int32BitsToSingle((int)Fixed32());

        public double Double()
        {
            Span<byte> bytes = stackalloc byte[8];
            Fill(bytes);
            return BinaryPrimitives.ReadDoubleLittleEndian(bytes);
        }

        public bool Bool() => Byte() switch
        {
            0 => false,
            1 => true,
            _ => throw new InvalidDataException("Invalid Boolean in binary pack.")
        };

        public string String() => NullableString() ?? throw new InvalidDataException("Expected a non-null string in binary pack.");

        public string? NullableString()
        {
            uint marker = UInt();
            if (marker == 0) return null;
            uint index = marker >> 1;
            if ((marker & 1) != 0)
                return index < (uint)_strings.Count ? _strings[(int)index] : throw new InvalidDataException("Invalid binary pack string reference.");
            if (index > MaxStringBytes + 1 || _strings.Count == MaxEntries)
                throw new InvalidDataException("Binary pack exceeds its string limit.");
            int length = (int)index - 1;
            Consume(length);
            Span<byte> bytes = length <= StackStringBytes ? stackalloc byte[length] : new byte[length];
            stream.ReadExactly(bytes);
            string str = Utf8.GetString(bytes);
            _strings.Add(str);
            return str;
        }

        private int Count()
        {
            uint count = UInt();
            if (count > MaxEntries || count > _remainingEntries || count > _remainingBytes)
                throw new InvalidDataException("Binary pack exceeds its collection limit.");
            _remainingEntries -= (int)count;
            return (int)count;
        }

        public T[] Array<T>(Func<Reader, T> read)
        {
            int count = Count();
            if (count == 0) return [];
            var values = new T[count];
            for (int i = 0; i < count; i++) values[i] = read(this);
            return values;
        }

        public Dictionary<string, T> Map<T>(Func<Reader, T> read)
        {
            int count = Count();
            var values = new Dictionary<string, T>(StringComparer.Ordinal);
            for (int i = 0; i < count; i++)
                if (!values.TryAdd(String(), read(this)))
                    throw new InvalidDataException("Duplicate map key in binary pack.");
            return values;
        }
    }

    private sealed class Writer(Stream stream)
    {
        private readonly Dictionary<string, int> _strings = new(StringComparer.Ordinal);
        private int _remainingBytes = MaxBytes;
        private int _remainingEntries = MaxTotalEntries;

        private void Consume(int count)
        {
            if (count > _remainingBytes) throw new InvalidDataException("Binary pack exceeds its byte limit.");
            _remainingBytes -= count;
        }

        private void Bytes(ReadOnlySpan<byte> bytes)
        {
            Consume(bytes.Length);
            stream.Write(bytes);
        }

        private void Byte(byte value)
        {
            Consume(1);
            stream.WriteByte(value);
        }

        public void Fixed32(uint value)
        {
            Span<byte> bytes = stackalloc byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
            Bytes(bytes);
        }

        public void UInt(ulong value)
        {
            while (value >= 128)
            {
                Byte((byte)(value | 128));
                value >>= 7;
            }
            Byte((byte)value);
        }

        public void Int(int value) => UInt((uint)((value << 1) ^ (value >> 31)));
        public void Float(float value) => Fixed32((uint)BitConverter.SingleToInt32Bits(value));

        public void Double(double value)
        {
            Span<byte> bytes = stackalloc byte[8];
            BinaryPrimitives.WriteDoubleLittleEndian(bytes, value);
            Bytes(bytes);
        }

        public void Bool(bool value) => Byte(value ? (byte)1 : (byte)0);
        public void String(string value)
        {
            ArgumentNullException.ThrowIfNull(value);
            NullableString(value);
        }

        public void NullableString(string? value)
        {
            if (value is null) { UInt(0); return; }
            if (_strings.TryGetValue(value, out int index))
            {
                UInt((uint)(index * 2 + 1));
                return;
            }
            int length = Utf8.GetByteCount(value);
            if (length > MaxStringBytes || _strings.Count == MaxEntries)
                throw new InvalidDataException("Binary pack exceeds its string limit.");
            UInt((uint)((length + 1) * 2));
            Span<byte> bytes = length <= StackStringBytes ? stackalloc byte[length] : new byte[length];
            Utf8.GetBytes(value.AsSpan(), bytes);
            Bytes(bytes);
            _strings.Add(value, _strings.Count);
        }

        private void Count(int count)
        {
            if (count > MaxEntries || count > _remainingEntries)
                throw new InvalidDataException("Binary pack exceeds its collection limit.");
            _remainingEntries -= count;
            UInt((uint)count);
        }

        public void Array<T>(T[] values, Action<Writer, T> write)
        {
            Count(values.Length);
            foreach (T value in values) write(this, value);
        }

        public void Map<T>(Dictionary<string, T> values, Action<Writer, T> write)
        {
            Count(values.Count);
            foreach (string key in values.Keys.Order(StringComparer.Ordinal))
            {
                String(key);
                write(this, values[key]);
            }
        }
    }
}
