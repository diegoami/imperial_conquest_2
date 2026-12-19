using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace IC2.Server.Agents;

internal sealed class Redactor(params string[] secrets)
{
    public const string Mark = "[redacted]";

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static readonly JsonSerializerOptions Escaped = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly string[] forms = secrets
        .Where(secret => secret.Length > 0)
        .SelectMany(secret => new[]
        {
            secret,
            JsonSerializer.Serialize(secret)[1..^1],
            JsonSerializer.Serialize(secret, Escaped)[1..^1],
        })
        .Where(form => form.Length > 0)
        .Distinct(StringComparer.Ordinal)
        .OrderByDescending(form => form.Length)
        .ToArray();

    public string Clean(string text)
    {
        foreach (var form in forms)
        {
            if (text.Contains(form, StringComparison.Ordinal))
            {
                text = text.Replace(form, Mark, StringComparison.Ordinal);
            }
        }

        return text;
    }

    public string Clean(JsonNode node) => Clean(node.ToJsonString(Indented));
}
