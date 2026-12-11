using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;

namespace JJ.JewelCad.Ipc;

/// <summary>Reject ambiguous JSON before case-insensitive typed deserialization at either pipe end.</summary>
internal static class IpcJsonFrameValidator
{
    public static void Validate(ReadOnlyMemory<byte> utf8)
    {
        // JsonDocument may defer string decoding. Reject invalid UTF-8 even in values
        // that typed deserialization would ignore; never expose raw input in errors.
        try { _ = new UTF8Encoding(false, true).GetCharCount(utf8.Span); }
        catch (DecoderFallbackException)
        {
            throw new JsonException("IPC frame is not valid UTF-8.");
        }
        using var document = JsonDocument.Parse(utf8, new JsonDocumentOptions
        {
            MaxDepth = 32,
            AllowTrailingCommas = false,
            CommentHandling = JsonCommentHandling.Disallow
        });
        if (document.RootElement.ValueKind != JsonValueKind.Object)
            throw new JsonException("IPC frames must contain one JSON object.");
        ValidateElement(document.RootElement);
    }

    private static void ValidateElement(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var property in element.EnumerateObject())
            {
                // GetString/Name are decoded: escaped aliases must not bypass this check.
                // Never include names or values in the exception (they may contain design data).
                if (!names.Add(property.Name))
                    throw new JsonException("IPC frame contains ambiguous property names.");
                ValidateElement(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray()) ValidateElement(item);
        }
    }
}
