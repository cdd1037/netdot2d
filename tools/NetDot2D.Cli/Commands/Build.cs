using System.Security.Cryptography;
using System.Text;

namespace NetDot2D.Cli;

internal sealed partial class Workspace
{
    public async Task<int> BuildCommand(string command, string[] args)
    {
        bool run = command == "run";
        string? project = null, game = null, scene = null, output = null, rid = null;
        var (options, extra) = CommandArgs.Split(args);
        for (int i = 0; i < options.Length; i++)
            switch (options[i])
            {
                case "--project" when project is null:
                    project = FullPath(CommandArgs.Value(options, ref i)); break;
                case "--game-project" when game is null:
                    game = Path.GetFullPath(CommandArgs.Value(options, ref i)); break;
                case "--scene" when scene is null:
                    scene = CommandArgs.Value(options, ref i); break;
                case "-o" or "--output" when !run && output is null:
                    output = Path.GetFullPath(CommandArgs.Value(options, ref i)); break;
                case "--rid" when !run && rid is null:
                    rid = CommandArgs.Value(options, ref i); break;
                default:
                    throw new UsageException($"Unknown or duplicate option: {options[i]}. Use {command} --help.");
            }

        project ??= FindGodotProject();
        if (project is null && !IsInstalled) project = FullPath(Repo("samples"));
        if (project is null || !File.Exists(Path.Combine(project, "project.godot")))
            throw new UsageException("Run from a Godot project directory or set --project DIR.");
        game ??= GameSettings.Read(project).GameProjectPath(project);
        bool generated = game is null;
        if (generated) game = GetGeneratedGame(project);
        else if (!File.Exists(game)) throw new UsageException($"Game project not found: {game}");

        var arguments = new List<string> { command };
        if (run) arguments.Add("--project");
        arguments.Add(game!);
        arguments.AddRange([
            $"-p:NetDot2DGameProps={Repo("src/NetDot2D.Game.props")}",
            $"-p:NetDot2DCli={typeof(Program).Assembly.Location}",
            $"-p:NetDot2DProjectDir={project}",
            "-p:UseSharedCompilation=false"
        ]);
        if (scene is not null) arguments.Add($"-p:NetDot2DEntryScene={scene}");
        if (!run)
        {
            arguments.Add("-m:1");
            if (rid is not null) arguments.AddRange(["-r", rid]);
            // Custom game projects own PublishDir, even when launched through this convenience command.
            if (generated && command == "publish")
                output ??= Path.Combine(project, "dist", "netdot2d");
            if (output is not null) arguments.AddRange(["-o", output]);
            arguments.AddRange(extra);
        }
        else if (extra.Length != 0) arguments.AddRange(["--", .. extra]);

        return await Run(Dotnet, arguments, work: project);
    }

    private string GetGeneratedGame(string project)
    {
        var data = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.DoNotVerify);
        if (data.Length == 0) throw new UsageException("Cannot locate the local .NET build cache directory.");
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(root + "\n" + project)).AsSpan(0, 12));
        var directory = Directory.CreateDirectory(Path.Combine(data, "NetDot2D", "games", key)).FullName;
        var file = Path.Combine(directory, "Game.csproj");
        bool sample = !IsInstalled && FullPath(Repo("samples")) == project;
        var csproj = $$"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <OutputType>Exe</OutputType>
                <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
                <PublishSelfContained>true</PublishSelfContained>
                {{(sample ? "<NetDot2DHostSample>true</NetDot2DHostSample>" : "<NetDot2DSourceDir>$(NetDot2DProjectDir)</NetDot2DSourceDir>")}}
              </PropertyGroup>
              <Import Project="$(NetDot2DGameProps)" />
            </Project>
            """;
        if (!File.Exists(file) || File.ReadAllText(file) != csproj) File.WriteAllText(file, csproj);
        return file;
    }

    private static string FullPath(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
}
