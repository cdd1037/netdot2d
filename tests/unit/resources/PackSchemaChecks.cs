using System.Collections;
using System.Text.Json;
using NetDot2D.Pack;

internal static partial class UnitChecks
{
    // Exercise every constructor parameter, including optional bits above 31. Only
    // tests use reflection. Both exporter and player use the static generated codec.
    private static void PackSchema()
    {
        var scene = (ScenePack)Populate(typeof(ScenePack));
        var shader = (ShaderDescriptor)Populate(typeof(ShaderDescriptor));
        RoundTrip(scene, PackBinary.WriteScene, PackBinary.ReadScene);
        RoundTrip(shader, PackBinary.WriteShader, PackBinary.ReadShader);

        var min = new ScenePack(ScenePack.CurrentVersion, 1, 1, []);
        Reject(() => Encode(min with { Canvas = new((CanvasAspect)255) }, PackBinary.WriteScene), "invalid canvas enum");
        Reject(() => Encode(min with { Canvas = new(CanvasAspect.Keep, Factor: float.NaN) }, PackBinary.WriteScene), "invalid canvas factor");
        Reject(() => Encode(min with { Actions = [new("bad", .1f, [new(3, 1)])] }, PackBinary.WriteScene), "unknown input kind");
        Reject(() => Encode(min with { Actions = [new("bad", .1f, [new(1, 1, 16)])] }, PackBinary.WriteScene), "unknown modifier");
        byte[] bytes = Encode(min with { Canvas = new(CanvasAspect.Keep) }, PackBinary.WriteScene);
        bytes[^1] = 0x7e; // Unknown enum value on the wire.
        Reject(() => PackBinary.ReadScene(new MemoryStream(bytes)), "invalid canvas enum in input");
        Console.WriteLine("PASS generated scene and shader schemas preserve all fields and reject invalid values");

        static void RoundTrip<T>(T expected, Action<Stream, T> encode, Func<Stream, T> decode)
        {
            var bytes = Encode(expected, encode);
            var actual = decode(new MemoryStream(bytes));
            Check(JsonSerializer.Serialize(actual) == JsonSerializer.Serialize(expected), $"{typeof(T).Name} all fields");
            Check(bytes.SequenceEqual(Encode(actual, encode)), $"{typeof(T).Name} stable encoding");
        }

        static object Populate(Type type)
        {
            type = Nullable.GetUnderlyingType(type) ?? type;
            if (type == typeof(string)) return "值";
            if (type == typeof(int)) return 2;
            if (type == typeof(float)) return .75f;
            if (type == typeof(double)) return 2.5;
            if (type == typeof(bool)) return true;
            if (type.IsEnum) return Enum.GetValues(type).GetValue(Enum.GetValues(type).Length - 1)!;
            if (type.IsArray)
            {
                var element = type.GetElementType()!;
                var array = Array.CreateInstance(element, element == typeof(float) ? 4 : 1);
                for (int i = 0; i < array.Length; i++) array.SetValue(Populate(element), i);
                return array;
            }
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Dictionary<,>))
            {
                var map = (IDictionary)Activator.CreateInstance(type)!;
                map.Add("key", Populate(type.GetGenericArguments()[1]));
                return map;
            }
            var ctor = type.GetConstructors().Single();
            var args = ctor.GetParameters().Select(p =>
            {
                if (type == typeof(ScenePack) && p.Name == nameof(ScenePack.Version)) return ScenePack.CurrentVersion;
                if (p.DefaultValue is bool flag) return !flag;
                if (p.DefaultValue is int value && value == 2) return 1;
                return Populate(p.ParameterType);
            }).ToArray();
            return ctor.Invoke(args);
        }
    }
}
