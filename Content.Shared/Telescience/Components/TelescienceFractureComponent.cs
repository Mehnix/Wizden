using Content.Shared.EntityTable;
using Robust.Shared.Prototypes;
using Robust.Shared.GameStates;
using Content.Shared.Destructible.Thresholds;

namespace Content.Shared.Telescience.Components;

/// <summary>
/// Main component for Telescience Reality Fractures
/// Usually invisible entities that produce minor effects that could be construed as space madness. Teleport a telecharge next to them to get science.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class TelescienceFractureComponent : Component
{
    /// <summary>
    /// Min/Max amount of HP (science points) that can rolled for
    /// </summary>
    [DataField]
    public MinMax ScienceAmount = new(3, 5);

    /// <summary>
    /// Min/Max amount of HP (science points) that can rolled for
    /// </summary>
    [DataField]
    public MinMax EffectAmount = new(3, 5);

    /// <summary>
    /// science points gradiant, damage = Multiplier * Gradiant/(Distance+Gradiant)
    /// blows up the anomaly if damage is more than 1
    /// </summary>
    [DataField]
    public float Gradiant = 2f;

    /// <summary>
    /// A prototype beam shot between telecharges and the reality fracture when in scan range
    /// </summary>
    [DataField]
    public EntProtoId LinkBeamProto = "AnomalyTechBeam";

    //##################################

    /// <summary>
    /// The fracture's maximum extractable science
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public int MaxScience = 10000;

    /// <summary>
    /// The fracture's current extractable science
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public int CurrentScience = 10000;

    /// <summary>
    /// The fracture's Severity.
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public float AverageSeverity = 0;

    /// <summary>
    /// Bonus Severity from a Telecharge Scan
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public float BonusSeverity = 0;

    /// <summary>
    /// Storage DataField for Anomalous Effect Entities (and their Threat Levels for logging)
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public Dictionary<EntityUid, ThreatLevel> AnomEnts = new();
}
