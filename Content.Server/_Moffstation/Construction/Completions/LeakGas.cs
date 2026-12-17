using Content.Server.Atmos.Piping.EntitySystems;
using Content.Shared.Construction;
using JetBrains.Annotations;

namespace Content.Server._Moffstation.Construction.Completions;

[UsedImplicitly]
[DataDefinition]
public sealed partial class LeakGas : IGraphAction
{
    public void PerformAction(EntityUid uid, EntityUid? userUid, IEntityManager entityManager)
    {
        var leaking = entityManager.System<AtmosUnsafeUnanchorSystem>();
        leaking.LeakGas(uid);
    }
}
