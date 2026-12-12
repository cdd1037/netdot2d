using System.Text.Json;
using System.Text.Json.Serialization;
using NetDot2D.Pack;

namespace NetDot2D.Cli;

internal static class PackInspection
{
    public static int Run(string operation, string input, string output)
    {
        // Decode before opening the output so a failed inspection never overwrites it.
        using var data = new MemoryStream();
        using (var source = operation == "inspect" && input.EndsWith(".ndpack", StringComparison.OrdinalIgnoreCase)
            ? PackArchive.Read(input).Open(PackBinary.SceneFileName) : File.OpenRead(input))
        {
            if (operation == "inspect")
            {
                Span<byte> header = stackalloc byte[4];
                source.ReadExactly(header);
                source.Position = 0;
                if (PackBinary.HasShaderHeader(header))
                    JsonSerializer.Serialize(data, PackBinary.ReadShader(source), DiagnosticPackJson.Default.ShaderDescriptor);
                else
                    JsonSerializer.Serialize(data, PackBinary.ReadScene(source), DiagnosticPackJson.Default.ScenePack);
            }
            else if (operation == "encode")
            {
                using var json = JsonDocument.Parse(source);
                if (json.RootElement.TryGetProperty("Blend", out _) || Path.GetFileName(Path.GetDirectoryName(Path.GetFullPath(output))) == "programs")
                    PackBinary.WriteShader(data, json.RootElement.Deserialize(DiagnosticPackJson.Default.ShaderDescriptor)
                        ?? throw new InvalidDataException("Missing shader descriptor."));
                else
                    PackBinary.WriteScene(data, json.RootElement.Deserialize(DiagnosticPackJson.Default.ScenePack)
                        ?? throw new InvalidDataException("Missing scene pack."));
            }
            else throw new UsageException("Use pack inspect INPUT OUTPUT or pack encode INPUT OUTPUT.");
        }
        data.Position = 0;
        using var destination = output == "-" ? Console.OpenStandardOutput() : File.Create(output);
        data.CopyTo(destination);
        return 0;
    }
}

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(ScenePack))]
[JsonSerializable(typeof(ShaderDescriptor))]
internal partial class DiagnosticPackJson : JsonSerializerContext;
