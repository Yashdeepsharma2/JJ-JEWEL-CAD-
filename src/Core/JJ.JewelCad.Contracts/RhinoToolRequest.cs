namespace JJ.JewelCad.Contracts;

/// <summary>A closed typed payload union. The envelope operation must match exactly one member.</summary>
public sealed class RhinoToolRequest
{
    public RhinoToolRequest(
        RhinoDocumentRequest? document = null,
        RhinoGeometryRequest? geometry = null,
        RhinoObjectQueryRequest? objectQuery = null,
        RhinoSelectionRequest? selection = null,
        RhinoChangeFeedRequest? changes = null,
        RhinoJewelleryRequest? jewellery = null,
        RhinoRingDesignRequest? ringDesign = null,
        RhinoGemstoneRequest? gemstone = null,
        RhinoSettingRequest? setting = null,
        RhinoOrnamentRequest? ornament = null,
        RhinoWristwearRequest? wristwear = null,
        RhinoSurfaceRequest? surface = null,
        RhinoComponentRequest? component = null,
        RhinoTextRequest? text = null,
        RhinoValidationRequest? validation = null,
        RhinoMeasurementRequest? measurement = null,
        RhinoViewRequest? view = null,
        RhinoMaterialRequest? material = null,
        RhinoAnimationRequest? animation = null,
        RhinoRenderRequest? render = null,
        RhinoExportRequest? export = null)
    {
        Document = document;
        Geometry = geometry;
        ObjectQuery = objectQuery;
        Selection = selection;
        Changes = changes;
        Jewellery = jewellery;
        RingDesign = ringDesign;
        Gemstone = gemstone;
        Setting = setting;
        Ornament = ornament;
        Wristwear = wristwear;
        Surface = surface;
        Component = component;
        Text = text;
        Validation = validation;
        Measurement = measurement;
        View = view;
        Material = material;
        Animation = animation;
        Render = render;
        Export = export;
    }

    public RhinoDocumentRequest? Document { get; }
    public RhinoGeometryRequest? Geometry { get; }
    public RhinoObjectQueryRequest? ObjectQuery { get; }
    public RhinoSelectionRequest? Selection { get; }
    public RhinoChangeFeedRequest? Changes { get; }
    public RhinoJewelleryRequest? Jewellery { get; }
    public RhinoRingDesignRequest? RingDesign { get; }
    public RhinoGemstoneRequest? Gemstone { get; }
    public RhinoSettingRequest? Setting { get; }
    public RhinoOrnamentRequest? Ornament { get; }
    public RhinoWristwearRequest? Wristwear { get; }
    public RhinoSurfaceRequest? Surface { get; }
    public RhinoComponentRequest? Component { get; }
    public RhinoTextRequest? Text { get; }

    /// <summary>A manufacturing-validation request: what to inspect and which profile to apply.</summary>
    public RhinoValidationRequest? Validation { get; }

    /// <summary>A measurement request: what geometry to measure and which measurement to take.</summary>
    public RhinoMeasurementRequest? Measurement { get; }

    /// <summary>A view request: which geometry to project, from which direction, onto what sheet area.</summary>
    public RhinoViewRequest? View { get; }

    /// <summary>A material request: which appearance to apply, to which objects, or what the document currently holds.</summary>
    public RhinoMaterialRequest? Material { get; }

    /// <summary>An animation operation: pose, reset or capture frames.</summary>
    public RhinoAnimationRequest? Animation { get; }

    /// <summary>A rendering operation: apply a studio scene and capture the viewport.</summary>
    public RhinoRenderRequest? Render { get; }
    public RhinoExportRequest? Export { get; }

