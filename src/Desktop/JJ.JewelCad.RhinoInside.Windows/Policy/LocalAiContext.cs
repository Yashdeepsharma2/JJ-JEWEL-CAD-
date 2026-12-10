using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace JJ.JewelCad.RhinoInside.Windows.Policy;

/// <summary>Local read-only selection facts. No names, user strings, geometry, file paths or provider credentials.</summary>
public sealed record LocalAiObject(Guid Id, Guid LayerId, string Kind, bool Hidden, bool Locked, bool Reference);

/// <summary>
/// Explicit grounding envelope inspired by RhinoAI GetContext/GetSelection. This is not MCP,
/// a tool executor, a provider request, or permission to change the document.
/// </summary>
public sealed class LocalAiContext
{
    public const int MaximumSelection = 64;
    public const int MaximumJsonLength = 32000;
    private readonly LocalAiObject[] _selection;

    public LocalAiContext(WorkspaceContext context, string units, double tolerance,
        int layerCount, WorkspaceView activeTile, IEnumerable<LocalAiObject> selection)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(selection);
        if (string.IsNullOrWhiteSpace(units) || units.Length > 40 || units.Any(char.IsControl) ||
            !double.IsFinite(tolerance) || tolerance <= 0 || layerCount < 0 ||
            layerCount > WorkspaceSnapshot.MaximumLayers || !Enum.IsDefined(typeof(WorkspaceView), activeTile))
        {
            throw new ArgumentException("Invalid local document context.");
        }
        _selection = selection.Take(MaximumSelection + 1).ToArray();
        if (_selection.Length > MaximumSelection || _selection.Any(item => item is null ||
            item.Id == Guid.Empty || item.LayerId == Guid.Empty || string.IsNullOrWhiteSpace(item.Kind) ||
            item.Kind.Length > 100 || item.Kind.Any(c => !char.IsLetterOrDigit(c) && c != '_')) ||
            _selection.Select(item => item.Id).Distinct().Count() != _selection.Length)
        {
            throw new ArgumentException("Selection must contain at most 64 unique, real object references with layer identities.");
        }
        Array.Sort(_selection, (first, second) => first.Id.CompareTo(second.Id));
        Document = context.Document;
        // Backend revision may include a local filename. Never put its raw value into preview/provider data.
        RevisionToken = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(context.Revision)));
        Units = units;
        AbsoluteTolerance = tolerance;
        LayerCount = layerCount;
        ActiveTile = activeTile;
    }

    public uint Document { get; }
    public string RevisionToken { get; }
    public string Units { get; }
    public double AbsoluteTolerance { get; }
    public int LayerCount { get; }
    public WorkspaceView ActiveTile { get; }
    public IReadOnlyList<LocalAiObject> Selection => Array.AsReadOnly(_selection);

    public bool Matches(LocalAiContext? other) => other is not null && Document == other.Document &&
        RevisionToken == other.RevisionToken && Units == other.Units && AbsoluteTolerance == other.AbsoluteTolerance &&
        LayerCount == other.LayerCount && ActiveTile == other.ActiveTile && _selection.SequenceEqual(other._selection);

    public string ToPreviewJson()
    {
        var json = JsonSerializer.Serialize(new
        {
            schemaVersion = 1,
            kind = "jj.local-ai-context",
            readOnly = true,
            uploaded = false,
            grantsExecutionPermission = false,
            document = new { serial = Document, revisionToken = RevisionToken, units = Units, absoluteTolerance = AbsoluteTolerance, layerCount = LayerCount },
            activeTile = ActiveTile.ToString(),
            selection = _selection.Select(item => new
            {
                id = item.Id, layerId = item.LayerId, type = item.Kind,
                hidden = item.Hidden, locked = item.Locked, reference = item.Reference,
                editableByStateOnly = !item.Hidden && !item.Locked && !item.Reference
            }),
            limitations = new[]
            {
                "Local preview only; no data has been sent to an AI provider by this route.",
                "Stored units/tolerance do not supply missing design dimensions or authorize rescaling.",
                "Object IDs and editable flags are context, not target intent, license approval or execution permission.",
                "A later proposal needs fresh identity/revision/selection checks, explicit targets, preview and approval.",
                "No inferred geometry, volume, density, strength, assembly validity or manufacturing certification."
            }
        }, new JsonSerializerOptions { WriteIndented = true });
        if (json.Length > MaximumJsonLength) throw new InvalidOperationException("Local context JSON budget exceeded.");
        return json;
    }
}
