using Content.Server.Atmos.Piping.EntitySystems;
using Content.Server.Destructible;
using Content.Server.Destructible.Thresholds.Behaviors;
using JetBrains.Annotations;

namespace Content.Server._Moffstation.Destructible.Thresholds.Behaviors;

[UsedImplicitly]
[DataDefinition]
public sealed partial class LeakGasBehavior : IThresholdBehavior
{
    public void Execute(EntityUid owner, DestructibleSystem system, EntityUid? cause = null)
    {
        var leaking = system.EntityManager.System<AtmosUnsafeUnanchorSystem>();
        leaking.LeakGas(owner);
    }
}
