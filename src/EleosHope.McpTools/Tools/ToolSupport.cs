using System.Text.Json;
using System.Text.Json.Serialization;
using EleosHope.Domain.SharedKernel.Results;
using ModelContextProtocol;

namespace EleosHope.McpTools.Tools;

/// <summary>
/// Maps Application results to MCP tool output: success as JSON text, failure
/// as an MCP error carrying the stable error code. Handler responses never
/// contain exact locations, so nothing sensitive can leak through here.
/// </summary>
internal static class ToolSupport
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public static string Ok<T>(Result<T> result) =>
        result.IsSuccess
            ? JsonSerializer.Serialize(result.Value, JsonOptions)
            : throw new McpException($"{result.Error.Code}: {result.Error.Message}");

    public static string Ok(Result result, object payload) =>
        result.IsSuccess
            ? JsonSerializer.Serialize(payload, JsonOptions)
            : throw new McpException($"{result.Error.Code}: {result.Error.Message}");

    public static TEnum ParseEnum<TEnum>(string value, string parameter) where TEnum : struct, Enum =>
        Enum.TryParse<TEnum>(value, ignoreCase: true, out var parsed)
            ? parsed
            : throw new McpException(
                $"app.validation: '{value}' is not a valid {parameter}. Valid values: {string.Join(", ", Enum.GetNames<TEnum>())}.");
}
