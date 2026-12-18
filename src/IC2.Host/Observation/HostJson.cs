using System.Text.Json;
using System.Text.Json.Serialization;

namespace IC2.Host.Observation;

public static class HostJson
{
    private static readonly JsonSerializerOptions Value = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All),
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private static readonly JsonSerializerOptions Storage = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        WriteIndented = false,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Value);

    public static T? Deserialize<T>(string json) => JsonSerializer.Deserialize<T>(json, Value);

    public static string SerializeStorage<T>(T value) => JsonSerializer.Serialize(value, Storage);

    public static T? DeserializeStorage<T>(string json) => JsonSerializer.Deserialize<T>(json, Storage);
}
