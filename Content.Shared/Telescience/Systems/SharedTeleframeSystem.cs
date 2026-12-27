using Content.Shared.ChargeRecharge.Components;
using Content.Shared.ChargeRecharge.Events;
using Content.Shared.ChargeRecharge.Systems;
using Content.Shared.DeviceLinking.Components;
using Content.Shared.Emag.Systems;
using Content.Shared.Telescience.Components;
using Content.Shared.Telescience.Events;
using Content.Shared.Telescience.Ui;
using Robust.Shared.Audio.Systems;
using Robust.Shared.GameStates;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Network;
using System.Numerics;

namespace Content.Shared.Telescience.Systems;

public abstract partial class SharedTeleframeSystem : EntitySystem
{
    [Dependency] protected SharedTransformSystem Xform = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedChargeRechargeSystem _chargeRecharge = default!;
    [Dependency] private EmagSystem _emag = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private ISharedPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedPvsOverrideSystem _pvs = default!;
    [Dependency] protected IGameTiming Timing = default!;
    protected const LookupFlags RangeFlags = LookupFlags.Approximate | LookupFlags.Dynamic | LookupFlags.Sundries;
    public override void Initialize()
    {
        base.Initialize();

        //InitializeIncidents(); //TeleframeIncidentLiable stuff
        InitializeRelay(); //Talk between console and teleframe
        InitializeRadio(); //The console saying things over radio, mostly server.
        InitializeConsole(); //Teleframe Console specific stuff dealing with new links and PVS
        InitializeTeleportal(); //Teleport Entity (Teleportal) effects and additional ways teleport charging can fail
    }

    /// <summary>
    /// If Teleframe and Console were linked during map creation, add that link at the start of the round
    /// </summary>
    [SubscribeLocalEvent]
    private void OnMapInit(Entity<TeleframeComponent> ent, ref MapInitEvent args) //stolen from SharedArtifactAnalyzerSystem
    {
        if (!TryComp<DeviceLinkSinkComponent>(ent, out var sink))
            return;

        foreach (var source in sink.LinkedSources)
        {
            if (!TryComp<TeleframeConsoleComponent>(source, out var console))
                continue;

            console.LinkedTeleframe = ent.Owner;
            ent.Comp.LinkedConsole = source;
            Dirty(source, console);
            Dirty(ent);
            break;
        }
    }

    #region Teleportation

    /// <summary>
    /// The initial setup function for teleporting raised on the console, will validate the client's checks then raise the initiation event on the server.
    /// No need to inform player of fails here as client has the same blockers that do so
    /// </summary>
    [SubscribeLocalEvent]
    private void OnTeleportActivate(Entity<TeleframeConsoleComponent> ent, ref TeleframeActivateMessage args)
    {
        //confirmation of client, ideally these should never return false as the client-side UI should block teleportation if these aren't satisfied.
        if (ent.Comp.LinkedTeleframe is not { } teleEnt || !TryComp<TeleframeComponent>(teleEnt, out var teleComp))
            return; //if null, nonexistent, or lacking teleframe component, return

        if (!teleComp.ReadyToTeleport)
            return; //if the teleframe isn't ready, return

        if (ent.Comp.MaxRange != null && args.Coords.Position.Length() > ent.Comp.MaxRange + Xform.GetMapCoordinates(ent).Position.Length())
            return; //if the teleframe's target is outside the maximum range, return

        if (args.TargetEnt != NetEntity.Invalid && (!TryComp(GetEntity(args.TargetEnt), out TeleframeBeaconComponent? beaconComp) || beaconComp.ValidBeacon == false))
            return; //if there is a target that is not a teleport beacon or is not valid

        var ev = new TeleframeInitiateEvent(args);
        RaiseLocalEvent(teleEnt, ref ev); //
    }

    #endregion
    #region Teleport Fail Cleanup/Checking

    ///<summary>
    /// Teleportation has concluded, clean up teleportation entities
    /// </summary>
    protected void TeleportCleanup(Entity<TeleframeComponent> ent)
    {
        if (ent.Comp.ActiveTeleportInfo is { } teleInfo)
        {
            var teleFrom = GetEntity(teleInfo.From);
            var teleTo = GetEntity(teleInfo.To);
            if (TryComp<TeleframeTeleportalComponent>(teleFrom, out var teleFromComp))
            {
                teleFromComp.Complete = true;
                Dirty(teleFrom, teleFromComp);
            }
            if (TryComp<TeleframeTeleportalComponent>(teleTo, out var teleToComp))
            {
                teleToComp.Complete = true;
                Dirty(teleTo, teleToComp);
            }

            QueueDel(teleFrom); //prediction looks a bit strange for the client as these will dissapear before everyone other than the initiating player is teleported
            QueueDel(teleTo);
        }

        ent.Comp.ActiveTeleportInfo = null; //clean up our teleport info
    }

    /// <summary>
    /// Indicate teleportation has failed, raise an event, then clean up the teleportals
    /// </summary>
    protected void TeleportFail(Entity<TeleframeComponent> ent, string? failReason = null)
    {
        if (ent.Comp.TeleportFailEffect != null && !_net.IsClient)
        {
            foreach (var effect in ent.Comp.TeleportFailEffect)
                PredictedSpawnNextToOrDrop(effect, ent.Owner); //fail effects
        }

        var reasonWrapped = Loc.GetString("teleport-fail", ("reason", Loc.GetString(failReason ?? "teleport-fail-unknown")));

        var ev = new TeleframeTeleportFailedEvent(reasonWrapped, ent.Comp.ActiveTeleportInfo);
        RaiseLocalEvent(ent.Owner, ref ev);

        TeleportCleanup(ent);
    }

