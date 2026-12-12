using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace NetDot2D.Cli.Shaders;

internal static class ShadercTool
{
    private const string Version = "2.23.0";
    private const string Release = "https://github.com/cdd1037/netdot2d/releases/download/shaderc-" + Version;
    private const int MaxBytes = 24 * 1024 * 1024;

    private sealed record Asset(string Rid, string Library, string Sha256)
    {
        public string Archive => $"shaderc-{Version}-{Rid}.zip";
        public string InstalledPath
        {
            get
            {
                var home = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
                    Environment.SpecialFolderOption.DoNotVerify);
                if (string.IsNullOrEmpty(home))
                    throw new ToolException("Could not locate the current user's application data directory.");
                return Path.Combine(home, "NetDot2D", "shaderc", Version, Rid, Library);
            }
        }
    }

    private static Asset Current() => RuntimeInformation.ProcessArchitecture switch
    {
        Architecture.X64 when OperatingSystem.IsWindows() => new("win-x64", "shaderc_shared.dll",
            "8e13592eac48b94755e4aa4c41552b210b41ca906d0bfe35b0a6d47a97d0b7c6"),
        Architecture.X64 when OperatingSystem.IsLinux() => new("linux-x64", "libshaderc_shared.so",
            "9f2d5c6f53c191e59376251c614043019c6a7e325809703cad186da9b9dce6d3"),
        Architecture.Arm64 when OperatingSystem.IsMacOS() => new("osx-arm64", "libshaderc_shared.dylib",
            "1a4b2d850e6d967346565ae3c5c5a3d60e543eccd5d643543ce7572312e50965"),
        _ => throw new ToolException($"No shaderc tool for {RuntimeInformation.RuntimeIdentifier}. Supported: win-x64, linux-x64, osx-arm64.")
    };

    private static bool Matches(string path, Asset asset)
    {
        if (!File.Exists(path)) return false;
        using var file = File.OpenRead(path);
        return file.Length <= MaxBytes && Convert.ToHexStringLower(SHA256.HashData(file)) == asset.Sha256;
    }

    public static string EnsureLibrary(CancellationToken cancellation)
    {
        var asset = Current();
        var path = asset.InstalledPath;
        if (Matches(path, asset)) return path;
        if (Environment.GetEnvironmentVariable("NETDOT2D_SHADERC_AUTO_DOWNLOAD") == "0")
            throw new ToolException($"Compiling shader source requires shaderc {Version} for {asset.Rid}. " +
                $"Automatic download is disabled. Run 'dev shaders setup {asset.Archive}' to install a downloaded archive.");
        Install(asset, path, null, cancellation).GetAwaiter().GetResult();
        return path;
    }

    public static async Task Setup(string? localZip, CancellationToken cancellation)
    {
        var asset = Current();
        var path = asset.InstalledPath;
        if (localZip is null && Matches(path, asset))
        {
            Console.WriteLine($"shaderc {Version} for {asset.Rid} is already installed.");
            return;
        }

        await Install(asset, path, localZip, cancellation);
    }

    private static async Task Install(Asset asset, string path, string? localZip, CancellationToken cancellation)
    {
        if (localZip is null) Console.WriteLine($"Downloading shaderc {Version} for {asset.Rid}...");
        using var archive = localZip is null
            ? new ZipArchive(new MemoryStream(await Download(asset, cancellation)))
            : ZipFile.OpenRead(localZip);
        // Never extract arbitrary paths from the archive.
        if (archive.GetEntry(asset.Library) is not { Length: > 0 and <= MaxBytes } entry)
            throw new ToolException($"Expected {asset.Library} in {asset.Archive}.");

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var input = entry.Open())
            await using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
                await input.CopyToAsync(output, cancellation);
            if (!Matches(temp, asset))
                throw new ToolException($"SHA-256 mismatch for {asset.Library}; shaderc was not installed.");
            // Publish the verified binary atomically, never leaving a partial cache entry.
            try
            {
                if (!Matches(path, asset))
                    File.Move(temp, path, overwrite: true);
            }
            catch (Exception e) when ((e is IOException or UnauthorizedAccessException) && Matches(path, asset))
            {
                // Another build installed the same verified library first.
            }
        }
        finally { File.Delete(temp); }
        Console.WriteLine($"Installed shaderc {Version} for {asset.Rid}.");
    }

    private static async Task<byte[]> Download(Asset asset, CancellationToken cancellation)
    {
        using var http = new HttpClient
        {
            Timeout = TimeSpan.FromMinutes(2),
            MaxResponseContentBufferSize = MaxBytes
        };
        try { return await http.GetByteArrayAsync($"{Release}/{asset.Archive}", cancellation); }
        catch (Exception e) when (e is HttpRequestException || e is OperationCanceledException && !cancellation.IsCancellationRequested)
        {
            throw new ToolException($"Could not download {Release}/{asset.Archive}: {e.Message} " +
                "You can download the archive manually and run 'dev shaders setup ZIP'.");
        }
    }
}
