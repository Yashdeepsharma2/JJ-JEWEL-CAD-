using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace JJ.JewelCad.Infrastructure.Files;

public sealed record DesignDocumentSection(string Source, string Text);
public sealed record DesignDocumentExtraction(string SourceSha256, string Format, IReadOnlyList<DesignDocumentSection> Sections,
    string Notice)
{
    public string ReviewText => string.Join("\n", Sections.Select(s => $"[{s.Source}] {s.Text}"));
}

/// <summary>Bounded data-only extraction. No macros, relations, embedded objects, external resources or OCR execution.</summary>
public static class DesignDocumentReader
{
    public const int MaximumBytes = 2 * 1024 * 1024;
    public const int MaximumCharacters = 12000;
    public static DesignDocumentExtraction Extract(byte[] source, string extension)
    {
        if (source is null || source.Length is < 1 or > MaximumBytes) throw new InvalidDataException("Document outside 1 byte–2 MiB limit.");
        extension = extension.ToLowerInvariant();
        var sections = new List<DesignDocumentSection>(); var total = 0;
        void Add(string location, string text)
        {
            if (text.Any(c => char.IsControl(c) && c is not '\t' and not '\n' and not '\r')) throw new InvalidDataException("Document contains binary/control characters.");
            if (string.IsNullOrWhiteSpace(text)) return;
            if (sections.Count >= 1000 || (total += text.Length + location.Length + 4) > MaximumCharacters) throw new InvalidDataException("Document exceeds review character/section budget; not silently truncated.");
            sections.Add(new(location, text));
        }
        if (extension is ".txt" or ".md" or ".csv")
        {
            if (source.Length > 32 * 1024) throw new InvalidDataException("Plain text exceeds 32 KiB limit.");
            string text;
            try { text = new UTF8Encoding(false, true).GetString(source).TrimStart('\uFEFF').Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n'); }
            catch (DecoderFallbackException) { throw new InvalidDataException("Document must use strict UTF-8."); }
            var lines = text.Split('\n');
            for (var i = 0; i < lines.Length; i++) Add($"line {i + 1}", lines[i]);
        }
        else if (extension == ".docx")
        {
            using var zip = new ZipArchive(new MemoryStream(source, false), ZipArchiveMode.Read);
            if (zip.Entries.Count is < 1 or > 256) throw new InvalidDataException("DOCX archive entry budget exceeded.");
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase); long expanded = 0;
            foreach (var entry in zip.Entries)
            {
                if (!names.Add(entry.FullName) || entry.FullName.Contains('\\') || entry.FullName.StartsWith('/') || entry.FullName.Split('/').Any(p => p is ".." or ".") ||
                    (expanded += entry.Length) > 8 * 1024 * 1024 || entry.Length > 2 * 1024 * 1024 ||
                    entry.FullName.EndsWith("vbaProject.bin", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Unsafe/oversized/duplicate/macro-enabled DOCX package.");
            }
            var body = zip.GetEntry("word/document.xml") ?? throw new InvalidDataException("DOCX main document missing.");
            using var input = body.Open();
            using var buffer = new MemoryStream();
            var chunk = new byte[8192]; int read;
            while ((read = input.Read(chunk, 0, chunk.Length)) > 0)
            {
                if (buffer.Length + read > 2 * 1024 * 1024) throw new InvalidDataException("Expanded DOCX main part exceeds byte budget.");
                buffer.Write(chunk, 0, read);
            }
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 2 * 1024 * 1024, MaxCharactersFromEntities = 0 };
            buffer.Position = 0;
            using (var depthReader = XmlReader.Create(buffer, settings))
                while (depthReader.Read()) if (depthReader.Depth > 64) throw new InvalidDataException("DOCX XML nesting exceeds limit.");
            buffer.Position = 0;
            using var reader = XmlReader.Create(buffer, settings);
            var xml = XDocument.Load(reader, LoadOptions.None);
            XNamespace w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
            var root = xml.Root;
            if (root is null || root.Name != w + "document" || root.Element(w + "body") is not { } documentBody) throw new InvalidDataException("Unsupported DOCX namespace/body.");
            var paragraphs = documentBody.Descendants(w + "p"); var index = 0;
            foreach (var paragraph in paragraphs)
            {
                index++;
                // Exclude field instructions, hidden/deleted runs and relationships; visible text only, not executable instructions.
                var text = new StringBuilder();
                foreach (var node in paragraph.Descendants().Where(n => n.Name == w + "t" || n.Name == w + "tab" || n.Name == w + "br"))
                {
                    if (node.Ancestors(w + "del").Any() || node.Ancestors(w + "r").Any(r => r.Element(w + "rPr")?.Element(w + "vanish") is not null)) continue;
                    text.Append(node.Name == w + "tab" ? "\t" : node.Name == w + "br" ? "\n" : node.Value);
                }
                Add($"paragraph {index}" + (paragraph.Ancestors(w + "tc").Any() ? " (table cell)" : ""), text.ToString());
            }
        }
        else throw new InvalidDataException("Supported: UTF-8 TXT/MD/CSV and bounded DOCX visible paragraphs/table cells. PDF/OCR/encrypted/legacy DOC are not supported; no cloud fallback.");
        if (sections.Count == 0) throw new InvalidDataException("No supported visible text; image-only/scanned input requires a separately qualified OCR path.");
        return new(Convert.ToHexString(SHA256.HashData(source)), extension, sections.AsReadOnly(),
            "Untrusted extracted text; review before consented send. No units/dimensions inferred. DOCX page numbers/layout, images, headers, footers, formulas and embedded objects are not extracted. Original source is unchanged.");
    }
}
