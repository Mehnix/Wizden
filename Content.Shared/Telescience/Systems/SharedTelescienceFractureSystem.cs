using Content.Shared.Administration.Logs;
using Content.Shared.Anomaly;
using Content.Shared.Anomaly.Components;
using Content.Shared.Database;
using Content.Shared.Telescience.Components;
using Content.Shared.Telescience.Events;
using Content.Shared.Random.Helpers;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared.Telescience.Systems;

public abstract partial class SharedTelescienceFractureSystem : EntitySystem
{
    [Dependency] private ISharedAdminLogManager _adminLogger = default!;
    [Dependency] private AnomalySystem _anomaly = default!;
    [Dependency] private SharedAnomalousEffectSystem _effect = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] protected IRobustRandom Random = default!;

    public override void Initialize()
    {
        base.Initialize();
    }

    [SubscribeLocalEvent]
    private void OnStartup(Entity<TelescienceFractureComponent> ent, ref ComponentStartup args)
    {
        ent.Comp.MaxScience = ent.Comp.ScienceAmount.Next(Random);
        ent.Comp.CurrentScience = ent.Comp.MaxScience;

        if (!TryComp(ent, out AnomalousEffectManagerComponent? incidentComp))
        {
            Dirty(ent);
            return;
        }

        var effects = ent.Comp.EffectAmount.Next(Random); //choose random number of effects
        float? severity = 0f;
        ThreatLevel? threat = ThreatLevel.Minor;
        for (var i = 0; i < effects; i++)
        {
            (severity, threat) = _effect.RollSeverity((ent.Owner, incidentComp));
            if (severity == null || threat == null)
                continue;
            ent.Comp.AnomEnts.Add(_effect.GetIncident((ent.Owner, incidentComp), threat.Value), threat.Value);
            ent.Comp.AverageSeverity += severity.Value;
        }
        ent.Comp.AverageSeverity /= effects;
        Dirty(ent);
    }

    [SubscribeLocalEvent]
    private void OnPulse(Entity<TelescienceFractureComponent> ent, ref AnomalyPulseEvent args)
    {
        if (!TryComp(ent, out AnomalousEffectManagerComponent? incidentComp))
            return;

        List<EntityUid> effList = new();
        foreach (var effs in ent.Comp.AnomEnts) //convert to list
            effList.Add(effs.Key);

        var rand = new RobustRandom(); //generate a new RobustRandom object with its own seed the Client and Server can agree on
        rand.SetSeed(SharedRandomExtensions.HashCodeCombine((int)_timing.CurTick.Value, GetNetEntity(ent.Owner).Id));

        var totalSeverity = Math.Ceiling(ent.Comp.AverageSeverity + ent.Comp.BonusSeverity);
        totalSeverity = totalSeverity < effList.Count ? totalSeverity : effList.Count; //prevent triggering more times than we have events

        for (var i = 0; i < totalSeverity; i++)
        {
            var incident = effList[rand.Next(0, effList.Count)];
            if (!ent.Comp.AnomEnts.TryGetValue(incident, out var threatLevel))
                return;

            _effect.DoIncident((ent.Owner, incidentComp), incident, threatLevel);
            effList.Remove(incident);
        }
    }

    /// <summary>
    /// Scan the Reality Fracture, increasing its severity and recovering science
    /// </summary>
    /// <param name="ent"></param>
    /// <param name="args"></param>
    [SubscribeLocalEvent(before: [typeof(AnomalySystem)])]
    private void OnScanned(Entity<TelescienceFractureComponent> ent, ref TelechargeScanEvent args)
    {
        var damage = DoScanDamage(ent, args.Distance);
        ent.Comp.BonusSeverity += args.Severity;
        if (HasComp<TelechargeComponent>(args.Telecharge))
        {
            var scienceDamage = damage * ent.Comp.MaxScience;
            ent.Comp.CurrentScience -= (int)scienceDamage;
            if (args.Severity > 1) //high severity, more science! (and more danger!)
                scienceDamage *= args.Severity;

            var status = (float)(ent.Comp.CurrentScience / ent.Comp.MaxScience); //can be negative
            var scienceEv = new TelechargeAddScienceEvent((int)scienceDamage, status);

            RaiseLocalEvent(args.Telecharge, ref scienceEv); //send a science event back to the telecharge
            MakeBeam(ent, args.Telecharge, ent.Comp.LinkBeamProto);
        }
        Dirty(ent);
    }

    protected virtual void MakeBeam(EntityUid source, EntityUid target, EntProtoId proto)
    {

    }

    /// <summary>
    /// Deal damage, increase severity and pulse if not going supercritical
    /// </summary>
    /// <param name="ent">The Fracture</param>
    /// <param name="distance">Distance from the fracture</param>
    /// <param name="multiplier">Incident Multiplier</param>
    /// <returns></returns>
    private float DoScanDamage(Entity<TelescienceFractureComponent> ent, float distance)
    {
        var damage = ent.Comp.Gradiant / (ent.Comp.Gradiant + distance);
        if (TryComp<AnomalyComponent>(ent, out var anomComp))
        {
            _adminLogger.Add(LogType.Anomaly, $"Dealt {damage} severity damage to {ToPrettyString(ent.Owner)}");
            _anomaly.ChangeAnomalySeverity(ent.Owner, damage, anomComp); //update severity from scanning, will blow up if over 1.
        }
        return damage;
    }
}

