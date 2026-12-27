using Content.Shared.Trigger.Components.Triggers;
using Robust.Shared.GameStates;

namespace Content.Shared.Xenoarchaeology.Artifact.XAE.Components;

/// <summary>
/// Raises a Trigger event on XAE artifact effect
/// </summary>
[RegisterComponent, Access(typeof(TriggerOnXAESystem)), NetworkedComponent, AutoGenerateComponentState]
public sealed partial class TriggerOnXAEComponent : BaseTriggerOnXComponent;
