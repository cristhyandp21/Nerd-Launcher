using System.Text.Json;
using System.Text.Json.Nodes;

namespace NerdLauncher.Core.IO;

/// <summary>Leitura defensiva de JSON (substitui o JavaScriptSerializer, que não existe no .NET moderno).</summary>
public static class Json
{
    static readonly JsonDocumentOptions Options = new() { MaxDepth = 40 };

    public static JsonObject Parse(byte[] bytes)
        => JsonNode.Parse(SafeFs.Utf8.GetString(bytes), null, Options) as JsonObject ?? throw new InvalidDataException("Objeto ausente nos metadados.");

    public static JsonArray ParseArray(byte[] bytes)
        => JsonNode.Parse(SafeFs.Utf8.GetString(bytes), null, Options) as JsonArray ?? throw new InvalidDataException("Lista ausente nos metadados.");

    public static JsonObject Obj(JsonNode? node) => node as JsonObject ?? throw new InvalidDataException("Objeto ausente nos metadados.");

    public static JsonObject Obj(JsonObject parent, string key) => Obj(parent[key]);

    public static JsonArray Arr(JsonObject parent, string key) => parent[key] as JsonArray ?? throw new InvalidDataException("Lista ausente nos metadados: " + key);

    public static string Str(JsonObject data, string key)
    {
        if (data[key] is JsonValue v && v.TryGetValue<string>(out var s)) return s;
        throw new InvalidDataException("Campo inválido nos metadados: " + key);
    }

    public static string? OptStr(JsonObject data, string key)
        => data[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    public static long Long(JsonObject data, string key)
    {
        if (data[key] is JsonValue v)
        {
            if (v.TryGetValue<long>(out var l)) return l;
            if (v.TryGetValue<int>(out var i)) return i;
            if (v.TryGetValue<double>(out var d) && d == Math.Floor(d)) return (long)d;
        }
        throw new InvalidDataException("Número inválido nos metadados: " + key);
    }

    public static bool Bool(JsonObject data, string key) => data[key] is JsonValue v && v.TryGetValue<bool>(out var b) && b;
}
