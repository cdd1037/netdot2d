using System.Text.Json;
using System.Text.Json.Serialization;

namespace NetDot2D.Cli;

internal sealed record GameSettings(string? GameProject, string[]? Scenes, string[]? Textures, string[]? Shaders)
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    public static GameSettings Read(string project)
    {
        var path = Path.Combine(project, "netdot2d.json");
        if (!File.Exists(path)) return new(null, null, null, null);
        try
        {
            using var stream = File.OpenRead(path);
            var settings = JsonSerializer.Deserialize<GameSettings>(stream, Json)
                ?? throw new JsonException("Expected a JSON object.");
            if (settings.GameProject is { } game && string.IsNullOrWhiteSpace(game))
                throw new JsonException("gameProject must be a non-empty path.");
            foreach (var paths in new[] { settings.Scenes, settings.Textures, settings.Shaders })
                if (paths is not null && paths.Any(path => string.IsNullOrWhiteSpace(path) || !path.StartsWith("res://", StringComparison.Ordinal)))
                    throw new JsonException("scenes, textures and shaders must list res:// paths.");
            return settings;
        }
        catch (JsonException e)
        {
            throw new UsageException($"{path}: {e.Message}");
        }
    }

    public string? GameProjectPath(string project) =>
        GameProject is null ? null : Path.GetFullPath(GameProject, project);

    public IEnumerable<string> ExportArguments()
    {
        foreach (var scene in Scenes ?? []) yield return scene;
        foreach (var texture in Textures ?? [])
        {
            yield return "--texture";
            yield return texture;
        }
        foreach (var shader in Shaders ?? [])
        {
            yield return "--shader";
            yield return shader;
        }
    }
}
