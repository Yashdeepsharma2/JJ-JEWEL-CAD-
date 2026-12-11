using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using JJ.JewelCad.AI;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Infrastructure.Files;

internal static class IngestionWorkspaceChecks
{
    public static void Run()
    {
        var triangle = Encoding.UTF8.GetBytes("v 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 3\n");
        var asset = ImportedMeshInspector.Inspect(triangle, ".obj");
        if (asset.Inspection.BoundaryEdges != 3 || asset.Inspection.ConnectedFaceComponents != 1 || asset.Inspection.Triangles != 1 ||
            asset.Inspection.Units != "unknown" || !asset.Original.SequenceEqual(triangle)) throw new Exception("Triangle inspection/original preservation failed.");
        var split = ImportedMeshInspector.Inspect(Encoding.UTF8.GetBytes("v 0 0 0\nv 1 0 0\nv 0 1 0\nv 5 0 0\nv 6 0 0\nv 5 1 0\nf 1 2 3\nf 4 5 6\n"), ".obj");
        if (split.Inspection.ConnectedFaceComponents != 2) throw new Exception("Disconnected mesh interpreted as one component.");
        var binary = new byte[134]; BinaryPrimitives.WriteUInt32LittleEndian(binary.AsSpan(80, 4), 1);
        BinaryPrimitives.WriteSingleLittleEndian(binary.AsSpan(108, 4), 1); // second vertex X
        BinaryPrimitives.WriteSingleLittleEndian(binary.AsSpan(124, 4), 1); // third vertex Y
        if (ImportedMeshInspector.Inspect(binary, ".stl").Inspection.Triangles != 1) throw new Exception("Binary STL triangle failed.");
        binary[132] = 1; Reject(() => ImportedMeshInspector.Inspect(binary, ".stl"));
        Reject(() => ImportedMeshInspector.Inspect(new byte[84], ".stl"));
        Reject(() => ImportedMeshInspector.Inspect(triangle, ".glb"));
        var plain = DesignDocumentReader.Extract(Encoding.UTF8.GetBytes("ring diameter: unknown\nask customer"), ".txt");
        if (!plain.ReviewText.Contains("line 2", StringComparison.Ordinal)) throw new Exception("Text source attribution missing.");
        Reject(() => DesignDocumentReader.Extract(new byte[] { 255 }, ".txt"));
        Reject(() => DesignDocumentReader.Extract("%PDF"u8.ToArray(), ".pdf"));
        var docx = Docx("<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body><w:p><w:r><w:t>Review only</w:t></w:r></w:p><w:tbl><w:tr><w:tc><w:p><w:r><w:t>Unknown mm</w:t></w:r></w:p></w:tc></w:tr></w:tbl></w:body></w:document>");
        var result = DesignDocumentReader.Extract(docx, ".docx");
        if (result.Sections.Count != 2 || !result.Sections[1].Source.Contains("table cell", StringComparison.Ordinal)) throw new Exception("DOCX paragraph/table attribution failed.");
        Reject(() => DesignDocumentReader.Extract(Docx("<!DOCTYPE x [<!ENTITY ext SYSTEM 'file:///never-read'>]><x>&ext;</x>"), ".docx"));
        var references = new OrderedVisionReferences();
        var first = new JewelleryVisionReference("front", JewelleryReferenceView.Front, Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGP4z8AAAAMBAQDJ/pLvAAAAAElFTkSuQmCC"));
        var second = new JewelleryVisionReference("side", JewelleryReferenceView.Side, Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGNg+M8AAAICAQB7CYF4AAAAAElFTkSuQmCC"));
        references.Add(first, "Front", "Unknown scale"); references.Add(second, "Side", "Reference only");
        Reject(() => references.Add(new JewelleryVisionReference("duplicate", JewelleryReferenceView.Additional, Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGP4z8AAAAMBAQDJ/pLvAAAAAElFTkSuQmCC")), "Duplicate pixels", ""));
        references.Move("side", 0); references.Update("front", "Front ring", "Ask measured diameter");
        if (references.Snapshot[0].Image.Id != "side" || references.Snapshot[1].Note != "Ask measured diameter") throw new Exception("Reference order/notes lost.");
        references.Remove("side"); if (references.Snapshot.Count != 1) throw new Exception("Reference removal failed.");
        var workspace = new ProjectConversationWorkspace(); var conversation = workspace.Create("project-a", "Reference ring"); var now = DateTimeOffset.UtcNow;
        workspace.Append("project-a", conversation.ConversationId, new AiMessage(AiMessageRole.User, "unknown scale", now));
        workspace.Append("project-a", conversation.ConversationId, new AiMessage(AiMessageRole.Assistant, "ask scale", now), "fixture-provider", "fixture-model");
        if (workspace.BuildContext("project-a", conversation.ConversationId, 100).Messages.Count != 2 || workspace.BuildContext("project-a", conversation.ConversationId, 1).OmittedMessages != 2)
            throw new Exception("Whole-turn context budget failed.");
        Reject(() => workspace.Get("project-b", conversation.ConversationId));
        workspace.Archive("project-a", conversation.ConversationId, true);
        Reject(() => workspace.Append("project-a", conversation.ConversationId, new AiMessage(AiMessageRole.User, "no mutation", now)));
        if (!workspace.ExportJson("project-a", conversation.ConversationId).Contains("fixture-model", StringComparison.Ordinal)) throw new Exception("Export lost response attribution.");
        workspace.Delete("project-a", conversation.ConversationId); Reject(() => workspace.Get("project-a", conversation.ConversationId));
        Console.WriteLine("Synthetic ingestion/workspace: bounded OBJ/STL, document extraction, project isolation/context checks passed; no native/UI/OCR evidence.");
    }
    private static byte[] Docx(string xml)
    {
        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, true))
        { using var writer = new StreamWriter(archive.CreateEntry("word/document.xml").Open(), new UTF8Encoding(false)); writer.Write(xml); }
        return output.ToArray();
    }
    private static void Reject(Action action)
    {
        try { action(); }
        catch (Exception e) when (e is InvalidDataException or DomainValidationException or System.Xml.XmlException or ArgumentException) { return; }
        throw new Exception("Unsafe/unsupported ingestion/workspace fixture accepted.");
    }
}
