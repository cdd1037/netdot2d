using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;

namespace NetDot2D.Cli;

internal sealed class PlayerDistribution(string output, string title, string rid)
{
    public string Payload { get; } = rid.StartsWith("osx-",StringComparison.Ordinal)
        ? Path.Combine(output, title + ".app", "Contents", "MacOS")
        : output;

    public static string FindMoltenVk(string? path)
    {
        if (path is not null)
            return File.Exists(path) ? path : throw new UsageException($"MoltenVK library not found: {path}");

        var sdk = Environment.GetEnvironmentVariable("VULKAN_SDK");
        string[] candidates =
        [
            ..(string.IsNullOrWhiteSpace(sdk) ? Array.Empty<string>() : [Path.Combine(sdk,"lib","libMoltenVK.dylib")]),
            "/opt/homebrew/lib/libMoltenVK.dylib",
            "/usr/local/lib/libMoltenVK.dylib"
        ];
        return candidates.FirstOrDefault(File.Exists)
            ?? throw new UsageException("A macOS player needs MoltenVK. Install it on the build machine or pass --moltenvk FILE.");
    }

    public void Finish(string? moltenVk, bool includeNotices, string nativeNotices)
    {
        if (rid.StartsWith("osx-",StringComparison.Ordinal))
        {
            var contents = Path.GetDirectoryName(Payload)!;
            var frameworks = Directory.CreateDirectory(Path.Combine(contents,"Frameworks")).FullName;
            File.Copy(moltenVk!, Path.Combine(frameworks,"libMoltenVK.dylib"));
            if (includeNotices)
                CopyMoltenVkNotice(moltenVk!, nativeNotices);
            WritePlist(Path.Combine(contents,"Info.plist"), title);
        }
        else if (rid.StartsWith("linux-",StringComparison.Ordinal))
        {
            var path = Path.Combine(Payload, "NetDot2D.desktop");
            File.WriteAllText(path, DesktopEntry(title));
            if (!OperatingSystem.IsWindows()) MakeExecutable(path);
        }
    }

    private const UnixFileMode ReadWrite = UnixFileMode.UserRead | UnixFileMode.UserWrite |
        UnixFileMode.GroupRead | UnixFileMode.OtherRead;
    private const UnixFileMode Execute = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;

    public static void MakeExecutable(string path)
    {
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(path, ReadWrite | Execute);
    }

    public static void ArchiveUnixPlayer(string stage, string title)
    {
        var top = Directory.GetFileSystemEntries(stage);
        var entries = Directory.GetFileSystemEntries(stage, "*", SearchOption.AllDirectories);
        using (var file = File.Create(Path.Combine(stage, title + ".tar.gz")))
        using (var gzip = new GZipStream(file, CompressionLevel.Optimal))
        using (var tar = new TarWriter(gzip, TarEntryFormat.Pax))
        {
            foreach (var path in entries.Order(StringComparer.Ordinal))
            {
                var name = Path.GetRelativePath(stage,path).Replace(Path.DirectorySeparatorChar,'/');
                bool directory = Directory.Exists(path);
                using var data = directory ? null : File.OpenRead(path);
                var entry = new PaxTarEntry(directory ? TarEntryType.Directory : TarEntryType.RegularFile, name)
                {
                    Mode = ReadWrite | (directory || Path.GetFileName(path) is "netdot2d" or "NetDot2D.desktop" ? Execute : 0)
                };
                if (data is not null) entry.DataStream = data;
                tar.WriteEntry(entry);
            }
        }
        foreach (var path in top)
            if (Directory.Exists(path)) Directory.Delete(path, true);
            else File.Delete(path);
    }

    private static void CopyMoltenVkNotice(string library, string nativeNotices)
    {
        var source = Path.GetDirectoryName(library)!;
        var parent = Path.GetDirectoryName(source) ?? source;
        var notice = new[]
        {
            Path.Combine(source,"MoltenVK-LICENSE.txt"), Path.Combine(source,"THIRD-PARTY-NOTICES.txt"),
            Path.Combine(parent,"licenses","MoltenVK-LICENSE.txt"), Path.Combine(source,"LICENSE")
        }.FirstOrDefault(File.Exists);
        if (notice is null)
            throw new UsageException("For --include-notices, put MoltenVK-LICENSE.txt beside the MoltenVK library.");
        File.Copy(notice, Path.Combine(nativeNotices,"MoltenVK.txt"));
    }

    private static void WritePlist(string path, string title)
    {
        string id = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(title)))[..16];
        var document = new XDocument(
            new XDocumentType("plist", "-//Apple//DTD PLIST 1.0//EN", "https://www.apple.com/DTDs/PropertyList-1.0.dtd", null),
            new XElement("plist", new XAttribute("version", "1.0"), new XElement("dict",
                Pair("CFBundleExecutable","netdot2d"), Pair("CFBundleName",title), Pair("CFBundleDisplayName",title),
                Pair("CFBundleIdentifier","org.netdot2d.player.g"+id), Pair("CFBundlePackageType","APPL"),
                Pair("CFBundleVersion","1"), Pair("CFBundleShortVersionString","1.0"))));
        document.Save(path);

        static IEnumerable<XElement> Pair(string key,string value) => [new("key",key),new("string",value)];
    }

    private static string DesktopEntry(string title)
    {
        // %k is not implemented by every launcher. GLib supplies the original path separately.
        // Pass the path as an argument, never interpolate it into shell source.
        const string shell = """
            p=${GIO_LAUNCHED_DESKTOP_FILE:-${1:-}}; uri=;
            case "$p" in
              file://localhost/*) p=${p#file://localhost}; uri=1 ;;
              file:///*) p=${p#file://}; uri=1 ;;
            esac;
            if [ "$uri" = 1 ]; then
              p=$(printf '%s\n' "$p" | LC_ALL=C awk '{h="0123456789abcdef"; s=$0;
                while (match(s, /%[[:xdigit:]][[:xdigit:]]/)) {
                  a=index(h,tolower(substr(s,RSTART+1,1)))-1; b=index(h,tolower(substr(s,RSTART+2,1)))-1;
                  printf "%s%c",substr(s,1,RSTART-1),a*16+b; s=substr(s,RSTART+3);
                } printf "%s",s}');
            fi;
            case "$p" in /*) exec "${p%/*}/netdot2d" ;; *) exit 1 ;; esac
            """;
        // Desktop Exec escaping is applied before the desktop-file string unescaping.
        var command = new StringBuilder();
        foreach (char ch in shell.ReplaceLineEndings(" "))
        {
            if (ch is '\\' or '"' or '$' or '`') command.Append('\\');
            if (ch == '%') command.Append('%');
            command.Append(ch);
        }
        var escaped = command.ToString().Replace("\\","\\\\",StringComparison.Ordinal);
        var name = title.Replace("\\","\\\\").Replace("\r","\\r").Replace("\n","\\n").Replace("\t","\\t");
        return $"[Desktop Entry]\nType=Application\nName={name}\nTerminal=false\nExec=/bin/sh -c \"{escaped}\" netdot2d %k\n";
    }
}
