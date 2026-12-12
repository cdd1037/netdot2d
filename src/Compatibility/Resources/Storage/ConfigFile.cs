using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Godot;

/// <summary>Godot-compatible text configuration for scalar settings and two-dimensional coordinates.</summary>
public sealed class ConfigFile:GodotObject,IDisposable
{
    private const int MaxBytes=4*1024*1024;
    private static readonly CultureInfo Invariant=CultureInfo.InvariantCulture;
    private readonly Dictionary<string,Dictionary<string,Variant>> _sections=new(StringComparer.Ordinal);

    public bool HasSection(string section)=>_sections.ContainsKey(section);
    public bool HasSectionKey(string section,string key)=>_sections.TryGetValue(section,out var values)&&values.ContainsKey(key);
    public Variant GetValue(string section,string key,Variant defaultValue=default)=>
        _sections.TryGetValue(section,out var values)&&values.TryGetValue(key,out var value)?value:defaultValue;
    public string[] GetSections()=>_sections.Keys.ToArray();
    public string[] GetSectionKeys(string section)=>_sections.TryGetValue(section,out var values)?values.Keys.ToArray():[];
    public void Clear()=>_sections.Clear();
    public void Dispose()=>Clear();

    public void SetValue(string section,string key,Variant value)
    {
        if(string.IsNullOrEmpty(key)||key.IndexOfAny(['\r','\n','\0'])>=0||section.IndexOfAny(['\r','\n','\0','[',']',';'])>=0)
            throw new ArgumentException("Invalid ConfigFile section or key");
        Put(section,key,value);
    }

    private void Put(string section,string key,Variant value)
    {
        if(value.VariantType==Variant.Type.Nil)
        {
            if(_sections.TryGetValue(section,out var existing)&&existing.Remove(key)&&existing.Count==0)_sections.Remove(section);
            return;
        }
        if(!_sections.TryGetValue(section,out var values))_sections[section]=values=new(StringComparer.Ordinal);
        values[key]=value;
    }

    public Error Load(string path)
    {
        try
        {
            using var file=new FileStream(LocalPath.Resolve(path),FileMode.Open,System.IO.FileAccess.Read,FileShare.Read);
            if(file.Length>MaxBytes)return Error.FileCorrupt;
            using var reader=new StreamReader(file,new UTF8Encoding(false,true));
            return Parse(reader.ReadToEnd());
        }
        catch(DecoderFallbackException){return Error.ParseError;}
        catch(Exception e) when(LocalPath.Expected(e)){return LocalPath.Failure(e);}
    }

    public Error Parse(string data)
    {
        if(data.Length>MaxBytes)return Error.ParseError;
        var pending=new List<(string Section,string Key,Variant Value)>();
        using var reader=new StringReader(data);
        string section="";
        while(reader.ReadLine() is {} raw)
        {
            var line=raw.AsSpan(0,BeforeComment(raw)).Trim();
            if(line.IsEmpty)continue;
            if(line[0]=='[')
            {
                if(line[^1]!=']'||line[1..^1].IndexOfAny('[',']')>=0)return Error.ParseError;
                section=line[1..^1].Trim().ToString();
                continue;
            }
            int equals=FindOutsideQuotes(line,'=');
            if(equals<1)return Error.ParseError;
            var encodedKey=line[..equals].Trim();
            string key;
            if(!encodedKey.IsEmpty&&encodedKey[0]=='"')
            {
                if(!DecodeString(encodedKey,out key))return Error.ParseError;
            }
            else key=encodedKey.ToString();
            if(key.Length==0||key.IndexOfAny(['\r','\n','\0'])>=0||
                !DecodeValue(line[(equals+1)..].Trim(),out var value))return Error.ParseError;
            pending.Add((section,key,value));
        }
        // A malformed file must not leave the existing settings half-updated.
        foreach(var (group,key,value) in pending)Put(group,key,value);
        return Error.Ok;
    }

    public Error Save(string path)
    {
        string? temporary=null;
        try
        {
            var result=new StringBuilder();
            if(_sections.TryGetValue("",out var root))WriteSection("",root);
            foreach(var (section,values) in _sections)
                if(section.Length!=0)WriteSection(section,values);
            var bytes=Encoding.UTF8.GetBytes(result.ToString());
            if(bytes.Length>MaxBytes)return Error.InvalidParameter;
            var destination=LocalPath.Resolve(path,write:true);
            var folder=Path.GetDirectoryName(destination)!;
            temporary=Path.Combine(folder,$".netdot2d-config-{Guid.NewGuid():N}");
            using(var file=new FileStream(temporary,FileMode.CreateNew,System.IO.FileAccess.Write,FileShare.None))
                file.Write(bytes);
            File.Move(temporary,destination,overwrite:true);
            temporary=null;
            return Error.Ok;

            void WriteSection(string section,Dictionary<string,Variant> values)
            {
                if(result.Length!=0)result.Append('\n');
                if(section.Length!=0)result.Append('[').Append(section).Append("]\n\n");
                foreach(var (key,value) in values)
                    result.Append(SimpleKey(key)?key:Quote(key)).Append('=').Append(EncodeValue(value)).Append('\n');
            }
        }
        catch(InvalidDataException){return Error.InvalidParameter;}
        catch(Exception e) when(LocalPath.Expected(e)){return LocalPath.Failure(e);}
        finally
        {
            if(temporary is not null)
                try{File.Delete(temporary);}
                catch(Exception e) when(LocalPath.Expected(e)){}
        }
    }

