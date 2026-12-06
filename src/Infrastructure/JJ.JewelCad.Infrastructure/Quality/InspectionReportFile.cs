using System.Text.Json;
using JJ.JewelCad.Domain.Quality;

namespace JJ.JewelCad.Infrastructure.Quality;

/// <summary>Explicit, portable JSON report of recorded answers. No live CAD results or PDF are manufactured.</summary>
public static class InspectionReportFile
{
    public static byte[] Render(InspectionRecord inspection)
    {
        ArgumentNullException.ThrowIfNull(inspection);
        return JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = 1,
            notice = InspectionRecord.ScopeNotice,
            inspectionId = inspection.Id, businessId = inspection.BusinessId,
            jobId = inspection.JobId, orderId = inspection.OrderId, projectId = inspection.ProjectId,
            snapshotId = inspection.SnapshotId, documentSha256 = inspection.DocumentSha256,
            inspectorId = inspection.InspectorId, startedAt = inspection.StartedAt,
            completedAt = inspection.CompletedAt, reinspectsId = inspection.ReinspectsId,
            scope = inspection.Checklist.Scope.ToString(), outcome = inspection.Outcome.ToString(),
            checklistId = inspection.Checklist.Id, checklistVersion = inspection.Checklist.Version,
            checklistName = inspection.Checklist.Name,
            items = inspection.Checklist.Items.Select(item =>
            {
                var answer = inspection.Answers.FirstOrDefault(a => a.ItemId == item.Id);
                return new
                {
                    id = item.Id, title = item.Title, area = item.Area.ToString(),
                    criteria = item.AcceptanceCriteria, required = item.Required,
                    allowNotApplicable = item.AllowNotApplicable,
                    result = answer?.Result.ToString() ?? "NotInspected",
                    source = answer?.Source, comment = answer?.Comment
                };
            }).ToArray(),
            approvalNotice = "This report is not a final approval or dispatch authorization. No gemstone certification or image analysis is implied."
        }, new JsonSerializerOptions { WriteIndented = true, MaxDepth = 16 });
    }

    public static void WriteNew(string path, InspectionRecord inspection)
    {
        if (!string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Use .json for an inspection data report.", nameof(path));
        var bytes = Render(inspection);
        var full = Path.GetFullPath(path);
        var parent = Path.GetDirectoryName(full)!;
        if (!Directory.Exists(parent)) throw new DirectoryNotFoundException(parent);
        var temporary = Path.Combine(parent, ".jj-qc-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes); stream.Flush(flushToDisk: true);
            }
            if (!File.ReadAllBytes(temporary).SequenceEqual(bytes)) throw new IOException("QC report verification failed.");
            File.Move(temporary, full, overwrite: false);
        }
        finally
        {
            try { File.Delete(temporary); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
