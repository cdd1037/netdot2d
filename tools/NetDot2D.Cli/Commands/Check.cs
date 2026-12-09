namespace NetDot2D.Cli;

internal sealed partial class Workspace
{
    private static void RequireLinux(string operation)
    {
        if (!OperatingSystem.IsLinux())
            throw new UsageException($"{operation} currently requires Linux. Use check smoke, check unit or check list on other platforms.");
    }

    private static readonly string[] Modules = ["audio", "platform", "rendering", "resources", "scene", "ui", "workflow"];
    private IEnumerable<(string Name, string Path)> Probes(string? module = null)
    {
        foreach (var area in module is null ? Modules : [module])
            foreach (var path in Directory.EnumerateFiles(Repo($"tests/{area}"), "check.sh", SearchOption.AllDirectories))
                yield return (Path.GetFileName(Path.GetDirectoryName(path)!), path);
    }

    internal async Task<int> Check(string[] args)
    {
        switch (args)
        {
            case []:
            case ["unit"]:
                return await Run(Dotnet, ["run", "--project", Repo("tests/unit/NetDot2D.Checks.csproj"), "-c", "Release"]);
            case ["smoke"]:
                var path = await Build("full", null, "jit");
                await Run(Path.Combine(path, "netdot2d"+GetNativeTarget().ExeSuffix), [Path.Combine(path, "pack"), Path.Combine(path, "dev.ppm"), "--text"],
                    work: path, timeoutSeconds: 30, env: new Dictionary<string, string>
                    { ["SDL_VIDEODRIVER"] = "offscreen", ["SDL_AUDIODRIVER"] = "dummy" });
                Console.WriteLine("Development smoke passed (JIT, one profile)");
                return 0;
            case ["release"]:
                RequireLinux("The release comparison");
                return await Run("bash", [Repo("tests/release/check.sh")]);
            case ["list"]:
            case ["list", _]:
                var module = args.Length == 2 ? args[1] : null;
                if (module is not null && (!System.Text.RegularExpressions.Regex.IsMatch(module, @"\A[a-z]+(/[a-z]+)?\z") ||
                    !Modules.Contains(module.Split('/')[0]) || !Directory.Exists(Repo($"tests/{module}"))))
                    throw new UsageException($"Unknown test module: {module}");
                foreach (var name in Probes(module).Select(p => p.Name).Order(StringComparer.Ordinal))
                    Console.WriteLine(name);
                return 0;
            case ["probe", var name, ..var rest]:
                var matches = Probes().Where(p => p.Name == name).ToArray();
                if (matches.Length != 1) throw new UsageException(matches.Length == 0 ? $"Unknown probe: {name}" : $"Duplicate probe: {name}");
                RequireLinux("This native probe");
                return await Run("bash", [matches[0].Path, ..rest]);
            default:
                throw new UsageException("Usage: check [unit | smoke | release | list [MODULE] | probe NAME [ARG ...]]");
        }
    }
}
