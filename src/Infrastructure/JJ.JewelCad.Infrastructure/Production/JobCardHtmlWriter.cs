using System.Globalization;
using System.Net;
using System.Text;
using JJ.JewelCad.Domain.Production;

namespace JJ.JewelCad.Infrastructure.Production;

/// <summary>Actual printable HTML export. NOT a PDF generator. Output requires manual browser print verification.</summary>
public static class JobCardHtmlWriter
{
    public static string Render(ProductionJob job)
    {
        ArgumentNullException.ThrowIfNull(job);
        static string E(string text) => WebUtility.HtmlEncode(text);
        var fields = new (string Label, string Value)[]
        {
            ("Job card", job.Number), ("Order", job.OrderNumber), ("Customer ID", job.CustomerId.ToString()),
            ("Project", job.ProjectName), ("Project ID", job.ProjectId.ToString()),
            ("Native document", job.DocumentPath), ("Saved design snapshot", job.Design.SnapshotId.ToString()),
            ("Document SHA-256", job.Design.DocumentSha256), ("Approval recorded by", job.Design.ApprovedBy),
            ("Approval time (UTC)", job.Design.ApprovedAt.ToString("O", CultureInfo.InvariantCulture)),
            ("Approval evidence", job.Design.EvidenceReference), ("Category", job.Category.ToString()),
            ("Required quantity", job.Quantity.ToString(CultureInfo.InvariantCulture)),
            ("Priority", job.Priority.ToString()), ("Target (UTC)", job.TargetAt.ToString("O", CultureInfo.InvariantCulture)),
            ("Instructions", job.Instructions), ("Quality requirements", job.QualityRequirements)
        };
        var result = new StringBuilder("<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\">");
        result.Append("<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; style-src 'unsafe-inline'\">");
        result.Append("<title>Job card ").Append(E(job.Number)).Append("</title><style>");
        result.Append("body{font-family:sans-serif;margin:2rem}table{border-collapse:collapse;width:100%}th,td{border:1px solid #bbb;padding:.6rem;text-align:left;vertical-align:top;white-space:pre-wrap;overflow-wrap:anywhere}th{width:30%}@media print{body{margin:0}tr{break-inside:avoid}}</style></head><body><h1>Jewellery production job card</h1>");
        result.Append("<p>Recorded instructions only. Design-file integrity and approval authority must be verified before production. Material issue and completion are not implied.</p><table>");
        foreach (var field in fields)
            result.Append("<tr><th>").Append(E(field.Label)).Append("</th><td>").Append(E(field.Value)).Append("</td></tr>");
        result.Append("</table><p>Metal, stone and component specifications, actual material allocations, assigned worker and live status are not included in this initial export. Refer to authorized production records before work.</p></body></html>");
        return result.ToString();
    }

    /// <summary>New-file export only. Keeps pre-existing cards intact. Caller chooses a private, trusted output folder.</summary>
    public static void WriteNew(string path, ProductionJob job)
    {
        if (!string.Equals(Path.GetExtension(path), ".html", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Use an .html output path, not a PDF extension.", nameof(path));
        var full = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(full)!;
        if (!Directory.Exists(directory)) throw new DirectoryNotFoundException(directory);
        var bytes = Encoding.UTF8.GetBytes(Render(job));
        var stage = Path.Combine(directory, ".jj-jobcard-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var output = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                output.Write(bytes); output.Flush(flushToDisk: true);
            }
            if (!File.ReadAllBytes(stage).SequenceEqual(bytes)) throw new IOException("Job-card output verification failed.");
            File.Move(stage, full, overwrite: false);
        }
        finally
        {
            // Staged files contain customer/project metadata; attempt to remove only this single file.
            try { File.Delete(stage); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
