using System.Reflection;
using System.Xml.Linq;

namespace NetDot2D.Cli;

internal sealed partial class Workspace
{
    internal int InitGame(string[] args)
    {
        string? version = null;
        if (args is [.. var rest, "--version", var requested])
        {
            if (string.IsNullOrWhiteSpace(requested) || !char.IsAsciiDigit(requested[0]) ||
                !requested.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '+'))
                throw new UsageException("Set --version to the version of the NetDot2D package.");
            version = requested;
            args = rest;
        }
        if (args.Length > 1 || args is [var arg] && arg.StartsWith('-')) throw new UsageException(Program.InitHelp);
        var game = GameDirectory(args.FirstOrDefault());
        var host = Path.Combine(game, "netdot2d", "Game.csproj");
        if (File.Exists(host)) throw new UsageException("The game project already exists: " + host);
        var directory = Directory.CreateDirectory(Path.GetDirectoryName(host)!).FullName;
        var properties = new XElement("PropertyGroup", new XElement("PublishSelfContained", true));
        var project = new XElement("Project", new XAttribute("Sdk", "Microsoft.NET.Sdk"), properties);
        if (root is not null && version is null)
        {
            var path = Path.GetRelativePath(directory, Repo("src/NetDot2D.Game.props")).Replace('\\', '/');
            project.Add(new XElement("Import", new XAttribute("Project", path)));
        }
        else
        {
            version ??= typeof(Program).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                .Single(a => a.Key == "NetDot2DVersion").Value;
            properties.Add(new XElement("TargetFramework", "net10.0"), new XElement("OutputType", "Exe"),
                new XElement("ImplicitUsings", "enable"), new XElement("Nullable", "enable"));
            project.Add(new XElement("ItemGroup", new XElement("PackageReference",
                new XAttribute("Include", "NetDot2D"), new XAttribute("Version", $"[{version}]"))));
        }
        using (var stream = new FileStream(host, FileMode.CreateNew))
            project.Save(stream);
        Console.WriteLine($"Created {host}");
        Console.WriteLine("From the Godot project, use dotnet run --project netdot2d.");
        return 0;
    }
}
