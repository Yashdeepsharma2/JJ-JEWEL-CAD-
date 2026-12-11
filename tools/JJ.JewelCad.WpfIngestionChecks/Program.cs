using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JJ.JewelCad.AI;
using JJ.JewelCad.Customer;

internal static class Program
{
    [STAThread]
    private static int Main()
    {
        try
        {
            var changed = 0; var removed = 0; var moved = 0;
            var source = BitmapSource.Create(2, 1, 96, 96, PixelFormats.Bgra32, null,
                new byte[] { 0, 0, 255, 255, 0, 255, 0, 255 }, 8);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(source));
            using var output = new MemoryStream(); encoder.Save(output); var bytes = output.ToArray();
            using var item = new ImageReferenceViewModel("reference.png", bytes, ".png", () => changed++, _ => removed++, (_, delta) => moved += delta);
            if (item.Reference.Width != 2 || item.Reference.Height != 1 || !item.Thumbnail.IsFrozen || item.OriginalSha256.Length != 64)
                throw new InvalidOperationException("Native WPF decode/thumbnail/provenance fixture failed.");
            item.Label = "Front"; item.Note = "Scale unknown";
            var label = item.Label; item.Label = new string('x', 121);
            if (changed != 2 || item.Label != label) throw new InvalidOperationException("Reference notes/label bounds failed.");
            item.MoveUpCommand.Execute(null); item.MoveDownCommand.Execute(null); item.RemoveCommand.Execute(null);
            if (removed != 1 || moved != 0) throw new InvalidOperationException("Reference lifecycle delegates failed.");
            var collection = new OrderedVisionReferences(); collection.Add(item.Reference, item.Label, item.Note);
            try { collection.Add(item.Reference, "Duplicate", ""); throw new InvalidOperationException("Duplicate reference accepted."); }
            catch (ArgumentException) { }
            try { using var invalid = new ImageReferenceViewModel("invalid.png", new byte[33], ".png", () => { }, _ => { }, (_, _) => { }); throw new InvalidOperationException("Malformed PNG accepted."); }
            catch (ArgumentException) { }
            Console.WriteLine("PASS: real WPF PNG decode/re-encode, frozen thumbnail, bounded reference editing, lifecycle delegates, duplicate/malformed refusal. Synthetic fixture only; no interactive/Rhino/provider acceptance.");
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"WPF ingestion regression failed ({exception.GetType().Name}); no private input/output logged.");
            return 1;
        }
    }
}
