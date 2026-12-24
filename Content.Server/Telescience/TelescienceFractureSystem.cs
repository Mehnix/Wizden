using Content.Server.Beam;
using Content.Shared.Telescience.Systems;
using Robust.Shared.Prototypes;

namespace Content.Server.Telescience;

public sealed partial class TelescienceFractureSystem : SharedTelescienceFractureSystem
{
    [Dependency] private BeamSystem _beam = default!;
    protected override void MakeBeam(EntityUid source, EntityUid target, EntProtoId proto)
    {
        _beam.TryCreateBeam(source, target, proto);
    }
}
