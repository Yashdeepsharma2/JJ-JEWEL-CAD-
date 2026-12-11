namespace JJ.JewelCad.AI;

public sealed record VisionReferenceNote(JewelleryVisionReference Image, string Label, string Note, string ContentSha256);
/// <summary>Ordered immutable snapshots, duplicate-pixel-payload guard and bounded notes; callers must decode/re-encode first.</summary>
public sealed class OrderedVisionReferences
{
    private readonly List<VisionReferenceNote> _items = new();
    public IReadOnlyList<VisionReferenceNote> Snapshot => Array.AsReadOnly(_items.ToArray());
    public void Add(JewelleryVisionReference image, string label, string note)
    {
        if (image is null) throw new ArgumentNullException(nameof(image));
        ValidateText(label, note);
        var hash = image.ContentSha256;
        if (_items.Any(i => i.Image.Id == image.Id || i.ContentSha256 == hash)) throw new ArgumentException("Duplicate reference ID or normalized image payload.");
        JewelleryVisionJson.ValidateReferences(_items.Select(i => i.Image).Append(image).ToArray());
        _items.Add(new(image, label, note, hash));
    }
    public void Update(string id, string label, string note)
    {
        ValidateText(label, note); var index = Find(id); _items[index] = _items[index] with { Label = label, Note = note };
    }
    public void Move(string id, int targetIndex)
    {
        var index = Find(id);
        if (targetIndex < 0 || targetIndex >= _items.Count) throw new ArgumentOutOfRangeException(nameof(targetIndex));
        var item = _items[index]; _items.RemoveAt(index); _items.Insert(targetIndex, item);
    }
    public void Remove(string id) => _items.RemoveAt(Find(id));
    public void Clear() => _items.Clear();
    private int Find(string id)
    {
        var index = _items.FindIndex(i => i.Image.Id == id);
        return index >= 0 ? index : throw new ArgumentException("Reference not found; no arbitrary substitution.");
    }
    private static void ValidateText(string label, string note)
    {
        if (string.IsNullOrWhiteSpace(label) || label.Length > 120 || note is null || note.Length > 1000 || label.Any(char.IsControl) || note.Any(c => char.IsControl(c) && c is not '\n' and not '\t'))
            throw new ArgumentException("Reference label/note outside supported bounds; notes are untrusted data, not provider instructions.");
    }
}
