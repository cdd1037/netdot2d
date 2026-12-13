using System.Globalization;
using System.Text.Json;

namespace NetDot2D.Cli.Authoring;

internal sealed record Call(string Name, Value[] Args);
internal sealed record Pair(string Name, Value Value);

internal sealed record Value(object? Data, string At)
{
    public InvalidDataException Error(string message) => new($"{At}: {message}");
    public string Text() => Data as string ?? throw Error("expected a string");
    public bool Bool() => Data is bool value ? value : throw Error("expected a boolean");
    public double Number() => Data is double n && double.IsFinite(n) ? n : throw Error("expected a finite number");
    public int Int() => Number() is var n && n == Math.Truncate(n) && n is >= int.MinValue and <= int.MaxValue
        ? (int)n : throw Error("expected an int32");
    public float Float() => (float)Number() is var n && float.IsFinite(n) ? n : throw Error("number exceeds float range");
    public Call AsCall(string expected, int count)
    {
        if (Data is Call call && call.Name == expected && call.Args.Length == count) return call;
        throw Error($"expected {expected} with {count} arguments");
    }
}

internal sealed record Section(string Kind, string At, Dictionary<string,Value> Header, Dictionary<string,Value> Properties)
{
    public Value Need(string key) => Header.GetValueOrDefault(key) ?? throw new InvalidDataException($"{At}: missing {key}");
}

internal sealed class GodotText(string name, string text)
{
    private int _at, _line = 1, _depth;
    private char Next => _at < text.Length ? text[_at] : '\0';
    private string At => $"{name}:{_line}";
    private InvalidDataException Error(string message) => new($"{At}: {message}");

    public static Section[] Read(string file, string display) => new GodotText(display, File.ReadAllText(file)).Read();
    private void Advance()
    {
        if (Next == '\n') _line++;
        _at++;
    }
    private bool Eat(char c)
    {
        if (Next != c) return false;
        Advance();
        return true;
    }
    private void Need(char c)
    {
        if (!Eat(c)) throw Error($"expected '{c}'");
    }
    private void Skip()
    {
        while (Next != '\0')
        {
            if (char.IsWhiteSpace(Next)) { Advance(); continue; }
            if (Next != ';') break;
            EndLine();
        }
    }
    private void EndLine()
    {
        while (Next is not ('\r' or '\n' or '\0')) Advance();
    }
    private string Word(bool property=false)
    {
        int begin = _at;
        while (Next != '\0' && !char.IsWhiteSpace(Next) && !"[]=(),{}\";".Contains(Next) && (property || Next != ':')) Advance();
        if (_at == begin) throw Error("expected an identifier or number");
        return text[begin.._at];
    }
    private string String()
    {
        int begin = _at;
        Need('"');
        while (Next != '\0')
        {
            if (Eat('"'))
            {
                try { return JsonSerializer.Deserialize<string>(text.AsSpan(begin, _at - begin).ToString())!; }
                catch (JsonException ex) { throw Error($"invalid quoted string: {ex.Message}"); }
            }
            if (Eat('\\') && Next == '\0') break;
            if (Next is '\n' or '\r') throw Error("line break in quoted string");
            Advance();
        }
        throw Error("unterminated quoted string");
    }
    private Value ReadValue()
    {
        if (++_depth > 64) throw Error("value exceeds the maximum nesting depth");
        try
        {
            Skip();
            string at = At;
            if (Next == '"') return new(String(), at);
            if (Eat('&')) return new(String(), at);
            if (Eat('^')) return new(new Call("NodePath", [new(String(), at)]), at);
            if (Eat('[')) return new(Arguments(']'), at);
            if (Eat('{'))
            {
                var data = new Dictionary<string,Value>(StringComparer.Ordinal);
                Skip();
                while (!Eat('}'))
                {
                    string key = ReadValue().Text();
                    Skip(); Need(':');
                    if (!data.TryAdd(key, ReadValue())) throw Error($"duplicate dictionary key {key}");
                    Skip();
                    if (Eat('}')) break;
                    Need(','); Skip();
                }
                return new(data, at);
            }
            string word = Word();
            if (word == "true") return new(true, at);
            if (word == "false") return new(false, at);
            if (word == "null") return new(null, at);
            if (double.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out double n))
                return new(n, at);
            Skip();
            if (Eat('(')) return new(new Call(word, Arguments(')')), at);
            // Bare symbols occur only in constructor arguments such as Object(InputEventKey,...).
            return new(word, at);
        }
        finally { _depth--; }
    }
    private Value[] Arguments(char close)
    {
        var values = new List<Value>();
        Skip();
        while (!Eat(close))
        {
            var value = ReadValue();
            Skip();
            if (Eat(':')) value = new(new Pair(value.Text(), ReadValue()), value.At);
            values.Add(value);
            Skip();
            if (Eat(close)) break;
            Need(','); Skip();
        }
        return values.ToArray();
    }

    public static Section? ReadSceneHeader(string file, string display)
    {
        using var reader = File.OpenText(file);
        while (reader.ReadLine() is { } line)
        {
            line = line.TrimStart();
            if (line.Length == 0 || line.StartsWith(';')) continue;
            return line.StartsWith("[gd_scene ", StringComparison.Ordinal)
                ? new GodotText(display, line).Read()[1] : null;
        }
        return null;
    }

    private Section[] Read()
    {
        var result = new List<Section>();
        Section current = new("", At, new(StringComparer.Ordinal), new(StringComparer.Ordinal));
        result.Add(current);
        Skip();
        while (Next != '\0')
        {
            string at = At;
            if (Eat('['))
            {
                Skip();
                current = new Section(Word(), at, new(StringComparer.Ordinal), new(StringComparer.Ordinal));
                result.Add(current);
                Skip();
                while (!Eat(']'))
                {
                    string key = Word();
                    Skip(); Need('=');
                    if (!current.Header.TryAdd(key, ReadValue())) throw Error($"duplicate attribute {key}");
                    Skip();
                }
            }
            else
            {
                string key = Next == '"' ? String() : Word(property:true);
                Skip(); Need('=');
                if (!current.Properties.TryAdd(key, ReadValue())) throw Error($"duplicate property {key}");
            }
            Skip();
        }
        return result.ToArray();
    }
}
