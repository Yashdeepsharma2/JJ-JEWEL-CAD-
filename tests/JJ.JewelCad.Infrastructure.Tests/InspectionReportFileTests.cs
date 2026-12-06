using System.Text.Json;
using JJ.JewelCad.Domain.Business;
using JJ.JewelCad.Domain.Production;
using JJ.JewelCad.Domain.Projects;
using JJ.JewelCad.Domain.Quality;
using JJ.JewelCad.Infrastructure.Quality;
using Xunit;

namespace JJ.JewelCad.Infrastructure.Tests;

public sealed class InspectionReportFileTests
{
    [Fact]
    public void ExportIncludesFailedAndUninspectedItemsWithoutInventedApproval()
    {
        var at = DateTimeOffset.UtcNow;
        var project = new CadProject(Guid.NewGuid(), "TEST owner", "TEST ring", "ring.3dm", at.AddDays(-2), at.AddDays(-1), JewelleryCategory.Rings);
        var customer = new CustomerRecord(Guid.NewGuid(), Guid.NewGuid(), "TEST customer", at.AddDays(-2), at, projectIds: new[] { project.Id });
        var order = new JewelleryOrder(Guid.NewGuid(), customer, "TEST order", JewelleryCategory.Rings, "TEST", 1, at.AddDays(-1), at, project: project);
        var job = new ProductionJob(Guid.NewGuid(), "TEST job", order, project,
            new ApprovedDesignReference(project.Id, Guid.NewGuid(), new string('A', 64), "TEST approver", at.AddHours(-1), "TEST evidence"),
            1, ProductionPriority.Normal, at, at, at.AddDays(1), "TEST", "TEST");
        var required = new InspectionChecklistItem(Guid.NewGuid(), "TEST surface", QualityArea.Surface, "TEST criteria", true);
        var optional = new InspectionChecklistItem(Guid.NewGuid(), "TEST clasp", QualityArea.HingesClasps, "TEST criteria", false);
        var checklist = new InspectionChecklist(Guid.NewGuid(), 1, "TEST checklist", JewelleryCategory.Rings,
            InspectionScope.PhysicalProduct, new[] { required, optional });
        var record = new InspectionRecord(Guid.NewGuid(), job, checklist, "TEST inspector", at, at.AddHours(1),
            new[] { new InspectionAnswer(required.Id, InspectionItemResult.Fail, "TEST observation", "TEST scratch") });
        var folder = Path.Combine(Path.GetTempPath(), "jj-qc-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var path = Path.Combine(folder, "inspection.json");
            InspectionReportFile.WriteNew(path, record);
            using var json = JsonDocument.Parse(File.ReadAllBytes(path));
            Assert.Equal("Failed", json.RootElement.GetProperty("outcome").GetString());
            Assert.Equal("NotInspected", json.RootElement.GetProperty("items")[1].GetProperty("result").GetString());
            Assert.Equal(record.Id, json.RootElement.GetProperty("inspectionId").GetGuid());
            Assert.Throws<IOException>(() => InspectionReportFile.WriteNew(path, record));
            Assert.Throws<ArgumentException>(() => InspectionReportFile.WriteNew(Path.Combine(folder, "report.pdf"), record));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
}
