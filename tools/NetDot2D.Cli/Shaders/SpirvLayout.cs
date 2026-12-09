using System.Runtime.InteropServices;

namespace NetDot2D.Cli.Shaders;

// Build-side check only. Compare the fixed canvas ABI, not SPIR-V result IDs
// or debug names, which the optimizer is free to replace or remove.
internal sealed class SpirvLayout
{
    private readonly SortedDictionary<(uint Set, uint Binding), string> _resources = new();
    private readonly Dictionary<uint, string> _inputs = new(), _outputs = new();

    public static bool Compatible((byte[] Vertex, byte[] Fragment) original, (byte[] Vertex, byte[] Fragment) optimized)
    {
        var v0 = Read(original.Vertex);
        var f0 = Read(original.Fragment);
        var v = Read(optimized.Vertex);
        var f = Read(optimized.Fragment);
        return v._resources.SequenceEqual(v0._resources) && f._resources.SequenceEqual(f0._resources) &&
            Subset(v._inputs, v0._inputs) && Subset(v._outputs, v0._outputs) &&
            Subset(f._inputs, f0._inputs) && Subset(f._inputs, v._outputs) &&
            f._outputs.Count == f0._outputs.Count && Subset(f._outputs, f0._outputs);
    }

    private static bool Subset(Dictionary<uint, string> a, Dictionary<uint, string> b) =>
        a.All(p => b.TryGetValue(p.Key, out var value) && p.Value == value);

    private static SpirvLayout Read(byte[] data)
    {
        if (!BitConverter.IsLittleEndian || data.Length < 20 || data.Length % 4 != 0)
            throw new InvalidDataException("Invalid SPIR-V word stream.");
        var words = MemoryMarshal.Cast<byte, uint>(data);
        if (words[0] != 0x07230203) throw new InvalidDataException("Invalid SPIR-V magic.");

        var decorations = new Dictionary<(uint Id, uint Kind), uint>();
        var offsets = new Dictionary<(uint Struct, uint Member), uint>();
        var types = new Dictionary<uint, (uint Op, uint[] Args)>();
        var constants = new Dictionary<uint, uint>();
        var variables = new List<(uint Type, uint Id, uint Storage)>();
        for (int i = 5; i < words.Length;)
        {
            int count = (int)(words[i] >> 16);
            if (count < 1 || count > words.Length - i) throw new InvalidDataException("Invalid SPIR-V instruction length.");
            uint op = words[i] & 0xffff;
            var args = words.Slice(i + 1, count - 1);
            switch (op)
            {
                case 71 when args.Length == 3: // OpDecorate
                    decorations.Add((args[0], args[1]), args[2]);
                    break;
                case 72 when args.Length == 4 && args[2] == 35: // OpMemberDecorate Offset
                    offsets.Add((args[0], args[1]), args[3]);
                    break;
                case >= 20 and <= 32 when args.Length > 0: // OpType*
                    types.Add(args[0], (op, args[1..].ToArray()));
                    break;
                case 43 when args.Length == 3: // OpConstant (32-bit array length)
                    constants.Add(args[1], args[2]);
                    break;
                case 59 when args.Length >= 3: // OpVariable
                    variables.Add((args[0], args[1], args[2]));
                    break;
            }
            i += count;
        }

        string Type(uint id, int depth = 0)
        {
            if (depth >= 16 || !types.TryGetValue(id, out var type))
                throw new InvalidDataException("Unsupported SPIR-V interface type.");
            var args = type.Args;
            string Child(uint child) => Type(child, depth + 1);
            return type.Op switch
            {
                20 or 21 or 22 or 26 => $"{type.Op}:{string.Join(',', args)}",
                23 or 24 or 25 => $"{type.Op}:{Child(args[0])}:{string.Join(',', args[1..])}",
                27 => $"27:{Child(args[0])}",
                28 when constants.TryGetValue(args[1], out var length) =>
                    $"28:{Child(args[0])}:{length}:{decorations.GetValueOrDefault((id, 6u))}", // ArrayStride
                30 => "30:" + string.Join(';', args.Select((t, i) => $"{offsets.GetValueOrDefault((id, (uint)i), uint.MaxValue)}:{Child(t)}")),
                32 => $"32:{args[0]}:{Child(args[1])}",
                _ => throw new InvalidDataException("Unsupported SPIR-V interface type.")
            };
        }

        var layout = new SpirvLayout();
        foreach (var (type, id, storage) in variables)
        {
            if (decorations.TryGetValue((id, 34), out var set) && decorations.TryGetValue((id, 33), out var binding))
                layout._resources.Add((set, binding), Type(type));
            else if ((storage is 1 or 3) && decorations.TryGetValue((id, 30), out var location))
            {
                var pointee = types[type].Args[1]; // Compare Input and Output without pointer storage class.
                (storage == 1 ? layout._inputs : layout._outputs).Add(location, Type(pointee));
            }
        }
        return layout;
    }
}
