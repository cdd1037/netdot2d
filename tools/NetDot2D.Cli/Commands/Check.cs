namespace NetDot2D.Cli;

internal sealed partial class Workspace
{
    private static void RequireLinux(string operation)
    {
        if (!OperatingSystem.IsLinux())
            throw new UsageException($"{operation} currently requires Linux. Use check smoke, check unit or check list on other platforms.");
    }

    private static readonly string[] Modules = ["audio", "platform", "rendering", "resources", "scene", "ui", "workflow"];
    private static bool IsModulePath(string module)
    {
        string[] parts = module.Split('/');
        return Modules.Contains(parts[0]) &&
            parts.All(part => part.Length > 0 && part.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-'));
    }

    private IEnumerable<(string Name, string Module, string Script)> Probes(string? module = null)
    {
        foreach (var area in module is null ? Modules : [module])
            foreach (var script in Directory.EnumerateFiles(Repo($"tests/{area}"), "check.sh", SearchOption.AllDirectories))
            {
                string directory = Path.GetDirectoryName(script)!;
                string selector = Path.GetRelativePath(Repo("tests"), directory).Replace(Path.DirectorySeparatorChar, '/');
                yield return (Path.GetFileName(directory), selector, script);
            }
    }

    internal async Task<int> Check(string[] args)
    {
        RequireCheckout("check");
        switch (args)
        {
            case []:
            case ["unit", ..]:
                return await Run(Dotnet, ["run", "--project", Repo("tests/unit/NetDot2D.Checks.csproj"),
                    "-c", "Release", "--", .. args.Skip(1)]);
            case ["smoke"]:
                var path = Directory.CreateTempSubdirectory("netdot2d-smoke-").FullName;
                try
                {
                    await BuildCommand("build", ["--project", Repo("samples"), "-o", path]);
                    await Run(Path.Combine(path, "Game" + GetNativeTarget().ExeSuffix),
                        ["capture", Path.Combine(path, NetDot2D.Pack.PackArchive.DefaultFileName), Path.Combine(path, "dev.ppm")],
                        work: path, timeoutSeconds: 30, env: new Dictionary<string, string>
                        { ["SDL_VIDEODRIVER"] = "offscreen", ["SDL_AUDIODRIVER"] = "dummy" });
                    Console.WriteLine("Quick start smoke passed");
                    return 0;
                }
                finally { Directory.Delete(path, recursive: true); }
            case ["release"]:
                RequireLinux("The release comparison");
                return await Run("bash", [Repo("tests/release/check.sh")]);
            case ["list"]:
            case ["list", _]:
                var module = args.Length == 2 ? args[1] : null;
                if (module is not null && (!IsModulePath(module) || !Directory.Exists(Repo($"tests/{module}"))))
                    throw new UsageException($"Unknown test module: {module}");
                foreach (var name in Probes(module).Select(p => p.Name).Order(StringComparer.Ordinal))
                    Console.WriteLine(name);
                return 0;
            case ["probe", var name, ..var rest]:
                var matches = Probes().Where(p => p.Name == name || p.Module == name).ToArray();
                if (matches.Length != 1)
                    throw new UsageException(matches.Length == 0 ? $"Unknown probe: {name}" :
                        $"Ambiguous probe: {name}. Use a module path: {string.Join(", ", matches.Select(p=>p.Module).Order(StringComparer.Ordinal))}");
                RequireLinux("This native probe");
                return await Run("bash", [matches[0].Script, ..rest]);
            default:
                throw new UsageException(Program.CheckHelp);
        }
    }
}