    private static int BeforeComment(ReadOnlySpan<char> line)
    {
        int p=FindOutsideQuotes(line,';');
        return p<0?line.Length:p;
    }

    private static int FindOutsideQuotes(ReadOnlySpan<char> line,char needle)
    {
        bool quoted=false;
        for(int i=0;i<line.Length;i++)
        {
            if(quoted&&line[i]=='\\'){i++;continue;}
            if(line[i]=='"')quoted=!quoted;
            else if(!quoted&&line[i]==needle)return i;
        }
        return -1;
    }

    private static bool SimpleKey(string s)=>s.All(c=>char.IsAsciiLetterOrDigit(c)||c is '.' or '_' or '-' or '/');
    private static string Quote(string s)=>"\""+JsonEncodedText.Encode(s,JavaScriptEncoder.UnsafeRelaxedJsonEscaping)+"\"";
    private static bool DecodeString(ReadOnlySpan<char> s,out string value)
    {
        value="";
        try
        {
            using var json=JsonDocument.Parse(s.ToString());
            if(json.RootElement.ValueKind!=JsonValueKind.String)return false;
            value=json.RootElement.GetString()!;
            return true;
        }
        // System.Text.Json may accept an escaped surrogate while parsing, then
        // reject it when materializing the string. Both are configuration errors.
        catch(Exception e) when(e is JsonException or InvalidOperationException){return false;}
    }

    private static bool DecodeValue(ReadOnlySpan<char> raw,out Variant value)
    {
        value=default;
        if(raw.IsEmpty)return false;
        if(raw[0]=='"')
        {
            if(!DecodeString(raw,out var text))return false;
            value=text;return true;
        }
        if(raw.SequenceEqual("null"))return true;
        if(raw.SequenceEqual("true")){value=true;return true;}
        if(raw.SequenceEqual("false")){value=false;return true;}
        if(long.TryParse(raw,NumberStyles.Integer,Invariant,out long integer))
        {value=integer;return true;}
        if(double.TryParse(raw,NumberStyles.Float,Invariant,out var real)&&double.IsFinite(real))
        {value=real;return true;}
        if(raw.StartsWith("Vector2i(",StringComparison.OrdinalIgnoreCase)&&raw[^1]==')')
        {
            var components=raw[9..^1];int comma=components.IndexOf(',');
            if(comma>=0&&int.TryParse(components[..comma],NumberStyles.Integer,Invariant,out var x)&&
                int.TryParse(components[(comma+1)..],NumberStyles.Integer,Invariant,out var y))
            {value=new Vector2I(x,y);return true;}
        }
        if(raw.StartsWith("Vector2(",StringComparison.Ordinal)&&raw[^1]==')')
        {
            var components=raw[8..^1];int comma=components.IndexOf(',');
            if(comma>=0&&float.TryParse(components[..comma],NumberStyles.Float,Invariant,out var x)&&float.IsFinite(x)&&
                float.TryParse(components[(comma+1)..],NumberStyles.Float,Invariant,out var y)&&float.IsFinite(y))
            {value=new Vector2(x,y);return true;}
        }
        return false;
    }

    private static string EncodeValue(Variant value)=>value.VariantType switch
    {
        Variant.Type.Bool=>value.AsBool()?"true":"false",
        Variant.Type.String=>Quote(value.AsString()),
        Variant.Type.Int=>value.AsInt64().ToString(Invariant),
        Variant.Type.Float=>EncodeReal(value.AsDouble()),
        Variant.Type.Vector2I=>FormattableString.Invariant($"Vector2i({value.AsVector2I().X}, {value.AsVector2I().Y})"),
        Variant.Type.Vector2=>EncodeVector2(value.AsVector2()),
        _=>throw new InvalidDataException($"Unsupported ConfigFile value {value.VariantType}")
    };

    private static string EncodeVector2(Vector2 value)
    {
        if(!float.IsFinite(value.X)||!float.IsFinite(value.Y))
            throw new InvalidDataException("Non-finite ConfigFile vector component");
        return FormattableString.Invariant($"Vector2({value.X:R}, {value.Y:R})");
    }

    private static string EncodeReal(double value)
    {
        if(!double.IsFinite(value))throw new InvalidDataException("Non-finite ConfigFile value");
        var text=value.ToString("R",Invariant);
        return text.AsSpan().IndexOfAny('.','E','e')<0?text+".0":text;
    }
}
