using System.Security;

namespace NetDot2D.Cli;

internal sealed partial class Workspace
{
    internal static int InitGame(string[] args)
    {
        var (game, version) = args switch
        {
            ["--version", var requested] => (FindGodotProject(), requested),
            [var directory, "--version", var requested] when !directory.StartsWith('-') =>
                (Path.GetFullPath(directory), requested),
            _ => throw new UsageException(Program.InitHelp)
        };
        if (game is null || !File.Exists(Path.Combine(game, "project.godot")))
            throw new UsageException("Run init from a Godot project or pass the directory containing project.godot.");
        if (string.IsNullOrWhiteSpace(version) || !version.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '+'))
            throw new UsageException("Set --version to the version of the NetDot2D package.");
        var directoryPath = Directory.CreateDirectory(Path.Combine(game, "netdot2d")).FullName;
        var output = Path.Combine(directoryPath, "Game.csproj");
        if (File.Exists(output)) throw new UsageException("The game project already exists: " + output);
        using var writer = new StreamWriter(new FileStream(output, FileMode.CreateNew));
        writer.WriteLine($$"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net10.0</TargetFramework>
                <OutputType>Exe</OutputType>
                <ImplicitUsings>enable</ImplicitUsings>
                <Nullable>enable</Nullable>
                <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
                <NetDot2DProjectDir>$(MSBuildProjectDirectory)/..</NetDot2DProjectDir>
              </PropertyGroup>
              <ItemGroup>
                <PackageReference Include="NetDot2D" Version="{{SecurityElement.Escape(version)}}" />
                <Compile Include="../**/*.cs" Exclude="../**/.*/**;../**/bin/**;../**/obj/**" />
              </ItemGroup>
            </Project>
            """);
        Console.WriteLine($"Created {output}");
        Console.WriteLine("Run dotnet run --project netdot2d/Game.csproj from the Godot project.");
        return 0;
    }
}
