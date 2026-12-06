using System.Globalization;
using System.Security.Cryptography;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;
using Rhino;
using Rhino.Geometry;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

/// <summary>Managed-stone capture around existing gemstone, setting factory, persisted relationships and reviewed executor.</summary>
internal sealed class IntelligentSettingSession : IDisposable
{
    private readonly RhinoDoc _doc;private readonly string _revision,_designId;private readonly Guid _stoneId;private readonly GeometryBase _original;
    private readonly double _tolerance;private bool _disposed,_consumed;
    private RhinoSettingParameters? _parameters;private NativePreparedGeometry? _draft;
    internal SettingAutomationAnalysis Analysis{get;}
    internal IReadOnlyList<Brep> Preview=>_draft?.Parts??throw new DomainValidationException("Configure setting preview first.");
    private IntelligentSettingSession(RhinoDoc doc,Guid id,SettingAutomationAnalysis analysis,string design)
    {_doc=doc;_stoneId=id;Analysis=analysis;_designId=design;_revision=JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)??throw new DomainValidationException("Revision service unavailable.");_tolerance=doc.ModelAbsoluteTolerance;_original=doc.Objects.FindId(id)!.Geometry.Duplicate();}
    internal static IntelligentSettingSession Capture(RhinoDoc doc)
    {
        if(doc.ModelUnitSystem!=UnitSystem.Millimeters)throw new DomainValidationException("Explicit mm document required; no assumed scale conversion.");
        var selected=doc.Objects.GetSelectedObjects(false,false).Take(2).ToArray();if(selected.Length!=1)throw new DomainValidationException("Select exactly one actual unchanged managed gemstone.");
        var plugin=JJJewelCadPlugin.Instance??throw new DomainValidationException("Plugin unavailable.");
        if(!plugin.TryReadNativeStone(doc,selected[0],out var stone,out var error)||stone is null)throw new DomainValidationException((error??"Unsupported gemstone.")+" Imported/custom unclassified geometry has unknown local dimensions, girdle/table/pavilion; no bounding-box substitution or invented recipe.");
        if(!ManagedGemstonePose.TryRead(selected[0].Attributes,out var pose)||pose.XMm!=0||pose.YMm!=0||pose.ZMm!=0||pose.RotationZDegrees!=0)throw new DomainValidationException("Existing selected-stone setting engine requires origin-based unrotated gemstone. Transformed stones are refused, not silently repositioned.");
        var design=selected[0].Attributes.GetUserString("JJ.JewelCad.DesignId");if(!Guid.TryParse(design,out _))throw new DomainValidationException("Stable design identity missing.");
        return new(doc,selected[0].Id,SettingAutomationAnalysis.FromVerifiedRecipe(stone),design!);
    }
    internal void Check()
    {
        if(_disposed||_consumed||RhinoDoc.ActiveDoc?.RuntimeSerialNumber!=_doc.RuntimeSerialNumber||_doc.ModelUnitSystem!=UnitSystem.Millimeters||_doc.ModelAbsoluteTolerance!=_tolerance||JJJewelCadPlugin.Instance?.WorkspaceRevision(_doc)!=_revision)throw new DomainValidationException("Stale/consumed gemstone analysis; recapture.");
        var current=_doc.Objects.FindId(_stoneId);if(current is null||current.IsLocked||current.IsHidden||current.IsReference||!GeometryBase.GeometryEquals(current.Geometry,_original))throw new DomainValidationException("Source stone changed; recapture.");
    }
    internal void Configure(RhinoSettingParameters parameters)
    {
        Check();if(parameters.Validate() is string error)throw new DomainValidationException(error);
        if(parameters.Stone.GemstoneId!=Analysis.Stone.Id||parameters.Prong is null&&parameters.Bezel is null)throw new DomainValidationException("Only reviewed prong/full-bezel parameters for this exact source stone are allowed.");
        var definition=RhinoSettingGeometryEngine.ToDefinition(parameters,Guid.NewGuid().ToString("D"));
        var draft=SettingOptimizationHost.Prepare(_doc,definition);_draft?.Dispose();_draft=draft;_parameters=parameters;
        Check();
    }
    internal RhinoSettingResult Apply(bool approved,CancellationToken token)
    {
        Check();if(!approved||_parameters is null||_draft is null)throw new DomainValidationException("Configure actual preview and explicitly approve first.");
        token.ThrowIfCancellationRequested();
        if(_doc.Objects.GetObjectList(Rhino.DocObjects.ObjectType.AnyObject).Any(o=>o.Attributes.GetUserString("JJ.JewelCad.Category")=="Setting"&&o.Attributes.GetUserString("JJ.JewelCad.GemstoneId")==Analysis.Stone.Id))throw new DomainValidationException("Source already has a linked setting. Duplicate creation refused; use the persisted-setting inspection/edit workflow.");
        _consumed=true;
        var request=new RhinoSettingRequest(RhinoSettingOperationKind.CreateSetting,_doc.RuntimeSerialNumber.ToString(CultureInfo.InvariantCulture),_designId,Guid.NewGuid().ToString("D"),Guid.NewGuid().ToString("N"),Convert.ToHexString(RandomNumberGenerator.GetBytes(32)),_parameters);
        var envelope=new IpcEnvelope<RhinoToolRequest>(Guid.NewGuid().ToString("D"),Guid.NewGuid().ToString("D"),RhinoIpcOperations.SettingOperationExecute,_revision,DateTimeOffset.UtcNow.AddMinutes(1),new RhinoToolRequest(setting:request));
        return JJJewelCadPlugin.Instance!.ExecuteNativeSetting(_doc,envelope,token); // existing executor performs a separate final real-geometry review
    }
    public void Dispose(){if(_disposed)return;_disposed=true;_original.Dispose();_draft?.Dispose();}
}
