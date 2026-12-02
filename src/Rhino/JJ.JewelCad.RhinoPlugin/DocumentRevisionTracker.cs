using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using Rhino;
using Rhino.DocObjects;
using Contracts = JJ.JewelCad.Contracts;

namespace JJ.JewelCad.RhinoPlugin;

/// <summary>Tracks live document revisions and a bounded, non-persistent change feed.</summary>
internal sealed class DocumentRevisionTracker
{
    private const int MaximumChangeEvents = 2048;
    private const int MaximumObjectIdsPerEvent = 64;

    private sealed class RevisionCounter
    {
        public long Value;
    }

    private readonly ConcurrentDictionary<uint, RevisionCounter> _revisions = new();
    private readonly ConcurrentDictionary<uint, byte> _openDocuments = new();
    private readonly object _changeGate = new();
    private readonly Queue<Contracts.RhinoDocumentChange> _changes = new();
    private long _sequence;
    private int _started;

    public DocumentRevisionTracker()
    {
    }

    public void Start()
    {
        if (Interlocked.Exchange(ref _started, 1) != 0) return;
        RhinoDoc.NewDocument += OnNewDocument;
        RhinoDoc.EndOpenDocument += OnDocumentOpened;
        RhinoDoc.CloseDocument += OnDocumentClosed;
        RhinoDoc.AddRhinoObject += OnObjectAdded;
        RhinoDoc.DeleteRhinoObject += OnObjectDeleted;
        RhinoDoc.ReplaceRhinoObject += OnObjectReplaced;
        RhinoDoc.UndeleteRhinoObject += OnObjectUndeleted;
        RhinoDoc.ModifyObjectAttributes += OnObjectAttributesChanged;
        RhinoDoc.DocumentPropertiesChanged += OnDocumentPropertiesChanged;
        RhinoDoc.SelectObjects += OnObjectsSelected;
        RhinoDoc.DeselectObjects += OnObjectsDeselected;
        RhinoDoc.DeselectAllObjects += OnAllObjectsDeselected;
        TrackDocument(RhinoDoc.ActiveDoc, "document.attached");
    }

    public void Stop()
    {
        if (Interlocked.Exchange(ref _started, 0) == 0) return;
        RhinoDoc.NewDocument -= OnNewDocument;
        RhinoDoc.EndOpenDocument -= OnDocumentOpened;
        RhinoDoc.CloseDocument -= OnDocumentClosed;
        RhinoDoc.AddRhinoObject -= OnObjectAdded;
        RhinoDoc.DeleteRhinoObject -= OnObjectDeleted;
        RhinoDoc.ReplaceRhinoObject -= OnObjectReplaced;
        RhinoDoc.UndeleteRhinoObject -= OnObjectUndeleted;
        RhinoDoc.ModifyObjectAttributes -= OnObjectAttributesChanged;
        RhinoDoc.DocumentPropertiesChanged -= OnDocumentPropertiesChanged;
        RhinoDoc.SelectObjects -= OnObjectsSelected;
        RhinoDoc.DeselectObjects -= OnObjectsDeselected;
        RhinoDoc.DeselectAllObjects -= OnAllObjectsDeselected;
    }

