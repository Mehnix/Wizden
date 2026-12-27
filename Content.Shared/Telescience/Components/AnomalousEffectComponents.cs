using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.Telescience;

/// <summary>
/// The Component for tracking entities created for general anomalous effects of a Reality Fracture and Teleportation incidents
/// This entity will Consist of the series of Entity Effects that will be applied, as well as the "Threat" score of the item determining how dangerous is. Higher is worse.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class AnomalousEffectComponent : Component
{
    /// <summary>
    /// When converting from anomalous effect to artifact shard effect, replace with this entity instead of using the current one.
    /// </summary>
    [DataField]
    public EntProtoId? RelacementEffect;
}
