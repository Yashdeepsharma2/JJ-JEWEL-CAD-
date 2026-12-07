using System.Runtime.InteropServices;
using Eto.Forms;
using Eto.Drawing;
using JJ.JewelCad.Domain;
using Rhino;
using Rhino.Geometry;
using Rhino.UI;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

/// <summary>Revision-invalidated bounded read-only analytics. No provider context is transmitted.</summary>
[Guid("E512D6D8-18DB-48D2-8A0E-E405DA193F61")]
public sealed class DesignIntelligencePanel:LiveWorkspacePanel
{
    private readonly TextArea _metrics=new(){ReadOnly=true,Height=320,Wrap=true};
    private readonly TextArea _inspection=new(){ReadOnly=true,Height=190,Wrap=true};
    private readonly CheckBox _auto=new(){Text="Refresh bounded metrics when document revision changes",Checked=true};
    private readonly Label _selection=new(){Text="No selection."};
    private string? _key;private string? _inspectionKey;private bool _force=true;
    public DesignIntelligencePanel(uint documentSerialNumber)
    {
        var layout=new DynamicLayout{Padding=new Padding(10),DefaultSpacing=new Size(6,8)};
        layout.AddRow(new Label{Text="JJ — Design Intelligence · bounded document analytics"});layout.AddRow(DocumentStatus);layout.AddRow(_auto);
        var refresh=new Button{Text="Refresh metrics now"};refresh.Click+=(_,_)=>{_force=true;RefreshDocument(RhinoDoc.ActiveDoc);};layout.AddRow(refresh);
        layout.AddRow(_selection);layout.AddRow(_metrics);
        var inspect=new Button{Text="Run existing Phase55 inspector on current selection (1–64, mm)"};
        inspect.Click+=(_,_)=>{
            try
            {
                var doc=RhinoDoc.ActiveDoc??throw new ArgumentException("No document.");var captured=Key(doc);
                var ids=doc.Objects.GetSelectedObjects(false,false).Take(65).Select(o=>o.Id).ToArray();
                var report=JewelleryGeometryInspector.Inspect(doc,ids);
                if(Key(doc)!=captured)throw new ArgumentException("Document changed during inspection; results discarded.");
                _inspectionKey=captured;_inspection.Text=report.Summary+"\n"+string.Join("\n",report.Findings.Select(f=>f.Code+" / "+f.Evidence+" / "+f.Severity+" | "+f.Message))+"\nFor object navigation and consented AI explanations open AI Workshop → Jewellery Inspector. No comprehensive integrity/clearance pass implied.";
            }
            catch(Exception ex)when(ex is ArgumentException or InvalidOperationException or OperationCanceledException){_inspectionKey=null;_inspection.Text="Inspection incomplete: "+ex.Message+". No clean-result claim.";}
        };
        layout.AddRow(inspect);layout.AddRow(_inspection);_inspection.Text="Geometry integrity/constraints/assembly/clearance/continuity: NOT CHECKED. IsValid counts are not comprehensive inspection.";
        var dependencies=new Button{Text="Actual smart-instance dependency browser"};dependencies.Click+=(_,_)=>{if(RhinoDoc.ActiveDoc is{} doc)ComponentDependencyControls.Show(doc);};layout.AddRow(dependencies);
        var workshop=new Button{Text="Open AI Workshop / finding explanations (separate consent)"};workshop.Click+=(_,_)=>Panels.OpenPanel(typeof(AiWorkshopPanel).GUID);layout.AddRow(workshop);
        layout.AddRow(new Label{Text="Counts are CAD objects, not necessarily jewellery components. Category labels below require validated Smart.Configuration.\nWorld-axis bounding envelope is NOT ring size, wall thickness, exact diameter or manufacturing dimensions.\nRead-only, no automatic repair/optimization or provider upload. Source implementation not runtime verified."});
        Content=new Scrollable{Content=layout};
    }
    private static string Key(RhinoDoc doc)=>doc.RuntimeSerialNumber+"/"+(JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)??throw new ArgumentException("Missing document revision."))+"/"+doc.ModelUnitSystem+"/"+doc.ModelAbsoluteTolerance.ToString("R",System.Globalization.CultureInfo.InvariantCulture);
    protected override void RefreshDocument(RhinoDoc? document)
    {
        if(document is null){_key=null;_inspectionKey=null;_metrics.Text="No active document. Metrics cleared.";_selection.Text="No selection.";_inspection.Text="No current inspection.";return;}
        var key=Key(document);var selected=document.Objects.GetSelectedObjects(false,false).Take(65).Select(o=>o.Id).ToArray();
        _selection.Text=selected.Length>64?"Selection exceeds64objects; narrow selection for inspection.":"Selected objects: "+selected.Length;
        if(_inspectionKey is not null&&_inspectionKey!=key){_inspectionKey=null;_inspection.Text="STALE — document/revision changed; run inspection again. No current validation result.";}
        if(!_force&&key==_key)return;
        if(!_force&&_auto.Checked!=true){_metrics.Text="STALE/NOT REFRESHED — click Refresh metrics now. Previous values withheld.";return;}
        _force=false;_key=null;
        try
        {
            var objects=document.Objects.Take(1001).ToArray();var truncated=objects.Length>1000;
            var rows=new List<DesignObjectObservation>();var envelope=BoundingBox.Empty;var boundsUnavailable=0;var invalidMetadata=0;long meshFaces=0;
            foreach(var obj in objects.Take(1000))
            {
                var geometry=obj.Geometry??throw new ArgumentException("An enumerated object has no geometry; metrics incomplete.");
                string? category=null;
                if(obj.Attributes.GetUserString(SmartComponentHost.Key) is not null)
                {
                    try{var c=SmartComponentHost.Read(obj);category=c.Validate(SmartComponentHost.Catalogue).Category.ToString();}
                    catch(Exception ex)when(ex is ArgumentException or InvalidOperationException or System.Text.Json.JsonException){invalidMetadata++;}
                }
                rows.Add(new(obj.Id,obj.ObjectType.ToString(),geometry.IsValid,category));
                var box=geometry.GetBoundingBox(true);if(box.IsValid)envelope.Union(box);else boundsUnavailable++;
                if(geometry is Mesh mesh)meshFaces+=mesh.Faces.Count;
            }
            var summary=new DesignAnalyticsSummary(rows,truncated);
            if(Key(document)!=key)throw new ArgumentException("Document changed during metrics capture; discard and refresh.");
            var text=(truncated?"PARTIAL — first1000enumerated objects; totals/distributions/envelope are NOT whole-document values.":"Enumerated object scope: all objects returned by Rhino ObjectTable (not definition geometry).")+
                "\nObserved CAD objects: "+summary.ObjectCount+"\nRhino Geometry.IsValid=false: "+summary.InvalidObjectCount+" (not full integrity inspection)\n"+
                "Geometry type distribution (ObjectType):\n"+string.Join("\n",summary.GeometryTypes.OrderBy(p=>p.Key).Select(p=>p.Key+": "+p.Value))+
                "\nValidated smart-metadata object categories (not distinct component count):\n"+string.Join("\n",summary.RegisteredObjectCategories.OrderBy(p=>p.Key).Select(p=>p.Key+": "+p.Value))+
                "\nObjects with unknown/unrecognized component classification: "+summary.UnknownComponentObjects+"\nInvalid Smart.Configuration records: "+invalidMetadata+
                "\nObserved Mesh.Faces count: "+meshFaces+"\nUnits: "+document.ModelUnitSystem+"; absolute tolerance: "+document.ModelAbsoluteTolerance.ToString("G17",System.Globalization.CultureInfo.InvariantCulture);
            if(envelope.IsValid){var d=envelope.Max-envelope.Min;text+="\nWorld AABB X/Y/Z envelope (document units): "+d.X.ToString("G17",System.Globalization.CultureInfo.InvariantCulture)+" / "+d.Y.ToString("G17",System.Globalization.CultureInfo.InvariantCulture)+" / "+d.Z.ToString("G17",System.Globalization.CultureInfo.InvariantCulture);}
            else text+="\nWorld envelope unavailable (empty/invalid bounds).";
            text+="\nObjects without usable bounds: "+boundsUnavailable+". Any missing bounds make the envelope incomplete.\nDesign category, distinct stones/settings, attachments, active constraints, area/volume and engineering complexity score: UNKNOWN / NOT MEASURED.\nSnapshot UTC: "+DateTimeOffset.UtcNow.ToString("O");
            _metrics.Text=text;_key=key;
        }
        catch(Exception ex)when(ex is ArgumentException or InvalidOperationException){_metrics.Text="Analytics incomplete: "+ex.Message+". No complete-result claim.";}
    }
}