    public static RhinoToolRequest ForDocumentSnapshot(string? documentId = null) => new(document: new RhinoDocumentRequest(documentId));
    public static RhinoToolRequest ForDocumentList() => new(document: new RhinoDocumentRequest());
    public static RhinoToolRequest ForGeometry(RhinoGeometryRequest geometry) => new(geometry: geometry ?? throw new ArgumentNullException(nameof(geometry)));
    public static RhinoToolRequest ForJewellery(RhinoJewelleryRequest jewellery) =>
        new(jewellery: jewellery ?? throw new ArgumentNullException(nameof(jewellery)));
    public static RhinoToolRequest ForRingDesign(RhinoRingDesignRequest ringDesign) =>
        new(ringDesign: ringDesign ?? throw new ArgumentNullException(nameof(ringDesign)));
    public static RhinoToolRequest ForGemstone(RhinoGemstoneRequest gemstone) =>
        new(gemstone: gemstone ?? throw new ArgumentNullException(nameof(gemstone)));
    public static RhinoToolRequest ForText(RhinoTextRequest text) =>
        new(text: text ?? throw new ArgumentNullException(nameof(text)));

    public static RhinoToolRequest ForSetting(RhinoSettingRequest setting) =>
        new(setting: setting ?? throw new ArgumentNullException(nameof(setting)));
    public static RhinoToolRequest ForOrnament(RhinoOrnamentRequest ornament) =>
        new(ornament: ornament ?? throw new ArgumentNullException(nameof(ornament)));
    public static RhinoToolRequest ForWristwear(RhinoWristwearRequest wristwear) =>
        new(wristwear: wristwear ?? throw new ArgumentNullException(nameof(wristwear)));
    public static RhinoToolRequest ForComponent(RhinoComponentRequest component) =>
        new(component: component ?? throw new ArgumentNullException(nameof(component)));

    public static RhinoToolRequest ForSurface(RhinoSurfaceRequest surface) =>
        new(surface: surface ?? throw new ArgumentNullException(nameof(surface)));
    public static RhinoToolRequest ForValidation(RhinoValidationRequest validation) =>
        new(validation: validation ?? throw new ArgumentNullException(nameof(validation)));
    public static RhinoToolRequest ForMeasurement(RhinoMeasurementRequest measurement) =>
        new(measurement: measurement ?? throw new ArgumentNullException(nameof(measurement)));

    public static RhinoToolRequest ForView(RhinoViewRequest view) =>
        new(view: view ?? throw new ArgumentNullException(nameof(view)));

    public static RhinoToolRequest ForAnimation(RhinoAnimationRequest animation) =>
        new(animation: animation);

    public static RhinoToolRequest ForExport(RhinoExportRequest export) =>
        new(export: export);

    public static RhinoToolRequest ForRender(RhinoRenderRequest render) =>
        new(render: render);

    public static RhinoToolRequest ForMaterial(RhinoMaterialRequest material) =>
        new(material: material ?? throw new ArgumentNullException(nameof(material)));

    public static RhinoToolRequest ForObjectList(string documentId, int offset = 0, int limit = 100) =>
        new(objectQuery: new RhinoObjectQueryRequest(documentId, offset, limit));
    public static RhinoToolRequest ForObjectInspect(string documentId, string objectId) =>
        new(objectQuery: new RhinoObjectQueryRequest(documentId, objectId: objectId));
    public static RhinoToolRequest ForSelection(string documentId, RhinoSelectionMode mode, string[]? objectIds = null) =>
        new(selection: new RhinoSelectionRequest(documentId, mode, objectIds));
    public static RhinoToolRequest ForChanges(string documentId, long afterSequence, int limit = 100) =>
        new(changes: new RhinoChangeFeedRequest(documentId, afterSequence, limit));

