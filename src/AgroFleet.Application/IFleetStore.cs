using AgroFleet.Contracts;
using AgroFleet.Domain;

namespace AgroFleet.Application;

public interface IFleetStore
{
    Task Initialize(Fleet? demo, CancellationToken ct = default);
    Task<Fleet> Read(CancellationToken ct = default);
    Task<Receipt> Apply(Operation command, string actor, bool queue, CancellationToken ct = default);
    Task<IReadOnlyList<Operation>> Pending(CancellationToken ct = default);
    Task Acknowledge(Guid id, CancellationToken ct = default);
    Task ReplaceWith(Fleet state, bool discardPending = false, CancellationToken ct = default);
}
