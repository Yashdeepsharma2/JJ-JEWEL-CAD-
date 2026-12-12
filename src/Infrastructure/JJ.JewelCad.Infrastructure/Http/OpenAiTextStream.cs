using System.Text;
using System.Text.Json;

namespace JJ.JewelCad.Infrastructure.Http;

/// <summary>Opt-in single-choice OpenAI chat SSE text reader. Partial output never becomes an approved tool plan.</summary>
public static class OpenAiTextStream
{
    public static async Task<string> ReadAsync(Stream stream, int maximumCharacters, CancellationToken token, IProgress<string>? progress = null)
    {
        if (maximumCharacters is < 1 or > 256000) throw new ArgumentOutOfRangeException(nameof(maximumCharacters));
        using var reader = new StreamReader(stream, new UTF8Encoding(false, true), false, 4096, leaveOpen: true);
        var output = new StringBuilder(); var line = new StringBuilder();
        var block = new char[1024]; var received = 0; var events = 0; var stopped = false; var done = false;
        int count;
        while ((count = await reader.ReadAsync(block.AsMemory(), token).ConfigureAwait(false)) != 0)
        {
            received += count;
            if (received > 6 * 1024 * 1024) throw new InvalidDataException("Text stream exceeds character budget.");
            for (var index = 0; index < count; index++)
            {
                var character = block[index];
                if (character != '\n')
                {
                    if (line.Length >= 32768) throw new InvalidDataException("Text stream record exceeds line budget.");
                    line.Append(character); continue;
                }
                var text = line.ToString().TrimEnd('\r'); line.Clear();
                if (text.Length == 0 || text.StartsWith(':')) continue;
                if (done || !text.StartsWith("data: ", StringComparison.Ordinal) || ++events > 20000)
                    throw new InvalidDataException("Unsupported or excessive text stream record.");
                var data = text[6..];
                if (data == "[DONE]") { if (!stopped) throw new InvalidDataException("Incomplete text stream."); done = true; continue; }
                using var json = JsonDocument.Parse(data, new JsonDocumentOptions { MaxDepth = 16 });
                AiProviderWireProtocol.RejectAmbiguousProperties(json.RootElement);
                if (json.RootElement.TryGetProperty("error", out _)) throw new InvalidDataException("Provider stream reported an error; partial response discarded.");
                var choices = json.RootElement.GetProperty("choices");
                // Optional trailing usage packet is not a text candidate or verified billing record.
                if (choices.GetArrayLength() == 0 && stopped && json.RootElement.TryGetProperty("usage", out _)) continue;
                if (stopped || choices.GetArrayLength() != 1) throw new InvalidDataException("Only one uninterrupted stream candidate is supported.");
                var choice = choices[0];
                if (choice.GetProperty("index").GetInt32() != 0) throw new InvalidDataException("Unexpected stream candidate index.");
                var delta = choice.GetProperty("delta");
                if (delta.TryGetProperty("tool_calls", out _) || delta.TryGetProperty("function_call", out _) ||
                    (delta.TryGetProperty("refusal", out var refusal) && refusal.ValueKind != JsonValueKind.Null))
                    throw new InvalidDataException("Stream requested unsupported tool execution or refusal; no plan adopted.");
                if (delta.TryGetProperty("content", out var content) && content.ValueKind != JsonValueKind.Null)
                {
                    var chunk = content.GetString() ?? string.Empty;
                    if (output.Length + chunk.Length > maximumCharacters) throw new InvalidDataException("Stream text exceeds output budget.");
                    output.Append(chunk);
                    try { progress?.Report(chunk); } catch { /* Display callbacks cannot authorize or modify provider execution. */ }
                }
                if (choice.TryGetProperty("finish_reason", out var finish) && finish.ValueKind != JsonValueKind.Null)
                {
                    if (finish.GetString() != "stop") throw new InvalidDataException("Stream truncated or requested unsupported execution.");
                    stopped = true;
                }
            }
        }
        token.ThrowIfCancellationRequested();
        if (line.Length != 0 || !done || !stopped || string.IsNullOrWhiteSpace(output.ToString()))
            throw new InvalidDataException("Interrupted/incomplete text stream; partial output discarded.");
        return output.ToString();
    }
}
