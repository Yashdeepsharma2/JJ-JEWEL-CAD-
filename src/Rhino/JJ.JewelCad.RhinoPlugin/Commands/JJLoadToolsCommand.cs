using System.Xml;
using System.Xml.Linq;
using Rhino;
using Rhino.Commands;

namespace JJ.JewelCad.RhinoPlugin.Commands;

/// <summary>Explicit opt-in to packaged native menus. No generated or user-provided macro text is accepted.</summary>
public sealed class JJLoadToolsCommand : Command
{
    public override string EnglishName => "JJLOADTOOLS";
    protected override Result RunCommand(RhinoDoc doc, RunMode mode)
    {
        var path = Path.Combine(Path.GetDirectoryName(typeof(JJLoadToolsCommand).Assembly.Location)!, "Resources", "JJ-JEWEL-CAD.rui");
        try
        {
            var allowed = new HashSet<string>(StringComparer.Ordinal) { "! _JJSMARTLIBRARY", "! _JJWORKSPACE", "! _JJAIWORKSHOP", "! _JJPROPERTIES",
                "! _JJJEWELLERYVARIANT", "! _JJEMBOSS", "! _JJNAMEPLATE", "! _JJSOLIDTEXT", "! _JJENGRAVE", "! _JJPATTERN", "! _JJCONNECTOR", "! _JJASSIGNMATERIAL", "! _JJRENDERING", "! _JJANIMATION", "! _JJMANUFACTURING", "! _JJCADFILES", "! _JJSURFACEWORKSHOP", "! _JJPATTERNDESIGNER", "! _JJDECORATION", "! _JJINTELLIGENTSETTING", "! _JJHOOP", "! _JJDANGLE", "! _JJLINKBRACELET", "! _JJSTUD", "! _JJDROPEARRING", "! _JJGEOMETRICPENDANT", "! _JJCABLENECKLACE", "! _JJCONNECTEDRING", "! _JJEDITASSEMBLY", "! _JJBANGLE", "! _JJSOLIDKADA", "! _JJFLATSHANK", "! _JJROUNDEDSHANK", "! _JJTAPEREDPROFILE", "! _JJEDITRING", "! _JJGEMSTONE",
                "! _JJPRONGSETTING", "! _JJBEZELSETTING", "! _JJEDITGEMSTONE", "! _JJPLACEGEMSTONE" };
            using var reader = XmlReader.Create(path, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 256_000 });
            var xml = XDocument.Load(reader);
            var scripts = xml.Descendants("script").ToArray();
            if (scripts.Length != allowed.Count || scripts.Select(s => s.Value).Distinct().Count() != allowed.Count || scripts.Any(s => !allowed.Contains(s.Value)))
                throw new InvalidDataException("Packaged toolbar macro allow-list mismatch.");
            reader.Close();
            var file = RhinoApp.ToolbarFiles.FindByPath(path) ?? RhinoApp.ToolbarFiles.Open(path);
            if (file is null) { RhinoApp.WriteLine("Rhino did not open the packaged JJ toolbar file."); return Result.Failure; }
            for (var index = 0; index < file.GroupCount; index++) file.GetGroup(index).Visible = true;
            RhinoApp.WriteLine("JJ toolbar file loaded. Use Rhino's native docking to place it at the top. Check the JJ-JEWEL-CAD menu; appearance/runtime verification is pending.");
            return Result.Success;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or XmlException or InvalidOperationException)
        { RhinoApp.WriteLine("JJ toolbar file is missing, invalid or could not be loaded. Existing Rhino layout was not replaced."); return Result.Failure; }
    }
}
