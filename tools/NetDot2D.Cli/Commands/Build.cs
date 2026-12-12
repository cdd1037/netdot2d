namespace NetDot2D.Cli;

internal sealed partial class Workspace
{
    // Source checkout probe helper. Players build their own ordinary .NET project.
    public async Task<int> BuildCommand(string command, string[] args)
    {
        RequireCheckout($"dev {command}");
        string? project = null, scene = null, output = null, rid = null;
        var (options, extra) = CommandArgs.Split(args);
        for (int i = 0; i < options.Length; i++)
            switch (options[i])
            {
                case "--project" when project is null:
                    project = FullPath(CommandArgs.Value(options, ref i)); break;
                case "--scene" when scene is null:
                    scene = CommandArgs.Value(options, ref i); break;
                case "-o" or "--output" when output is null:
                    output = Path.GetFullPath(CommandArgs.Value(options, ref i)); break;
                case "--rid" when rid is null:
                    rid = CommandArgs.Value(options, ref i); break;
                default:
                    throw new UsageException($"Unknown or duplicate option: {options[i]}. Use dev --help.");
            }

        project ??= FindGodotProject() ?? FullPath(Repo("samples"));
        if (!File.Exists(Path.Combine(project, "project.godot")))
            throw new UsageException("Run from a Godot project directory or set --project DIR.");
        if (output is null) throw new UsageException("Specify an output directory with -o.");

        var scratch = Directory.CreateTempSubdirectory("netdot2d-probe-").FullName;
        try
        {
            var game = Path.Combine(scratch, "Game.csproj");
            bool sample = FullPath(Repo("samples")) == project;
            File.WriteAllText(game, $$"""
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <OutputType>Exe</OutputType>
                    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
                    <PublishSelfContained>true</PublishSelfContained>
                    {{(sample ? "<NetDot2DHostSample>true</NetDot2DHostSample>" : "<NetDot2DSourceDir>$(NetDot2DProjectDir)</NetDot2DSourceDir>")}}
                  </PropertyGroup>
                  <Import Project="$(NetDot2DGameProps)" />
                </Project>
                """);
            var arguments = new List<string>
            {
                command,game,"-m:1","-o",output,
                $"-p:NetDot2DGameProps={Repo("src/NetDot2D.Game.props")}",
                $"-p:NetDot2DCli={typeof(Program).Assembly.Location}",
                $"-p:NetDot2DProjectDir={project}","-p:UseSharedCompilation=false"
            };
            if (scene is not null) arguments.Add($"-p:NetDot2DEntryScene={scene}");
            if (rid is not null) arguments.AddRange(["-r", rid]);
            arguments.AddRange(extra);
            return await Run(Dotnet, arguments, work: project);
        }
        finally { Directory.Delete(scratch, recursive: true); }
    }

    private static string FullPath(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
}
