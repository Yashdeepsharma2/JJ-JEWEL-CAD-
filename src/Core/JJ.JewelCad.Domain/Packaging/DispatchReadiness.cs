using JJ.JewelCad.Domain.Production;
using JJ.JewelCad.Domain.Quality;

namespace JJ.JewelCad.Domain.Packaging;

/// <summary>Preflight consistency checks only. Never returns dispatch authorization without an authoritative transactional service.</summary>
public static class DispatchReadiness
{
    public static IReadOnlyList<string> BlockingReasons(ProductionJob job, PackagingRecord? package,
        InspectionRecord? inspection, FinalInspectionApproval? approval, ProductionWorkflow? workflow)
    {
        if (job is null) throw new ArgumentNullException(nameof(job));
        var reasons = new List<string>();
        if (workflow is null || workflow.JobId != job.Id || !workflow.AllRecordedStagesCompleted)
            reasons.Add("Manufacturing stage completion has not been established for this job.");
        if (package is null || package.JobId != job.Id || package.BusinessId != job.BusinessId ||
            package.OrderId != job.OrderId || package.ProjectId != job.ProjectId || package.Quantity != job.Quantity)
            reasons.Add("Complete packaging for this job has not been established. Partial dispatch is not implemented.");
        if (inspection is null || inspection.JobId != job.Id || inspection.BusinessId != job.BusinessId ||
            inspection.ProjectId != job.ProjectId || inspection.OrderId != job.OrderId ||
            inspection.SnapshotId != job.Design.SnapshotId || inspection.DocumentSha256 != job.Design.DocumentSha256 ||
            inspection.Checklist.Scope != InspectionScope.PhysicalProduct || inspection.Outcome != InspectionOutcome.Passed)
            reasons.Add("A passed physical inspection of this job and saved design is required.");
        if (inspection is null || approval is null || approval.InspectionId != inspection.Id)
            reasons.Add("Final approval must reference the supplied physical inspection.");
        // Fail closed: the supplied objects cannot prove current database state or role authorization.
        reasons.Add("Dispatch unavailable: authoritative latest-QC/open-rework checks, stock-issue resolution, role authorization and atomic dispatch posting are not implemented.");
        return reasons.AsReadOnly();
    }
}

public enum ShipmentStatus
{
    DispatchPending, PackagingInProgress, ReadyForDispatch, Dispatched, InTransit,
    OutForDelivery, Delivered, DeliveryFailed, Returned, Cancelled
}

public static class ShipmentTransitionRules
{
    /// <summary>Validates event order only. Does not send shipments or authorize dispatch.</summary>
    public static bool Allows(ShipmentStatus from, ShipmentStatus to) => (from, to) switch
    {
        (ShipmentStatus.DispatchPending, ShipmentStatus.PackagingInProgress) => true,
        (ShipmentStatus.PackagingInProgress, ShipmentStatus.ReadyForDispatch) => true,
        (ShipmentStatus.ReadyForDispatch, ShipmentStatus.Dispatched) => true,
        (ShipmentStatus.Dispatched, ShipmentStatus.InTransit) => true,
        (ShipmentStatus.InTransit, ShipmentStatus.OutForDelivery) => true,
        (ShipmentStatus.OutForDelivery, ShipmentStatus.Delivered) => true,
        (ShipmentStatus.Dispatched, ShipmentStatus.DeliveryFailed) => true,
        (ShipmentStatus.InTransit, ShipmentStatus.DeliveryFailed) => true,
        (ShipmentStatus.OutForDelivery, ShipmentStatus.DeliveryFailed) => true,
        (ShipmentStatus.DeliveryFailed, ShipmentStatus.OutForDelivery) => true,
        (ShipmentStatus.DeliveryFailed, ShipmentStatus.Returned) => true,
        (ShipmentStatus.Delivered, ShipmentStatus.Returned) => true,
        (ShipmentStatus.DispatchPending, ShipmentStatus.Cancelled) => true,
        (ShipmentStatus.PackagingInProgress, ShipmentStatus.Cancelled) => true,
        (ShipmentStatus.ReadyForDispatch, ShipmentStatus.Cancelled) => true,
        _ => false
    };
}
