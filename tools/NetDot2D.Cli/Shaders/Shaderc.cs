using System.Runtime.InteropServices;
using System.Text;

namespace NetDot2D.Cli.Shaders;

internal sealed unsafe class Shaderc : IDisposable
{
    private const int Performance = 2; // shaderc_optimization_level_performance
    private nint _library, _compiler, _performance;
    private readonly delegate* unmanaged[Cdecl]<nint, void> _optionsRelease;
    private readonly delegate* unmanaged[Cdecl]<nint, void> _compilerRelease;
    private readonly delegate* unmanaged[Cdecl]<nint, byte*, nuint, int, byte*, byte*, nint, nint> _compile;
    private readonly delegate* unmanaged[Cdecl]<nint, int> _status;
    private readonly delegate* unmanaged[Cdecl]<nint, nint> _error, _bytes;
    private readonly delegate* unmanaged[Cdecl]<nint, nuint> _length;
    private readonly delegate* unmanaged[Cdecl]<nint, void> _resultRelease;

    public Shaderc()
    {
        if (Environment.GetEnvironmentVariable("NETDOT2D_SHADERC") is { Length: > 0 } path)
        {
            try { _library = NativeLibrary.Load(Path.GetFullPath(path)); }
            catch (Exception e) when (e is DllNotFoundException or BadImageFormatException)
            { throw new ToolException($"Could not load shaderc from NETDOT2D_SHADERC: {e.Message}"); }
        }
        else
        {
            var names = OperatingSystem.IsWindows() ? new[] { "shaderc_shared.dll", "shaderc.dll" }
                : OperatingSystem.IsMacOS() ? new[] { "libshaderc_shared.dylib", "libshaderc.dylib" }
                : new[] { "libshaderc.so.1", "libshaderc_shared.so", "libshaderc.so" };
            foreach (var name in names)
                if (NativeLibrary.TryLoad(name, typeof(Shaderc).Assembly, null, out _library)) break;
        }
        if (_library == 0) throw new ToolException("Compiling shader source requires shaderc. Install its shared library or set NETDOT2D_SHADERC to its path.");

        try
        {
            nint Find(string name) => NativeLibrary.GetExport(_library, "shaderc_" + name);
            var init = (delegate* unmanaged[Cdecl]<nint>)Find("compiler_initialize");
            _compilerRelease = (delegate* unmanaged[Cdecl]<nint, void>)Find("compiler_release");
            _compile = (delegate* unmanaged[Cdecl]<nint, byte*, nuint, int, byte*, byte*, nint, nint>)Find("compile_into_spv");
            _status = (delegate* unmanaged[Cdecl]<nint, int>)Find("result_get_compilation_status");
            _error = (delegate* unmanaged[Cdecl]<nint, nint>)Find("result_get_error_message");
            _length = (delegate* unmanaged[Cdecl]<nint, nuint>)Find("result_get_length");
            _bytes = (delegate* unmanaged[Cdecl]<nint, nint>)Find("result_get_bytes");
            _resultRelease = (delegate* unmanaged[Cdecl]<nint, void>)Find("result_release");
            _compiler = init();
            if (_compiler == 0) throw new ToolException("shaderc initialization failed.");
            // Older shaderc versions can still compile shaders in their original mode.
            if (NativeLibrary.TryGetExport(_library, "shaderc_compile_options_set_preserve_bindings", out nint preserve))
            {
                var makeOptions = (delegate* unmanaged[Cdecl]<nint>)Find("compile_options_initialize");
                _optionsRelease = (delegate* unmanaged[Cdecl]<nint, void>)Find("compile_options_release");
                var setLevel = (delegate* unmanaged[Cdecl]<nint, int, void>)Find("compile_options_set_optimization_level");
                _performance = makeOptions();
                if (_performance == 0) throw new ToolException("shaderc initialization of compiler options failed.");
                setLevel(_performance, Performance);
                ((delegate* unmanaged[Cdecl]<nint, byte, void>)preserve)(_performance, 1);
            }
        }
        catch (EntryPointNotFoundException e)
        {
            Dispose();
            throw new ToolException($"Incompatible shaderc library: {e.Message}");
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public (byte[] Vertex, byte[] Fragment) CompileCanvas(string vertex, string fragment, string path)
    {
        var fallback = (Vertex: Compile(true, vertex, path, 0), Fragment: Compile(false, fragment, path, 0));
        if (_performance == 0) return fallback;
        try
        {
            var candidate = (Vertex: Compile(true, vertex, path, _performance), Fragment: Compile(false, fragment, path, _performance));
            if (SpirvLayout.Compatible(fallback, candidate)) return candidate;
            Console.Error.WriteLine($"{path}: optimized shader changed the canvas interface; using original bytecode.");
        }
        catch (InvalidDataException error)
        {
            Console.Error.WriteLine($"{path}: shader optimization failed; using original bytecode. {error.Message}");
        }
        return fallback;
    }

    private byte[] Compile(bool vertex, string glsl, string path, nint options)
    {
        byte[] source = Encoding.UTF8.GetBytes(glsl);
        byte[] label = Encoding.UTF8.GetBytes(path + "\0");
        fixed (byte* raw = source, inputName = label, entry = "main\0"u8)
        {
            var result = _compile(_compiler, raw, (nuint)source.Length, vertex ? 0 : 1, inputName, entry, options);
            if (result == 0) throw new ToolException($"{path}: shaderc could not start compilation.");
            try
            {
                if (_status(result) != 0)
                    throw new InvalidDataException(Marshal.PtrToStringUTF8(_error(result)) ?? $"{path}: shaderc compilation failed");
                return new ReadOnlySpan<byte>((void*)_bytes(result), checked((int)_length(result))).ToArray();
            }
            finally { _resultRelease(result); }
        }
    }

    public void Dispose()
    {
        if (_performance != 0) { _optionsRelease(_performance); _performance = 0; }
        if (_compiler != 0) { _compilerRelease(_compiler); _compiler = 0; }
        if (_library != 0) { NativeLibrary.Free(_library); _library = 0; }
    }
}
