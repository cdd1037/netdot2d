using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace NetDot2D.Cli.Shaders;

internal static class ShaderTools
{
    private const int MaxBytes = 64 * 1024 * 1024;
    private const string DownloadFlag = "NETDOT2D_SHADER_TOOLS_AUTO_DOWNLOAD";
    private sealed record Asset(string Tool, string Version, string Rid, string Entry, Dictionary<string, string> Files)
    {
        public string Archive => $"{Tool}-{Version}-{Rid}.zip";
        public string Url => $"https://github.com/cdd1037/netdot2d/releases/download/{Tool}-{Version}/{Archive}";
        public string DirectoryPath
        {
            get
            {
                var home = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
                    Environment.SpecialFolderOption.DoNotVerify);
                if (string.IsNullOrEmpty(home))
                    throw new ToolException("Could not locate the current user's application data directory.");
                return Path.Combine(home, "NetDot2D", Tool, Version, Rid);
            }
        }
    }

    private static readonly Asset[] Assets = LoadAssets();

    private static Asset[] LoadAssets()
    {
        using var data = typeof(ShaderTools).Assembly.GetManifestResourceStream("NetDot2D.Shaders.Tools.json")
            ?? throw new ToolException("Missing shader tool manifest.");
        return JsonSerializer.Deserialize<Asset[]>(data)!;
    }

    private static string Host => RuntimeInformation.ProcessArchitecture switch
    {
        Architecture.X64 when OperatingSystem.IsWindows() => "win-x64",
        Architecture.X64 when OperatingSystem.IsLinux() => "linux-x64",
        Architecture.Arm64 when OperatingSystem.IsMacOS() => "osx-arm64",
        _ => throw new ToolException($"No shader tools for {RuntimeInformation.RuntimeIdentifier}.")
    };

    private static bool Matches(string path, string hash)
    {
        if (!File.Exists(path)) return false;
        using var file = File.OpenRead(path);
        return file.Length <= MaxBytes && Convert.ToHexStringLower(SHA256.HashData(file)) == hash;
    }

    private static bool Installed(Asset asset) =>
        asset.Files.All(f => Matches(Path.Combine(asset.DirectoryPath, f.Key), f.Value));

    public static string Ensure(string tool, CancellationToken token)
    {
        var asset = Assets.SingleOrDefault(a => a.Tool == tool && a.Rid == Host)
            ?? throw new ToolException($"No {tool} for {Host}. Publish custom D3D12 shaders on Windows or Linux x64, or select Vulkan.");
        if (!Installed(asset))
        {
            if (Environment.GetEnvironmentVariable(DownloadFlag) == "0")
                throw new ToolException($"Compiling shader source requires {asset.Tool} {asset.Version} for {Host}. " +
                    $"Automatic download is disabled. Run 'dev shaders setup {asset.Archive}' to install a downloaded archive.");
            Install(asset, null, token).GetAwaiter().GetResult();
        }
        return Path.Combine(asset.DirectoryPath, asset.Entry);
    }

    public static async Task Setup(string? localZip, CancellationToken token)
    {
        if (localZip is not null)
        {
            var asset = Assets.SingleOrDefault(a => a.Rid == Host && a.Archive == Path.GetFileName(localZip))
                ?? throw new ToolException($"Expected a pinned shader tool ZIP for {Host} with its original file name.");
            await Install(asset, localZip, token);
            return;
        }
        foreach (var asset in Assets.Where(a => a.Rid == Host))
            if (!Installed(asset)) await Install(asset, null, token);
            else Console.WriteLine($"{asset.Archive} is already installed.");
    }

    private static async Task Install(Asset asset, string? localZip, CancellationToken token)
    {
        if (localZip is null) Console.WriteLine($"Downloading {asset.Archive}...");
        using var archive = localZip is null
            ? new ZipArchive(new MemoryStream(await Download(asset, token)))
            : ZipFile.OpenRead(localZip);
        string root = Directory.CreateDirectory(asset.DirectoryPath).FullName;
        string stage = Directory.CreateDirectory(Path.Combine(root, ".install-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            // Only names from the embedded manifest may become files. Verify every
            // dependency before replacing any part of a cached installation.
            foreach (var (name, hash) in asset.Files)
            {
                if (archive.GetEntry(name) is not { Length: > 0 and <= MaxBytes } entry)
                    throw new ToolException($"Expected {name} in {asset.Archive}.");
                string temp = Path.Combine(stage, name);
                Directory.CreateDirectory(Path.GetDirectoryName(temp)!);
                await using (var input = entry.Open())
                await using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
                    await input.CopyToAsync(output, token);
                if (!Matches(temp, hash)) throw new ToolException($"SHA-256 mismatch for {name} in {asset.Archive}.");
                if (!OperatingSystem.IsWindows() && name == asset.Entry && asset.Tool != "shaderc")
                    File.SetUnixFileMode(temp, File.GetUnixFileMode(temp) | UnixFileMode.UserExecute);
            }
            token.ThrowIfCancellationRequested();
            foreach (var (name, hash) in asset.Files)
            {
                string path = Path.Combine(root, name);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                try
                {
                    if (!Matches(path, hash)) File.Move(Path.Combine(stage, name), path, overwrite: true);
                }
                catch (Exception e) when ((e is IOException or UnauthorizedAccessException) && Matches(path, hash))
                {
                    // Another build installed the verified file first.
                }
            }
        }
        finally { Directory.Delete(stage, recursive: true); }
        Console.WriteLine($"Installed {asset.Archive}.");
    }

    private static async Task<byte[]> Download(Asset asset, CancellationToken token)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(2), MaxResponseContentBufferSize = MaxBytes };
        for (int attempt = 1; ; attempt++)
        {
            try { return await http.GetByteArrayAsync(asset.Url, token); }
            catch (Exception e) when (e is HttpRequestException || e is OperationCanceledException && !token.IsCancellationRequested)
            {
                if (attempt == 3) throw new ToolException($"Could not download {asset.Url}: {e.Message} " +
                    $"Download the archive manually and run 'dev shaders setup {asset.Archive}'.");
                await Task.Delay(TimeSpan.FromSeconds(attempt), token);
            }
        }
    }
}