    /// <summary>Validates the discriminator/payload union and cheap resource bounds before Rhino dispatch.</summary>
    public ServiceError? ValidateForOperation(string operation)
    {
        var payloadCount = (Document is null ? 0 : 1) + (Geometry is null ? 0 : 1) +
                           (ObjectQuery is null ? 0 : 1) + (Selection is null ? 0 : 1) +
                           (Changes is null ? 0 : 1) + (Jewellery is null ? 0 : 1) + (RingDesign is null ? 0 : 1) +
                           (Gemstone is null ? 0 : 1) + (Setting is null ? 0 : 1) + (Ornament is null ? 0 : 1) +
                           (Wristwear is null ? 0 : 1) + (Surface is null ? 0 : 1) +
                           (Component is null ? 0 : 1) + (Text is null ? 0 : 1) + (Validation is null ? 0 : 1) +
                           (Measurement is null ? 0 : 1) + (View is null ? 0 : 1) + (Material is null ? 0 : 1) +
                           (Animation is null ? 0 : 1) + (Render is null ? 0 : 1) + (Export is null ? 0 : 1);
        if (payloadCount != 1) return new ServiceError("ipc.payload.shape", "Exactly one typed payload variant is required.");

        switch (operation)
        {
            case RhinoIpcOperations.DocumentSnapshotGet:
                if (Document is null || Geometry is not null || ObjectQuery is not null || Selection is not null || Changes is not null || Jewellery is not null || Gemstone is not null || Setting is not null || Ornament is not null || Wristwear is not null || Surface is not null || Component is not null || Text is not null || Validation is not null || Measurement is not null || View is not null || Material is not null || Animation is not null || Render is not null || Export is not null)
                    return WrongPayload();
                return ValidateOptionalDocumentId(Document.DocumentId);

            case RhinoIpcOperations.DocumentList:
                if (Document is null || Geometry is not null || ObjectQuery is not null || Selection is not null || Changes is not null || Jewellery is not null || Gemstone is not null || Setting is not null || Ornament is not null || Wristwear is not null || Surface is not null || Component is not null || Text is not null || Validation is not null || Measurement is not null || View is not null || Material is not null || Animation is not null || Render is not null || Export is not null)
                    return WrongPayload();
                return Document.DocumentId is null ? null : new ServiceError("ipc.payload.invalid", "A document list request cannot target one document.");

            case RhinoIpcOperations.GeometryOperationExecute:
                if (Geometry is null || Document is not null || ObjectQuery is not null || Selection is not null || Changes is not null || Jewellery is not null || Gemstone is not null || Setting is not null || Ornament is not null || Wristwear is not null || Surface is not null || Component is not null || Text is not null || Validation is not null || Measurement is not null || View is not null || Material is not null || Animation is not null || Render is not null || Export is not null)
                    return WrongPayload();
                return ValidateGeometry(Geometry);

            case RhinoIpcOperations.JewelleryOperationExecute:
                if (Jewellery is null || Document is not null || Geometry is not null || ObjectQuery is not null || Selection is not null ||
                    Changes is not null || RingDesign is not null || Gemstone is not null || Setting is not null || Ornament is not null || Wristwear is not null || Surface is not null || Component is not null || Text is not null || Validation is not null || Measurement is not null || View is not null || Material is not null || Animation is not null || Render is not null || Export is not null)
                    return WrongPayload();
                var jewelleryError = Jewellery.Validate();
                return jewelleryError is null ? null : new ServiceError("jewellery.request.invalid", jewelleryError);

            case RhinoIpcOperations.RingDesignOperationExecute:
                if (RingDesign is null || Document is not null || Geometry is not null || ObjectQuery is not null || Selection is not null ||
                    Changes is not null || Jewellery is not null || Gemstone is not null || Setting is not null || Ornament is not null || Wristwear is not null || Surface is not null || Component is not null || Text is not null || Validation is not null || Measurement is not null || View is not null || Material is not null || Animation is not null || Render is not null || Export is not null)
                    return WrongPayload();
                var ringDesignError = RingDesign.Validate();
                return ringDesignError is null ? null : new ServiceError("ring.design.request.invalid", ringDesignError);

            case RhinoIpcOperations.GemstoneOperationExecute:
                if (Gemstone is null || Document is not null || Geometry is not null || ObjectQuery is not null || Selection is not null ||
                    Changes is not null || Jewellery is not null || RingDesign is not null || Setting is not null || Ornament is not null || Wristwear is not null || Surface is not null || Component is not null || Text is not null || Validation is not null || Measurement is not null || View is not null || Material is not null || Animation is not null || Render is not null || Export is not null)
                    return WrongPayload();
                var gemstoneError = Gemstone.Validate();
                return gemstoneError is null ? null : new ServiceError("gemstone.request.invalid", gemstoneError);

            case RhinoIpcOperations.SettingOperationExecute:
                if (Setting is null || Document is not null || Geometry is not null || ObjectQuery is not null || Selection is not null ||
                    Changes is not null || Jewellery is not null || RingDesign is not null || Gemstone is not null || Ornament is not null || Wristwear is not null || Surface is not null || Component is not null || Text is not null || Validation is not null || Measurement is not null || View is not null || Material is not null || Animation is not null || Render is not null || Export is not null)
                    return WrongPayload();
                var settingError = Setting.Validate();
                return settingError is null ? null : new ServiceError("setting.request.invalid", settingError);

            case RhinoIpcOperations.OrnamentOperationExecute:
                if (Ornament is null || Document is not null || Geometry is not null || ObjectQuery is not null || Selection is not null ||
                    Changes is not null || Jewellery is not null || RingDesign is not null || Gemstone is not null || Setting is not null ||
                    Surface is not null || Component is not null || Wristwear is not null || Text is not null || Validation is not null || Measurement is not null || View is not null || Material is not null || Animation is not null || Render is not null || Export is not null)
                    return WrongPayload();
                var ornamentError = Ornament.Validate();
                return ornamentError is null ? null : new ServiceError("ornament.request.invalid", ornamentError);

            case RhinoIpcOperations.WristwearOperationExecute:
                if (Wristwear is null || Document is not null || Geometry is not null || ObjectQuery is not null || Selection is not null ||
                    Changes is not null || Jewellery is not null || RingDesign is not null || Gemstone is not null || Setting is not null ||
                    Ornament is not null || Surface is not null || Component is not null || Text is not null || Validation is not null || Measurement is not null || View is not null || Material is not null || Animation is not null || Render is not null || Export is not null)
                    return WrongPayload();
                var wristwearError = Wristwear.Validate();
                return wristwearError is null ? null : new ServiceError("wristwear.request.invalid", wristwearError);

            case RhinoIpcOperations.ObjectsList:
                if (ObjectQuery is null || Document is not null || Geometry is not null || Selection is not null || Changes is not null || Jewellery is not null || Gemstone is not null || Setting is not null || Ornament is not null || Wristwear is not null || Surface is not null || Component is not null || Text is not null || Validation is not null || Measurement is not null || View is not null || Material is not null || Animation is not null || Render is not null || Export is not null)
                    return WrongPayload();
                if (!IsBounded(ObjectQuery.DocumentId, 200) || ObjectQuery.Offset is < 0 or > 100_000 || ObjectQuery.Limit is < 1 or > 200 || ObjectQuery.ObjectId is not null)
                    return new ServiceError("ipc.payload.invalid", "Object list query is outside supported bounds.");
                return null;

            case RhinoIpcOperations.ObjectInspect:
                if (ObjectQuery is null || Document is not null || Geometry is not null || Selection is not null || Changes is not null || Jewellery is not null || Gemstone is not null || Setting is not null || Ornament is not null || Wristwear is not null || Surface is not null || Component is not null || Text is not null || Validation is not null || Measurement is not null || View is not null || Material is not null || Animation is not null || Render is not null || Export is not null)
                    return WrongPayload();
                if (!IsBounded(ObjectQuery.DocumentId, 200) || !Guid.TryParse(ObjectQuery.ObjectId, out _) || ObjectQuery.Offset != 0 || ObjectQuery.Limit != 100)
                    return new ServiceError("ipc.payload.invalid", "Object inspection query is invalid.");
                return null;

            case RhinoIpcOperations.SelectionGet:
                if (Selection is null || Document is not null || Geometry is not null || ObjectQuery is not null || Changes is not null || Jewellery is not null || Gemstone is not null || Setting is not null || Ornament is not null || Wristwear is not null || Surface is not null || Component is not null || Text is not null || Validation is not null || Measurement is not null || View is not null || Material is not null || Animation is not null || Render is not null || Export is not null)
                    return WrongPayload();
                if (!IsBounded(Selection.DocumentId, 200) || Selection.Mode != RhinoSelectionMode.Get || Selection.ObjectIds.Length != 0)
                    return new ServiceError("ipc.payload.invalid", "Selection query is invalid.");
                return null;

            case RhinoIpcOperations.SelectionSet:
                if (Selection is null || Document is not null || Geometry is not null || ObjectQuery is not null || Changes is not null || Jewellery is not null || Gemstone is not null || Setting is not null || Ornament is not null || Wristwear is not null || Surface is not null || Component is not null || Text is not null || Validation is not null || Measurement is not null || View is not null || Material is not null || Animation is not null || Render is not null || Export is not null)
                    return WrongPayload();
                if (!IsBounded(Selection.DocumentId, 200) || !Enum.IsDefined(typeof(RhinoSelectionMode), Selection.Mode) || Selection.Mode == RhinoSelectionMode.Get || Selection.ObjectIds.Length > 500)
                    return new ServiceError("ipc.payload.invalid", "Selection update is outside supported bounds.");
                if (Selection.Mode == RhinoSelectionMode.Clear && Selection.ObjectIds.Length != 0)
                    return new ServiceError("ipc.payload.invalid", "Clear selection must not include object IDs.");
                if (Selection.Mode != RhinoSelectionMode.Clear && (Selection.ObjectIds.Length == 0 || Selection.ObjectIds.Any(id => !Guid.TryParse(id, out _))))
                    return new ServiceError("ipc.payload.invalid", "Selection update requires one to 500 valid object IDs.");
                if (Selection.ObjectIds.Distinct(StringComparer.OrdinalIgnoreCase).Count() != Selection.ObjectIds.Length)
                    return new ServiceError("ipc.payload.invalid", "Selection update cannot repeat object IDs.");
                return null;

            case RhinoIpcOperations.DocumentChangesGet:
                if (Changes is null || Document is not null || Geometry is not null || ObjectQuery is not null || Selection is not null || Jewellery is not null || Gemstone is not null || Setting is not null || Ornament is not null || Wristwear is not null || Surface is not null || Component is not null || Text is not null || Validation is not null || Measurement is not null || View is not null || Material is not null || Animation is not null || Render is not null || Export is not null)
                    return WrongPayload();
                if (!IsBounded(Changes.DocumentId, 200) || Changes.AfterSequence < 0 || Changes.Limit is < 1 or > 200)
                    return new ServiceError("ipc.payload.invalid", "Change-feed query is outside supported bounds.");
                return null;

            case RhinoIpcOperations.SurfaceOperationExecute:
                if (Surface is null || Document is not null || Geometry is not null || ObjectQuery is not null ||
                    Selection is not null || Changes is not null || Jewellery is not null || RingDesign is not null ||
                    Gemstone is not null || Setting is not null || Ornament is not null || Wristwear is not null ||
                    Component is not null || Text is not null || Validation is not null || Measurement is not null || View is not null || Material is not null || Animation is not null || Render is not null || Export is not null)
                    return WrongPayload();
                var surfaceError = Surface.Validate();
                return surfaceError is null ? null : new ServiceError("surface.request.invalid", surfaceError);

            case RhinoIpcOperations.ComponentOperationExecute:
                if (Component is null || Document is not null || Geometry is not null || ObjectQuery is not null ||
                    Selection is not null || Changes is not null || Jewellery is not null || RingDesign is not null ||
                    Gemstone is not null || Setting is not null || Ornament is not null || Wristwear is not null ||
                    Surface is not null || Text is not null || Validation is not null || Measurement is not null || View is not null || Material is not null || Animation is not null || Render is not null || Export is not null)
                    return WrongPayload();
                var componentError = Component.Validate();
                return componentError is null
                    ? null
                    : new ServiceError("component.request.invalid", componentError);

            case RhinoIpcOperations.TextOperationExecute:
                if (Text is null || Document is not null || Geometry is not null || ObjectQuery is not null ||
                    Selection is not null || Changes is not null || Jewellery is not null || RingDesign is not null ||
                    Gemstone is not null || Setting is not null || Ornament is not null || Wristwear is not null ||
                    Surface is not null || Component is not null || Validation is not null || Measurement is not null || View is not null || Material is not null || Animation is not null || Render is not null || Export is not null)
                    return WrongPayload();
                var textError = Text.Validate();
                return textError is null ? null : new ServiceError("text.request.invalid", textError);

            case RhinoIpcOperations.ValidationOperationExecute:
                if (Validation is null || Document is not null || Geometry is not null || ObjectQuery is not null ||
                    Selection is not null || Changes is not null || Jewellery is not null || RingDesign is not null ||
                    Gemstone is not null || Setting is not null || Ornament is not null || Wristwear is not null ||
                    Surface is not null || Component is not null || Text is not null || Measurement is not null || View is not null || Material is not null || Animation is not null || Render is not null || Export is not null)
                    return WrongPayload();

                // A validation request is a read, and RhinoValidationRequest has no approval field by construction. An
                // empty selection is legitimate -- the user may simply have nothing selected -- and the host answers with
                // a result saying so rather than an error, so it is not rejected here.
                if (!Enum.IsDefined(typeof(RhinoValidationOperationKind), Validation.Operation) ||
                    !Enum.IsDefined(typeof(RhinoValidationScope), Validation.Scope))
                    return new ServiceError("validation.request.invalid", "The validation operation or scope is unsupported.");

                if (Validation.TargetObjectIds.Count > RhinoValidationRequest.MaximumTargets)
                    return new ServiceError(
                        "validation.request.invalid",
                        $"At most {RhinoValidationRequest.MaximumTargets} targets may be validated in one request.");

                foreach (var target in Validation.TargetObjectIds)
                {
                    if (!Guid.TryParse(target, out _))
                        return new ServiceError(
                            "validation.request.invalid", "Every validation target must be a Rhino object id.");
                }

                if (Validation.TargetObjectIds.Distinct(StringComparer.OrdinalIgnoreCase).Count() !=
                    Validation.TargetObjectIds.Count)
                    return new ServiceError(
                        "validation.request.invalid", "A validation request cannot repeat a target object id.");

                return null;

            case RhinoIpcOperations.MeasurementOperationExecute:
                if (Measurement is null || Document is not null || Geometry is not null || ObjectQuery is not null ||
                    Selection is not null || Changes is not null || Jewellery is not null || RingDesign is not null ||
                    Gemstone is not null || Setting is not null || Ornament is not null || Wristwear is not null ||
                    Surface is not null || Component is not null || Text is not null || Validation is not null)
                    return WrongPayload();

                // A measurement request is a read: it has no approval field by construction, because measuring geometry
                // changes nothing. The request validates its own shape, and the host refuses an empty selection rather
                // than answering with an empty result that would read as "nothing to measure" when nothing was selected
                // either.
                return Measurement.Validate();

            case RhinoIpcOperations.ViewOperationExecute:
                if (View is null || Document is not null || Geometry is not null || ObjectQuery is not null ||
                    Selection is not null || Changes is not null || Jewellery is not null || RingDesign is not null ||
                    Gemstone is not null || Setting is not null || Ornament is not null || Wristwear is not null ||
                    Surface is not null || Component is not null || Text is not null || Validation is not null ||
                    Measurement is not null)
                    return WrongPayload();

                return View.Validate();

            case RhinoIpcOperations.MaterialOperationExecute:
                if (Material is null || Document is not null || Geometry is not null || ObjectQuery is not null ||
                    Selection is not null || Changes is not null || Jewellery is not null || RingDesign is not null ||
                    Gemstone is not null || Setting is not null || Ornament is not null || Wristwear is not null ||
                    Surface is not null || Component is not null || Text is not null || Validation is not null ||
                    Measurement is not null || View is not null)
                    return WrongPayload();

                return Material.Validate();

            case RhinoIpcOperations.AnimationOperationExecute:
                if (Animation is null || Document is not null || Geometry is not null || ObjectQuery is not null ||
                    Selection is not null || Changes is not null || Jewellery is not null || RingDesign is not null ||
                    Gemstone is not null || Setting is not null || Ornament is not null || Wristwear is not null ||
                    Surface is not null || Component is not null || Text is not null || Validation is not null ||
                    Measurement is not null || View is not null || Material is not null)
                    return WrongPayload();

                // An animation request validates itself on construction; this confirms the payload is well-formed for the wire.
                return Animation is { } animation && animation.RequiresDocument && (animation.DocumentId is null || string.IsNullOrWhiteSpace(animation.DocumentId))
                    ? new ServiceError("ipc.animation.document", "An animation operation needs a document id.")
                    : (ServiceError?)null;

            case RhinoIpcOperations.RenderOperationExecute:
                if (Render is null || Document is not null || Geometry is not null || ObjectQuery is not null ||
                    Selection is not null || Changes is not null || Jewellery is not null || RingDesign is not null ||
                    Gemstone is not null || Setting is not null || Ornament is not null || Wristwear is not null ||
                    Surface is not null || Component is not null || Text is not null || Validation is not null ||
                    Measurement is not null || View is not null || Material is not null || Animation is not null)
                    return WrongPayload();

                return Render is { } render && render.RequiresDocument && (render.DocumentId is null || string.IsNullOrWhiteSpace(render.DocumentId))
                    ? new ServiceError("ipc.render.document", "A rendering operation needs a document id.")
                    : (ServiceError?)null;

            default:
                return new ServiceError("ipc.operation.unsupported", "The requested Rhino operation is not allow-listed.");
        }
    }