    public string GetRevision(RhinoDoc document)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        var counter = _revisions.GetOrAdd(document.RuntimeSerialNumber, static _ => new RevisionCounter());
        _openDocuments.TryAdd(document.RuntimeSerialNumber, 0);
        return FormatRevision(document.RuntimeSerialNumber, Interlocked.Read(ref counter.Value));
    }

    public IReadOnlyList<uint> GetKnownDocumentSerialNumbers(RhinoDoc? activeDocument)
    {
        if (activeDocument is not null) TrackDocument(activeDocument, "document.discovered");
        return _openDocuments.Keys.OrderBy(serial => serial).ToArray();
    }

    public long GetCurrentSequence()
    {
        lock (_changeGate) return _sequence;
    }

    public Contracts.RhinoChangeFeed ReadChanges(string documentId, long afterSequence, int limit)
    {
        if (string.IsNullOrWhiteSpace(documentId) || afterSequence < 0 || limit is < 1 or > 200)
            return new Contracts.RhinoChangeFeed(Array.Empty<Contracts.RhinoDocumentChange>(), Math.Max(0, afterSequence), false, false);

        lock (_changeGate)
        {
            var oldestRetained = _changes.Count == 0 ? _sequence + 1 : _changes.Peek().Sequence;
            var truncated = afterSequence < oldestRetained - 1;
            var matching = _changes
                .Where(item => item.Sequence > afterSequence && string.Equals(item.DocumentId, documentId, StringComparison.Ordinal))
                .ToArray();
            var page = matching.Take(limit).ToArray();
            var cursor = page.Length > 0 ? page[^1].Sequence : _sequence;
            return new Contracts.RhinoChangeFeed(page, cursor, truncated, matching.Length > page.Length);
        }
    }

    public void RecordChangeIfUnchanged(RhinoDoc document, string priorRevision, long priorSequence, string kind, IEnumerable<string>? objectIds, bool incrementsRevision)
    {
        if (document is null) return;
        var revisionUnchanged = string.Equals(GetRevision(document), priorRevision, StringComparison.Ordinal);
        var sequenceUnchanged = GetCurrentSequence() == priorSequence;
        if (revisionUnchanged && sequenceUnchanged)
            RecordChange(document, kind, objectIds, incrementsRevision);
    }

    private void TrackDocument(RhinoDoc? document, string kind)
    {
        if (document is null) return;
        var serial = document.RuntimeSerialNumber;
        var firstSeen = _openDocuments.TryAdd(serial, 0);
        _revisions.GetOrAdd(serial, static _ => new RevisionCounter());
        if (firstSeen && !string.Equals(kind, "document.attached", StringComparison.Ordinal))
            RecordChange(document, kind, Array.Empty<string>(), incrementsRevision: false);
    }

    private void RecordChange(RhinoDoc document, string kind, IEnumerable<string>? objectIds, bool incrementsRevision)
    {
        if (document is null) return;
        var serial = document.RuntimeSerialNumber;
        _openDocuments.TryAdd(serial, 0);
        var counter = _revisions.GetOrAdd(serial, static _ => new RevisionCounter());
        if (incrementsRevision) Interlocked.Increment(ref counter.Value);
        var revision = FormatRevision(serial, Interlocked.Read(ref counter.Value));
        var ids = (objectIds ?? Array.Empty<string>())
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaximumObjectIdsPerEvent)
            .ToArray();

        lock (_changeGate)
        {
            var change = new Contracts.RhinoDocumentChange(
                ++_sequence,
                serial.ToString(CultureInfo.InvariantCulture),
                revision,
                kind,
                ids,
                DateTimeOffset.UtcNow);
            _changes.Enqueue(change);
            while (_changes.Count > MaximumChangeEvents) _changes.Dequeue();
        }
    }

    private void CloseDocument(uint serial)
    {
        if (serial == 0) return;
        var counter = _revisions.GetOrAdd(serial, static _ => new RevisionCounter());
        var revision = FormatRevision(serial, Interlocked.Read(ref counter.Value));
        lock (_changeGate)
        {
            _changes.Enqueue(new Contracts.RhinoDocumentChange(
                ++_sequence,
                serial.ToString(CultureInfo.InvariantCulture),
                revision,
                "document.closed",
                Array.Empty<string>(),
                DateTimeOffset.UtcNow));
            while (_changes.Count > MaximumChangeEvents) _changes.Dequeue();
        }
        _openDocuments.TryRemove(serial, out _);
        _revisions.TryRemove(serial, out _);
    }

    private void OnNewDocument(object? sender, DocumentEventArgs args) => TrackDocumentFromEvent(sender, args, "document.created", allowActiveFallback: true);
    private void OnDocumentOpened(object? sender, DocumentOpenEventArgs args) => TrackDocumentFromEvent(sender, args, "document.opened", allowActiveFallback: true);

    private void OnDocumentClosed(object? sender, DocumentEventArgs args)
    {
        var serial = GetDocumentSerialNumber(sender, args, allowActiveFallback: false);
        if (serial != 0) CloseDocument(serial);
    }

    private void OnObjectAdded(object? sender, RhinoObjectEventArgs args) => TrackObjectChange(sender, args, "object.added");
    private void OnObjectDeleted(object? sender, RhinoObjectEventArgs args) => TrackObjectChange(sender, args, "object.deleted");
    private void OnObjectReplaced(object? sender, RhinoReplaceObjectEventArgs args) => TrackObjectChange(sender, args, "object.replaced");
    private void OnObjectUndeleted(object? sender, RhinoObjectEventArgs args) => TrackObjectChange(sender, args, "object.undeleted");
    private void OnObjectAttributesChanged(object? sender, RhinoModifyObjectAttributesEventArgs args) => TrackObjectChange(sender, args, "object.attributes.changed");
    private void OnDocumentPropertiesChanged(object? sender, DocumentEventArgs args) => TrackDocumentEvent(sender, args, "document.properties.changed", incrementsRevision: true);
    private void OnObjectsSelected(object? sender, RhinoObjectSelectionEventArgs args) => TrackDocumentEvent(sender, args, "selection.changed", incrementsRevision: false);
    private void OnObjectsDeselected(object? sender, RhinoObjectSelectionEventArgs args) => TrackDocumentEvent(sender, args, "selection.changed", incrementsRevision: false);
    private void OnAllObjectsDeselected(object? sender, RhinoDeselectAllObjectsEventArgs args) => TrackDocumentEvent(sender, args, "selection.changed", incrementsRevision: false);

    private void TrackObjectChange(object? sender, object args, string kind)
    {
        var document = GetDocument(sender, args);
        if (document is null) return;
        var objectId = GetObjectId(args);
        RecordChange(document, kind, objectId is null ? Array.Empty<string>() : new[] { objectId }, incrementsRevision: true);
    }

    private void TrackDocumentEvent(object? sender, object args, string kind, bool incrementsRevision)
    {
        var document = GetDocument(sender, args);
        if (document is not null) RecordChange(document, kind, Array.Empty<string>(), incrementsRevision);
    }

    private void TrackDocumentFromEvent(object? sender, object args, string kind, bool allowActiveFallback)
    {
        var serial = GetDocumentSerialNumber(sender, args, allowActiveFallback);
        if (serial == 0) return;
        var document = RhinoDoc.FromRuntimeSerialNumber(serial);
        if (document is not null) TrackDocument(document, kind);
        else
        {
            _openDocuments.TryAdd(serial, 0);
            _revisions.GetOrAdd(serial, static _ => new RevisionCounter());
        }
    }

    private static RhinoDoc? GetDocument(object? sender, object args)
    {
        if (sender is RhinoDoc senderDocument) return senderDocument;
        var documentProperty = args.GetType().GetProperty("Document", BindingFlags.Instance | BindingFlags.Public);
        return documentProperty?.GetValue(args) as RhinoDoc;
    }

    private static uint GetDocumentSerialNumber(object? sender, object args, bool allowActiveFallback)
    {
        if (sender is RhinoDoc senderDocument) return senderDocument.RuntimeSerialNumber;
        var argsType = args.GetType();
        foreach (var propertyName in new[] { "DocumentSerialNumber", "DocumentRuntimeSerialNumber" })
        {
            var property = argsType.GetProperty(propertyName, BindingFlags.Instance | BindingFlags.Public);
            if (property?.GetValue(args) is uint serial && serial != 0) return serial;
        }

        var document = argsType.GetProperty("Document", BindingFlags.Instance | BindingFlags.Public)?.GetValue(args) as RhinoDoc;
        if (document is not null) return document.RuntimeSerialNumber;
        return allowActiveFallback ? RhinoDoc.ActiveDoc?.RuntimeSerialNumber ?? 0 : 0;
    }

    private static string? GetObjectId(object args)
    {
        var value = args.GetType().GetProperty("ObjectId", BindingFlags.Instance | BindingFlags.Public)?.GetValue(args);
        return value is Guid id && id != Guid.Empty ? id.ToString("D") : null;
    }

    private static string FormatRevision(uint serial, long value) =>
        serial.ToString("x8", CultureInfo.InvariantCulture) + "-" + value.ToString("x16", CultureInfo.InvariantCulture);
}
