using Content.Shared.Whitelist;
using Content.Shared.EntityConditions;
using Content.Shared.Random.Helpers;
using Robust.Shared.Containers;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using System.Linq;

namespace Content.Shared.EntityEffects.Effects;

/// <summary>
/// Adds a set of components to this entity.
/// </summary>
/// <inheritdoc cref="EntityEffectSystem{T, TEffect}"/>
public sealed partial class AreaEffectEntityEffectSystem : EntityEffectSystem<MetaDataComponent, AreaEffect>
{
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedEntityConditionsSystem _condition = default!;
    [Dependency] private SharedEntityEffectsSystem _effect = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;

    private readonly HashSet<EntityUid> _entities = new();
    private List<EntityUid> _valid = new();

    private int _maxTargets = 256; //if maximum targets is not set (aka: target all, this is a fallback value)

    protected override void Effect(Entity<MetaDataComponent> entity, ref EntityEffectEvent<AreaEffect> args)
    {
        var ent = entity.Owner;
        if (_container.TryGetContainingContainer(entity.Owner, out var container)) //if we're in a container, then nullspace may cause issues with finding entities.
            ent = container.Owner;

        _entities.Clear();
        _lookup.GetEntitiesInRange(ent, args.Effect.Range, _entities);
        foreach (var target in _entities)
        {
            if (_whitelist.CheckBoth(target, args.Effect.Blacklist, args.Effect.Whitelist) && !_valid.Contains(target))
                _valid.Add(target); //add to valid list

            if (args.Effect.ApplyConditions && !_condition.TryConditions(target, args.Effect.Conditions))
                continue;
        }

        float targets = args.Effect.Targets ?? _maxTargets; //if no target maximum is set, actually just put a maximum

        if (args.User != null && args.Effect.UserCondition == UserEffect.Ignore)
            _valid.Remove(args.User.Value);

        if (EffectCondition(args.User, args.Effect.UserCondition, targets < _valid.Count) && _valid.Contains(args.User!.Value))
        {
            _effect.ApplyEffects(args.User.Value, args.Effect.Effects, args.Scale, args.User);
            targets -= 1;
            if (targets <= 0) // run out of targets already?
                return;
            _valid.Remove(args.User.Value);
        }

        if (args.Effect.SelfCondition == UserEffect.Ignore)
            _valid.Remove(entity);

        if (EffectCondition(entity, args.Effect.SelfCondition, targets < _valid.Count) && _valid.Contains(entity))
        {
            if (args.Effect.SelfCondition != UserEffect.Ignore)
                _effect.ApplyEffects(entity, args.Effect.Effects, args.Scale, args.User);
            targets -= 1;
            if (targets <= 0) // run out of targets already?
                return;
            _valid.Remove(entity);
        }

        // remove this args.Effect.Targets == null to soft cap maximum effected entities. Will result in using closest select method if _valid.Count > _maxTargets and args.Effect.Targets == null.
        if (args.Effect.Targets == null || _valid.Count <= targets) // If indefinite targets, apply effect to all targets (make sure to have a good whitelist for this one)
        {   //...or we just have less targets than our maximum in which case we're using all of them anyway.
            foreach (var valid in _valid)
                _effect.ApplyEffects(valid, args.Effect.Effects, args.Scale, args.User);
            return;
        }

        if (args.Effect.PrioritiseClosest == false) //if not prioritising closest, pick randomly
        {
            var rand = new RobustRandom(); //generate a new RobustRandom object with its own seed the Client and Server can agree on
            rand.SetSeed(SharedRandomExtensions.HashCodeCombine((int)_timing.CurTick.Value, GetNetEntity(entity).Id));
            var roll = EntityUid.Invalid;
            for (var i = 0; i < args.Effect.Targets; i++)
            {
                roll = _valid.ElementAt(rand.Next(0, _valid.Count()));
                _effect.ApplyEffects(roll, args.Effect.Effects, args.Scale, args.User);
                _valid.Remove(roll);
            }
        }
        else //otherwise, iterate through all targets and the best ones.
        {
            var compareDistance = args.Effect.Range + 1; //no value should have a distance larger than the range of the effect
            var bestList = new List<EntityDistance>();
            foreach (var value in _valid)
            {
                if (_physics.TryGetDistance(ent, value, out var distance) && (distance < compareDistance || bestList.Count < args.Effect.Targets)) //is distance better than our current "worst" in our list of closest values
                {
                    bestList = UpdateBestList(new EntityDistance(value, distance), bestList, args.Effect.Targets!.Value, out compareDistance);
                }
            }

            foreach (var best in bestList) //now we have our best list! Apply to all.
                _effect.ApplyEffects(best.Uid, args.Effect.Effects, args.Scale, args.User);
        }
    }