    /// <summary>
    /// If the teleframe is deleted, make sure charging/recharging shuts down
    /// </summary>
    [SubscribeLocalEvent]
    public void OnDeletion(Entity<TeleframeComponent> ent, ref ComponentShutdown args)
    {
        if (HasComp<ChargeRechargeComponent>(ent))
            _chargeRecharge.DisableCharge(ent.Owner, "teleport-fail-boom");
    }
    #endregion

    #region Charge/Recharge

    /// <summary>
    /// Begin Teleframe Charging
    /// </summary>
    protected void StartCharge(Entity<TeleframeComponent> ent, NetEntity? user)
    {
        _chargeRecharge.StartCharge(ent.Owner, null, user); //begin charging!
    }

    /// <summary>
    /// When Teleport Charge starts, check teleframe and teleportals have initialised correctly.
    /// </summary>
    [SubscribeLocalEvent]
    public void OnStartTeleportCharge(Entity<TeleframeComponent> ent, ref StartChargingEvent args)
    {
        if (Timing.ApplyingState)
            return;

        //start of charge wellness check on the teleframe, if not good, just end the charge immediately.
        var (teleportSuccess, failReason) = CheckTeleportation(ent);
        if (teleportSuccess == false)
        {
            _chargeRecharge.EndCharge(ent.Owner, false, failReason);
        }
        else
        {
            ent.Comp.ReadyToTeleport = false;
            Dirty(ent);

            var ev = new TeleframeInitiatedEvent(ent.Owner, ent.Comp.ActiveTeleportInfo!.Value);
            RaiseLocalEvent(ent, ref ev);
        }
    }

    /// <summary>
    /// When Teleport Charge completes, check whether Teleportation is allowed.
    /// </summary>
    [SubscribeLocalEvent]
    public void OnEndTeleportCharge(Entity<TeleframeComponent> ent, ref EndChargingEvent args)
    {
        if (Timing.ApplyingState)
            return;

        if (args.Success == false) //if anything caused a fail during charging, cleanup.
        {
            TeleportFail(ent, args.FailReason);
        }
        else
        {
            var (teleportSuccess, failReason) = CheckTeleportation(ent);
            if (teleportSuccess == false) //end of charge wellness check on the teleframe.
            {
                TeleportFail(ent, failReason);
            }
            else
            {   //severity and threat level default to zero/null. If the teleframe is incident liable it will update these prior to teleportation.
                var ev = new TeleframeTeleportBeginEvent(ent.Owner, ent.Comp.ActiveTeleportInfo!.Value, 0f, null);
                RaiseLocalEvent(ent, ref ev);
            }
        }
    }

    /// <summary>
    /// Recharge is done, indicate this to player at console.
    /// </summary>
    [SubscribeLocalEvent]
    public void OnEndTeleportRecharge(Entity<TeleframeComponent> ent, ref EndRechargingEvent args)
    {
        if (Timing.ApplyingState)
            return;

        ent.Comp.ReadyToTeleport = true;
        Dirty(ent);

        var ev = new TeleframeReadyEvent(ent.Owner, args.User);
        RaiseLocalEvent(ent, ref ev);

    }
    #endregion

    #region Other Helpers
    /// <summary>
    /// Gets the Teleportal at the teleframe's target.
    /// </summary>
    public EntityUid GetTeleportalTarget(TeleframeActiveTeleportInfo teleInfo)
    {
        if (!Exists(GetEntity(teleInfo.From)) || !Exists(GetEntity(teleInfo.To))) //is active teleport info null, is the teleport info empty, do either teleport entity not exist
            return EntityUid.Invalid;

        switch (teleInfo.Mode)
        {
            case TeleframeActivationMode.Send:
                return GetEntity(teleInfo.To);
            case TeleframeActivationMode.Receive:
                return GetEntity(teleInfo.From);
            default:
                return EntityUid.Invalid;
        }
    }

    /// <summary>
    /// Gets the Teleportal at the teleframe's source (usually directly above itself unless the teleframe is an item).
    /// </summary>
    public EntityUid GetTeleportalSource(TeleframeActiveTeleportInfo teleInfo)
    {
        if (!Exists(GetEntity(teleInfo.From)) || !Exists(GetEntity(teleInfo.To))) //is active teleport info null, is the teleport info empty, do either teleport entity not exist
            return EntityUid.Invalid;

        switch (teleInfo.Mode)
        {
            case TeleframeActivationMode.Send:
                return GetEntity(teleInfo.From);
            case TeleframeActivationMode.Receive:
                return GetEntity(teleInfo.To);
            default:
                return EntityUid.Invalid;
        }
    }
    public virtual (bool, string?) CheckTeleportal(EntityUid teleportal, bool allowCollision = false, bool allowGridless = false)
    {
        return (true, null);
    }

    public virtual (bool, string?) CheckTeleportation(Entity<TeleframeComponent> ent)
    {
        return (true, null); //let the client assume true
    }

    #endregion
}

