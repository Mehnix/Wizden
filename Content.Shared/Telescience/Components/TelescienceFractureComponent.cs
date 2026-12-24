using Robust.Shared.Prototypes;
using Robust.Shared.GameStates;

namespace Content.Shared.Telescience.Components;

/// <summary>
/// Main component for Telescience Distortions
/// Usually invisible entities that produce minor effects that could be construed as space madness. Teleport a telecharge next to them to get science.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class TelescienceFractureComponent : Component
{
    /// <summary>
    /// Maximum amount of science points that can rolled for
    /// </summary>
    [DataField]
    public int MaxScienceRoll = 30000;

    /// <summary>
    /// Minimum amount of HP (science points) that can be rolled for
    /// </summary>
    [DataField]
    public int MinScienceRoll = 15000;

    /// <summary>
    /// science points gradiant, damage = Multiplier * Gradiant/(Distance+Gradiant)
    /// blows up the anomaly if damage is more than 1
    /// </summary>
    [DataField]
    public float Gradiant = 2f;

    /// <summary>
    /// A prototype beam shot between telecharges and the fracture
    /// </summary>
    [DataField]
    public EntProtoId LinkBeamProto = "AnomalyTechBeam";

    //##################################

    /// <summary>
    /// The distortion's maximum extractable science
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public int MaxScience = 10000;

    /// <summary>
    /// The distortion's current extractable science
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public int CurrentScience = 1000;

    /// <summary>
    /// How much extra damage the next scan will deal, modified by incidents.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float DamageMult = 1f;
}