    private bool EffectCondition(EntityUid? target, UserEffect? targetCondition, bool enoughTargets)
    {
        if (targetCondition == null || target == null) //either doesn't exist or
            return false;

        if (targetCondition == UserEffect.Prioritise) //always effect if prioritising
            return true;

        if (targetCondition == UserEffect.IgnoreConditional && !enoughTargets) //effect if there isn't enough other targets
            return true;

        return false;
    }

    /// <summary>
    /// Update log of closest entities to ourselves.
    /// </summary>
    private List<EntityDistance> UpdateBestList(EntityDistance newValue, List<EntityDistance> list, int maxTargets, out float compareValue)
    {
        var added = false;
        if (list.Count > 0)
        {
            var i = 0;
            foreach (var val in list) //the list is ordered shortest to largest distance
            {
                if (newValue.Distance < val.Distance)
                { //inserts the new value to take the place of the one it is smaller than, shifting the older value and all others after it down by one.
                    list.Insert(i, newValue);
                    added = true;
                    break;
                }
                i += 1;
            }
        }

        if (list.Count > maxTargets) //if we have too many values, remove the last one
            list.Remove(list[list.Count - 1]);

        if (list.Count < maxTargets && added == false) //if we don't have enough values and the new one hasn't already been inserted, add it at the end.
            list.Add(newValue);

        compareValue = list[list.Count - 1].Distance; //get our new "worst" best value, whatever the last value in the list is.

        return list;
    }
}

public record struct EntityDistance(EntityUid Uid, float Distance);

/// <inheritdoc cref="EntityEffect"/>
public sealed partial class AreaEffect : EntityEffectBase<AreaEffect> //need to apply conditions!
{
    /// <summary>
    /// The EntityEffect(s) to apply
    /// </summary>
    [DataField(required: true)]
    public EntityEffect[] Effects;

    /// <summary>
    /// Range to effect
    /// </summary>
    [DataField]
    public float Range;

    /// <summary>
    /// Minimum/Maximum number of targets, if null effects every entity in range per the whitelist/blacklist
    /// </summary>
    [DataField]
    public int? Targets;

    /// <summary>
    /// If true, and there is a definite number of targets, will target those closest to the source in order, starting with the user themselves if they are not ignored.
    /// Otherwise, chooses randomly. Does nothing if Targets is indefinite.
    /// </summary>
    [DataField]
    public bool PrioritiseClosest = true;

    /// <summary>
    /// How the user relating to this entityeffect is treated.
    /// if null, treat as part of the area (default)
    /// if Ignore, don't count.
    /// if IgnoreConditional, don't count unless there is no/insufficent others to effect in range (counts towards maxtargets).
    /// if Prioritise, always effect if fitting whitelist/blacklist (counts towards maxtargets).
    /// if Prioritise and Targets = 0, will either effect the user or do nothing if it can't.
    /// </summary>
    [DataField]
    public UserEffect? UserCondition;

    /// <summary>
    /// How the entity this entity effect is applied to is treated.
    /// if null, treat as part of the area (default)
    /// if Ignore, don't count.
    /// if IgnoreConditional, don't count unless there is no/insufficent others to effect in range (counts towards maxtargets).
    /// if Prioritise, always effect if fitting whitelist/blacklist (counts towards maxtargets).
    /// if Prioritise and Targets = 0, will either effect the user or do nothing if it can't.
    /// </summary>
    [DataField]
    public UserEffect? SelfCondition;

    /// <summary>
    /// Whitelist of what specific entities to effect.
    /// If null, effect all entities in range (not recommended).
    /// </summary>
    [DataField]
    public EntityWhitelist? Whitelist;

    /// <summary>
    /// Blacklist of what specific entities to not effect
    /// If null, does nothing.
    /// </summary>
    [DataField]
    public EntityWhitelist? Blacklist;

    /// <summary>
    /// Apply the EntityConditions of this entityeffect when choosing valid entities within range
    /// </summary>
    [DataField]
    public bool ApplyConditions = true;

}

public enum UserEffect : byte
{
    Ignore,
    IgnoreConditional,
    Prioritise
}
