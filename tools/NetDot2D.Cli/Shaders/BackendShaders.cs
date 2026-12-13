using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using NetDot2D.Pack;

namespace NetDot2D.Cli.Shaders;

internal sealed partial class BackendShaders(string cross, string? dxc)
{
    internal static BackendShaders? For(PackGpuBackend backend) => backend == PackGpuBackend.Vulkan ? null :
        new(Find("spirv-cross", "NETDOT2D_SPIRV_CROSS"),
            backend == PackGpuBackend.D3D12 ? Find("dxc", "NETDOT2D_DXC") : null);
    internal string[] Executables => dxc is null ? [cross] : [cross, dxc];

    internal void Convert(string programs, CancellationToken token)
    {
        foreach (string vertex in Directory.GetFiles(programs, "*.vert.spv").Order(StringComparer.Ordinal))
        {
            string key = vertex[..^".vert.spv".Length];
            string fragment = key + ".frag.spv";
            if (dxc is null)
            {
                ConvertMetal(cross, vertex, "vert", "nd_vertex", token);
                ConvertMetal(cross, fragment, "frag", "nd_fragment", token);
            }
            else
            {
                string vs = vertex + ".hlsl", ps = fragment + ".hlsl";
                Run(cross, [vertex, "--hlsl", "--shader-model", "60", "--output", vs], token);
                Run(cross, [fragment, "--hlsl", "--shader-model", "60", "--output", ps], token);
                LinkHlsl(vs, ps);
                CompileDxil(dxc, vs, key + ".vert.dxil", "vs_6_0", token);
                CompileDxil(dxc, ps, key + ".frag.dxil", "ps_6_0", token);
                File.Delete(vs);
                File.Delete(ps);
            }
            File.Delete(vertex);
            File.Delete(fragment);
        }
    }

    private static void ConvertMetal(string cross, string path, string stage, string entry, CancellationToken token)
    {
        string output = Path.ChangeExtension(path, ".msl");
        // NetDot2D's canvas UBO, texture and sampler bindings each start at 0.
        // Preserve the numbers even when a shader leaves earlier slots unused.
        Run(cross, [path, "--msl", "--msl-decoration-binding", "--rename-entry-point", "main", entry, stage, "--output", output], token);
        using var stream = new FileStream(output, FileMode.Append);
        stream.WriteByte(0); // Keep a C-string terminator outside the SDL source byte count.
    }

    private static void CompileDxil(string dxc, string input, string output, string profile, CancellationToken token)
    {
        Run(dxc, ["-T", profile, "-E", "main", "-O3", "-Qstrip_debug", "-Qstrip_reflect",
            "-pack-prefix-stable", "-Fo", output, input], token);
        var bytes = File.ReadAllBytes(output);
        if (bytes.Length < 32 || !bytes.AsSpan().StartsWith("DXBC"u8) ||
            bytes.AsSpan(4, 16).IndexOfAnyExcept((byte)0) < 0)
            throw new ToolException($"DXC did not produce a signed DXIL container for {Path.GetFileName(input)}. Use a DXC distribution with its DXIL validator.");
    }

    // Shader model 6 links by signature register as well as semantic. Give the
    // pixel shader the same declared prefix as the vertex output, including position.
    private static void LinkHlsl(string vertex, string fragment)
    {
        string vs = File.ReadAllText(vertex), ps = File.ReadAllText(fragment);
        var output = HlslStruct().Matches(vs).SingleOrDefault(m => m.Groups[1].Value == "Output");
        var input = HlslStruct().Matches(ps).SingleOrDefault(m => m.Groups[1].Value == "Input");
        if (output is null || input is null)
        {
            if (input is null) return;
            throw new ToolException("SPIRV-Cross did not emit a vertex output signature.");
        }

        var fields = ReadFields(output, vertex).OrderBy(f => f.Semantic == "SV_Position" ? 0 : 1).ToArray();
        var expected = ReadFields(input, fragment).ToDictionary(f => f.Semantic, StringComparer.Ordinal);
        if (fields.Length == 0 || fields[0].Semantic != "SV_Position" ||
            expected.Values.Any(f => !fields.Any(v => v.Semantic == f.Semantic && v.Type == f.Type)))
            throw new ToolException($"Incompatible vertex/pixel shader signatures: {Path.GetFileName(vertex)}.");

        static string Replace(string source, Group body, IEnumerable<(string Type, string Name, string Semantic)> fields)
        {
            var text = new StringBuilder("\n");
            foreach (var f in fields) text.Append("    ").Append(f.Type).Append(' ').Append(f.Name).Append(" : ").Append(f.Semantic).Append(";\n");
            return source[..body.Index] + text + source[(body.Index + body.Length)..];
        }
        File.WriteAllText(vertex, Replace(vs, output.Groups[2], fields));
        File.WriteAllText(fragment, Replace(ps, input.Groups[2], fields.Select((f, i) =>
            (f.Type, expected.TryGetValue(f.Semantic, out var value) ? value.Name : $"ndUnused{i}", f.Semantic))));
    }

    private static IEnumerable<(string Type, string Name, string Semantic)> ReadFields(Match match, string path)
    {
        foreach (var line in match.Groups[2].Value.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var field = HlslField().Match(line);
            if (!field.Success)
                throw new ToolException($"Unrecognized SPIRV-Cross signature in {Path.GetFileName(path)}: {line}");
            yield return (field.Groups[1].Value, field.Groups[2].Value, field.Groups[3].Value);
        }
    }

    [GeneratedRegex(@"struct SPIRV_Cross_(Input|Output)\s*\{([^}]*)\};")]
    private static partial Regex HlslStruct();
    [GeneratedRegex(@"^(.+?)\s+(\w+)\s*:\s*(\w+)\s*;$")]
    private static partial Regex HlslField();

    private static string Find(string tool, string variable)
    {
        string name = OperatingSystem.IsWindows() ? tool + ".exe" : tool;
        var configured = Environment.GetEnvironmentVariable(variable);
        if (!string.IsNullOrWhiteSpace(configured))
        {
            string path = Path.GetFullPath(configured);
            if (File.Exists(path)) return path;
            throw new ToolException($"{variable} does not point to a file: {path}");
        }
        foreach (string directory in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            string path = Path.Combine(directory.Trim('"'), name);
            if (File.Exists(path)) return Path.GetFullPath(path);
        }
        throw new ToolException($"Publishing this GPU backend requires {name}. Install it on the build host or set {variable} to its executable path.");
    }

    private static void Run(string tool, string[] arguments, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var info = new ProcessStartInfo(tool) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string argument in arguments) info.ArgumentList.Add(argument);
        using var process = new Process { StartInfo = info };
        try { process.Start(); }
        catch (System.ComponentModel.Win32Exception e)
        {
            throw new ToolException($"Cannot start {tool}: {e.Message}");
        }
        using var stop = token.Register(() =>
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        });
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        token.ThrowIfCancellationRequested();
        string log = (stderr.GetAwaiter().GetResult() + stdout.GetAwaiter().GetResult()).Trim();
        if (process.ExitCode != 0)
            throw new ToolException($"{Path.GetFileName(tool)} failed for {Path.GetFileName(arguments[0])}: {log}");
    }
}
