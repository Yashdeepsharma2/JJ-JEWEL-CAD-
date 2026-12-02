using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using JJ.JewelCad.Contracts;

namespace JJ.JewelCad.RhinoPlugin;

/// <summary>
/// Immutable view of the envelope fields a setting command needs. Extracted so the setting service can be reasoned
/// about (and unit-tested where a host exists) without re-reading the union on every line.
/// </summary>
internal readonly struct SettingCommandContext
{
    private SettingCommandContext(string requestId, string correlationId, string operation, string documentRevision, string settingId)
    {
        RequestId = requestId;
        CorrelationId = correlationId;
        Operation = operation;
        DocumentRevision = documentRevision;
        SettingId = settingId;
    }

    public string RequestId { get; }
    public string CorrelationId { get; }
    public string Operation { get; }
    public string DocumentRevision { get; }
    public string SettingId { get; }

    public static SettingCommandContext FromEnvelope(IpcEnvelope<RhinoToolRequest> envelope)
    {
        if (envelope is null) throw new ArgumentNullException(nameof(envelope));
        return new SettingCommandContext(
            envelope.RequestId,
            envelope.CorrelationId,
            envelope.Operation,
            envelope.DocumentRevision,
            envelope.Payload.Setting?.SettingId ?? string.Empty);
    }

    /// <summary>Deterministic one-time approval fingerprint (request + correlation + setting + document + revision).</summary>
    public string ApprovalFingerprint(string documentId)
    {
        var text = string.Join("|", RequestId, CorrelationId, Operation, SettingId, documentId, DocumentRevision);
        using var sha = SHA256.Create();
        var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(text));
        var builder = new StringBuilder(bytes.Length * 2);
        foreach (var value in bytes) builder.Append(value.ToString("x2", CultureInfo.InvariantCulture));
        return builder.ToString();
    }
}
