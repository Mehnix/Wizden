using Content.Shared.Trigger.Systems;
using Content.Shared.Xenoarchaeology.Artifact.XAE.Components;

namespace Content.Shared.Xenoarchaeology.Artifact.XAE;

/// <summary>
/// System for xeno artifact effect that raises the trigger event
/// </summary>
public sealed partial class TriggerOnXAESystem : BaseXAESystem<TriggerOnXAEComponent>
{
    [Dependency] private TriggerSystem _trigger = default!;
    protected override void OnActivated(Entity<TriggerOnXAEComponent> ent, ref XenoArtifactNodeActivatedEvent args)
    {
        _trigger.Trigger(ent, args.User, ent.Comp.KeyOut);
    }
}
