using Content.Shared.Administration.Logs;
using Content.Shared.Anomaly;
using Content.Shared.Anomaly.Components;
using Content.Shared.Database;
using Content.Shared.Telescience.Components;
using Content.Shared.Telescience.Events;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Shared.Telescience.Systems;

public abstract partial class SharedTelescienceFractureSystem : EntitySystem
{
    [Dependency] private ISharedAdminLogManager _adminLogger = default!;
    [Dependency] protected IRobustRandom Random = default!;
    [Dependency] private AnomalySystem _anomaly = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TelescienceFractureComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<TelescienceFractureComponent, TelechargeScanEvent>(OnScanned);
        SubscribeLocalEvent<TelescienceFractureComponent, TeleframeUserIncidentEvent>(OnScanIncident);
    }

    private void OnStartup(Entity<TelescienceFractureComponent> ent, ref ComponentStartup args)
    {
        ent.Comp.MaxScience = Random.Next(ent.Comp.MinScienceRoll, ent.Comp.MaxScienceRoll);
        ent.Comp.CurrentScience = ent.Comp.MaxScience;
        Dirty(ent);
    }

    /// <summary>
    /// Scan the Reality Fracture, increasing its severity and recovering science
    /// </summary>
    /// <param name="ent"></param>
    /// <param name="args"></param>
    private void OnScanned(Entity<TelescienceFractureComponent> ent, ref TelechargeScanEvent args)
    {
        var damage = DoScanDamage(ent, args.Distance, ent.Comp.DamageMult);
        ent.Comp.DamageMult = 1;
        if (HasComp<TelechargeComponent>(args.Telecharge))
        {
            var scienceDamage = (damage * ent.Comp.MaxScience);
            ent.Comp.CurrentScience -= (int)scienceDamage;
            if (args.IncidentMult > 0) //high incident multipler, more science! (and more danger!)
                scienceDamage *= args.IncidentMult;

            var status = (float)(ent.Comp.CurrentScience / ent.Comp.MaxScience); //can be negative
            var scienceEv = new TelechargeAddScienceEvent((int)scienceDamage, status);

            RaiseLocalEvent(args.Telecharge, ref scienceEv); //send a science event back to the telecharge
        }
        MakeBeam(ent, args.Telecharge, ent.Comp.LinkBeamProto);
        Dirty(ent);
    }

    protected virtual void MakeBeam(EntityUid source, EntityUid target, EntProtoId proto)
    {

    }

    /// <summary>
    /// Amplify the next scan event
    /// </summary>
    private void OnScanIncident(Entity<TelescienceFractureComponent> ent, ref TeleframeUserIncidentEvent args)
    {
        ent.Comp.DamageMult = 1 + args.Severity;
        Dirty(ent);
    }

    /// <summary>
    /// Deal damage, increase severity and pulse if not going supercritical
    /// </summary>
    /// <param name="ent">The Fracture</param>
    /// <param name="distance">Distance from the fracture</param>
    /// <param name="multiplier">Incident Multiplier</param>
    /// <returns></returns>
    private float DoScanDamage(Entity<TelescienceFractureComponent> ent, float distance, float multiplier)
    {
        var damage = multiplier * ent.Comp.Gradiant / (ent.Comp.Gradiant + distance);
        if (TryComp<AnomalyComponent>(ent, out var anomComp))
        {
            _adminLogger.Add(LogType.Anomaly, $"Dealt {damage} severity damage to {ToPrettyString(ent.Owner)}");
            _anomaly.ChangeAnomalySeverity(ent.Owner, damage, anomComp); //update severity from scanning, will blow up if over 1.
        }
        return damage;
    }

}