    private static ServiceError? ValidateGeometry(RhinoGeometryRequest request)
    {
        if (!IsBounded(request.DocumentId, 200) || !IsApprovalId(request.ApprovalId) || !Enum.IsDefined(typeof(RhinoGeometryKind), request.GeometryKind))
            return new ServiceError("ipc.payload.invalid", "Geometry request identity or kind is invalid.");
        if (!IsCoordinate(request.X) || !IsCoordinate(request.Y) || !IsCoordinate(request.Z))
            return new ServiceError("geometry.coordinate.invalid", "Geometry coordinates are outside the supported range.");
        if (request.GeometryKind == RhinoGeometryKind.Sphere && (!IsFinite(request.Radius) || request.Radius <= 0 || request.Radius > 1_000_000))
            return new ServiceError("geometry.radius.invalid", "Sphere radius is outside the supported range.");
        if (request.GeometryKind == RhinoGeometryKind.Line &&
            (!IsCoordinate(request.EndX) || !IsCoordinate(request.EndY) || !IsCoordinate(request.EndZ)))
            return new ServiceError("geometry.coordinate.invalid", "Line endpoint coordinates are outside the supported range.");
        if (request.GeometryKind == RhinoGeometryKind.Point && (request.Radius != 0 || request.EndX != 0 || request.EndY != 0 || request.EndZ != 0))
            return new ServiceError("ipc.payload.invalid", "Point requests contain unexpected geometry parameters.");
        if (request.GeometryKind == RhinoGeometryKind.Sphere && (request.EndX != 0 || request.EndY != 0 || request.EndZ != 0))
            return new ServiceError("ipc.payload.invalid", "Sphere requests contain unexpected endpoint parameters.");
        if (request.GeometryKind == RhinoGeometryKind.Line && request.Radius != 0)
            return new ServiceError("ipc.payload.invalid", "Line requests contain an unexpected radius.");
        return null;
    }

    private static ServiceError? ValidateOptionalDocumentId(string? documentId) =>
        documentId is null || IsBounded(documentId, 200)
            ? null
            : new ServiceError("ipc.payload.invalid", "Document identifier is invalid.");

    private static ServiceError WrongPayload() =>
        new("ipc.payload.shape", "The typed payload does not match the requested operation.");

    private static bool IsApprovalId(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
    private static bool IsCoordinate(double value) => IsFinite(value) && Math.Abs(value) <= 1_000_000;
    private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    private static bool IsBounded(string? value, int maximumLength) =>
        !(value is null || string.IsNullOrWhiteSpace(value)) && value.Length <= maximumLength && !value.Any(char.IsControl);
}
