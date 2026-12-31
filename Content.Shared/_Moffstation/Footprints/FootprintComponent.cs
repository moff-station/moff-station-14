using System.Numerics;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;
using Robust.Shared.Timing;

namespace Content.Shared._Moffstation.Footprints;

[RegisterComponent, NetworkedComponent]
[Access(typeof(FootprintSystem))]
public sealed partial class FootprintComponent : Component
{
    [ViewVariables]
    public List<FootprintData> Prints = [];

    [DataField]
    public int MaxPrints = 24;
}

[Serializable, NetSerializable]
public readonly record struct FootprintData(Vector2 Offset, Angle Rotation, Color Color, string State, GameTick Tick);

[Serializable, NetSerializable]
public sealed class FootprintState(List<FootprintData> prints) : ComponentState
{
    public readonly List<FootprintData> Prints = prints;
}

[Serializable, NetSerializable]
public sealed class FootprintDeltaState(List<FootprintData> newPrints, int count)
    : ComponentState, IComponentDeltaState<FootprintState>
{
    public readonly List<FootprintData> NewPrints = newPrints;
    public readonly int Count = count;

    public void ApplyToFullState(FootprintState fullState)
    {
        ApplyTo(fullState.Prints);
    }

    public FootprintState CreateNewFullState(FootprintState fullState)
    {
        var state = new FootprintState([.. fullState.Prints]);
        ApplyTo(state.Prints);
        return state;
    }

    public void ApplyTo(List<FootprintData> prints)
    {
        if (NewPrints.Count > 0)
            prints.RemoveAll(print => print.Tick >= NewPrints[0].Tick);

        prints.AddRange(NewPrints);
        prints.RemoveRange(0, Math.Max(0, prints.Count - Count));
    }
}

[ByRefEvent]
public readonly record struct FootprintsChangedEvent;
