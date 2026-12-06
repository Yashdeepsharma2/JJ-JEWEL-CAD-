namespace JJ.JewelCad.Domain.Business;

public enum OrderStatus
{
    NewEnquiry, DesignPending, DesignInProgress, DesignApprovalPending, DesignApproved,
    QuotationSent, OrderConfirmed, ProductionPending, ProductionInProgress, QualityCheck,
    ReadyForDelivery, Delivered, Cancelled
}
public sealed record OrderTransition(OrderStatus From, OrderStatus To, DateTimeOffset At,
    string ActorId, string Comment);

/// <summary>Explicit transition graph. This validates transitions; it does not authorize users or infer customer approval.</summary>
public sealed class OrderWorkflow
{
    private readonly HashSet<(OrderStatus From, OrderStatus To)> _edges;
    public OrderWorkflow(IEnumerable<(OrderStatus From, OrderStatus To)> edges)
    {
        if (edges is null) throw new ArgumentNullException(nameof(edges));
        var values = edges.Take(257).ToArray();
        if (values.Length == 0 || values.Length > 256 || values.Any(e => e.From == e.To ||
            !Enum.IsDefined(typeof(OrderStatus), e.From) || !Enum.IsDefined(typeof(OrderStatus), e.To) ||
            e.From == OrderStatus.Delivered || e.From == OrderStatus.Cancelled))
            throw new DomainValidationException("Invalid workflow graph; terminal statuses cannot be reopened.", nameof(edges));
        _edges = new HashSet<(OrderStatus, OrderStatus)>(values);
    }
    public OrderTransition Transition(OrderStatus from, OrderStatus to, DateTimeOffset at, string actorId, string comment)
    {
        if (!_edges.Contains((from, to)) || at == default)
            throw new DomainValidationException("Order transition is not allowed.", nameof(to));
        return new OrderTransition(from, to, at.ToUniversalTime(),
            Guard.Required(actorId, nameof(actorId), 200), Guard.Required(comment, nameof(comment), 2000));
    }
    public static OrderWorkflow Standard()
    {
        var steps = new[] { OrderStatus.NewEnquiry, OrderStatus.DesignPending, OrderStatus.DesignInProgress,
            OrderStatus.DesignApprovalPending, OrderStatus.DesignApproved, OrderStatus.QuotationSent,
            OrderStatus.OrderConfirmed, OrderStatus.ProductionPending, OrderStatus.ProductionInProgress,
            OrderStatus.QualityCheck, OrderStatus.ReadyForDelivery, OrderStatus.Delivered };
        return new OrderWorkflow(steps.Take(steps.Length - 1).Select((s, i) => (s, steps[i + 1]))
            .Concat(steps.Where(s => s != OrderStatus.Delivered).Select(s => (s, OrderStatus.Cancelled))));
    }
}
