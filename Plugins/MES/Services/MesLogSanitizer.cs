using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Plugins.MES.Services;

internal static class MesLogSanitizer
{
    private const int MaxLength = 1000;
    private static readonly JsonSerializerOptions OutputOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static string Sanitize(string? text, string? password)
    {
        if (string.IsNullOrEmpty(text))
            return "无";

        var sanitized = text;
        if (!string.IsNullOrEmpty(password))
            sanitized = sanitized.Replace(password, "***", StringComparison.Ordinal);

        var trimmedStart = sanitized.TrimStart();
        if (trimmedStart.StartsWith('{') || trimmedStart.StartsWith('['))
        {
            try
            {
                var node = JsonNode.Parse(sanitized);
                if (node is not null)
                {
                    MaskNode(node, password);
                    sanitized = node.ToJsonString(OutputOptions);
                }
            }
            catch (Exception)
            {
                // 非 JSON 正文按普通文本处理，日志脱敏不能影响业务流程。
            }
        }

        sanitized = sanitized
            .Replace("\r\n", " ", StringComparison.Ordinal)
            .Replace('\r', ' ')
            .Replace('\n', ' ');

        return sanitized.Length <= MaxLength ? sanitized : sanitized[..MaxLength] + "...";
    }

    private static void MaskNode(JsonNode? node, string? password)
    {
        if (node is JsonObject jsonObject)
        {
            foreach (var key in jsonObject.Select(pair => pair.Key).ToArray())
            {
                var child = jsonObject[key];
                if (IsSensitiveKey(key) || IsPasswordValue(child, password))
                    jsonObject[key] = "***";
                else
                    MaskNode(child, password);
            }

            return;
        }

        if (node is JsonArray jsonArray)
        {
            for (var index = 0; index < jsonArray.Count; index++)
            {
                var child = jsonArray[index];
                if (IsPasswordValue(child, password))
                    jsonArray[index] = "***";
                else
                    MaskNode(child, password);
            }
        }
    }

    private static bool IsSensitiveKey(string key) =>
        key.Contains("password", StringComparison.OrdinalIgnoreCase) ||
        key.Contains("pwd", StringComparison.OrdinalIgnoreCase) ||
        key.Contains("secret", StringComparison.OrdinalIgnoreCase) ||
        key.Contains("token", StringComparison.OrdinalIgnoreCase);

    private static bool IsPasswordValue(JsonNode? node, string? password) =>
        !string.IsNullOrEmpty(password) &&
        node is JsonValue value &&
        value.GetValueKind() == JsonValueKind.String &&
        value.GetValue<string>() == password;
}
