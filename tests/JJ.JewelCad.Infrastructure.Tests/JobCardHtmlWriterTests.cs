using JJ.JewelCad.Domain.Business;
using JJ.JewelCad.Domain.Production;
using JJ.JewelCad.Domain.Projects;
using JJ.JewelCad.Infrastructure.Production;
using Xunit;

namespace JJ.JewelCad.Infrastructure.Tests;

public sealed class JobCardHtmlWriterTests
{
    private static ProductionJob TestJob()
    {
        var now = DateTimeOffset.UtcNow;
        var project = new CadProject(Guid.NewGuid(), "TEST owner", "TEST ring <script>alert(1)</script>", "ring.3dm",
            now.AddDays(-2), now.AddDays(-1), JewelleryCategory.Rings);
        var customer = new CustomerRecord(Guid.NewGuid(), Guid.NewGuid(), "TEST customer", now.AddDays(-2), now,
            projectIds: new[] { project.Id });
        var order = new JewelleryOrder(Guid.NewGuid(), customer, "TEST-ORDER", JewelleryCategory.Rings,
            "TEST order", 1, now.AddDays(-1), now, project: project);
        var approval = new ApprovedDesignReference(project.Id, Guid.NewGuid(), new string('A', 64),
            "TEST reviewer", now.AddHours(-1), "TEST evidence; not a real approved design");
        return new ProductionJob(Guid.NewGuid(), "TEST-JOB", order, project, approval, 1,
            ProductionPriority.Normal, now, now, now.AddDays(2), "TEST instructions", "TEST criteria");
    }

    [Fact]
    public void RenderEscapesMetadataAndIdentifiesMissingSpecifications()
    {
        var html = JobCardHtmlWriter.Render(TestJob());
        Assert.DoesNotContain("<script>", html);
        Assert.Contains("&lt;script&gt;", html);
        Assert.Contains("TEST-ORDER", html);
        Assert.Contains("not included", html);
        Assert.Contains("Content-Security-Policy", html);
    }

    [Fact]
    public void WritesActualHtmlAndRefusesOverwriteOrFalsePdfExtension()
    {
        var folder = Path.Combine(Path.GetTempPath(), "jj-jobcard-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var job = TestJob();
            var path = Path.Combine(folder, "card.html");
            JobCardHtmlWriter.WriteNew(path, job);
            Assert.Equal(JobCardHtmlWriter.Render(job), File.ReadAllText(path));
            Assert.Throws<IOException>(() => JobCardHtmlWriter.WriteNew(path, job));
            Assert.Throws<ArgumentException>(() => JobCardHtmlWriter.WriteNew(Path.Combine(folder, "card.pdf"), job));
            Assert.Equal(JobCardHtmlWriter.Render(job), File.ReadAllText(path));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
}
