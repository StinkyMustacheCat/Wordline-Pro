using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Wordline.Editing;

public sealed class ProjectJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        IncludeFields = true,
        MaxDepth = 80,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new ExtensionValueConverter() }
    };

    public string Serialize(object value) => JsonSerializer.Serialize(value, Options);
    public T Deserialize<T>(string text) => JsonSerializer.Deserialize<T>(text, Options);
    public object DeserializeObject(string text) => Deserialize<object>(text);

    private sealed class ExtensionValueConverter : JsonConverter<object>
    {
        public override object Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            using var document = JsonDocument.ParseValue(ref reader);
            return ReadValue(document.RootElement);
        }

        private static object ReadValue(JsonElement element) => element.ValueKind switch
        {
            JsonValueKind.Object => element.EnumerateObject().ToDictionary(x => x.Name, x => ReadValue(x.Value)),
            JsonValueKind.Array => element.EnumerateArray().Select(ReadValue).ToList(),
            JsonValueKind.String => element.GetString(),
            JsonValueKind.Number when element.TryGetInt32(out var small) => small,
            JsonValueKind.Number when element.TryGetInt64(out var large) => large,
            JsonValueKind.Number when element.TryGetDecimal(out var precise) => precise,
            JsonValueKind.Number => element.GetDouble(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Null => null,
            _ => throw new JsonException("Valor JSON inválido.")
        };

        public override void Write(Utf8JsonWriter writer, object value, JsonSerializerOptions options) =>
            JsonSerializer.Serialize(writer, value, value.GetType(), options);
    }
}
