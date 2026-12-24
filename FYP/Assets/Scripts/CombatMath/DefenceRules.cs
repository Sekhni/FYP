using System;
using UnityEngine;

/// <summary>What happened to an incoming attack.</summary>
public enum HitResult
{
    Ignored,   // already dead
    Hit,       // landed (no guard, wrong-direction guard, or guard broken)
    Blocked,   // stopped by a guard in the matching direction
    Dodged,    // rolling: the hit passed through
    Parried    // deflected inside a parry window: nothing to the defender, poise damage to the attacker
}

/// <summary>An attack as it reaches a defender.</summary>
public struct AttackInfo
{
    public float Damage;
    public float PoiseDamage;
    /// <summary>The side the attack comes from, from the attacker's point of view.</summary>
    public GuardDirection Direction;
    public bool IsHeavy;

    public AttackInfo(float damage, float poiseDamage, GuardDirection direction, bool isHeavy)
    {
        Damage = damage;
        PoiseDamage = poiseDamage;
        Direction = direction;
        IsHeavy = isHeavy;
    }
}

/// <summary>The defender at the moment an attack arrives.</summary>
public struct DefenderState
{
    public bool IsDead;
    public bool IsDodging;
    public bool IsBlocking;
    /// <summary>The attacker is inside the guard's arc (blocks and parries only cover the front).</summary>
    public bool AttackerInFront;
    public GuardDirection Guard;
    /// <summary>Stamina has run out, so any guard breaks. False for a fighter without stamina.</summary>
    public bool StaminaEmpty;
    public bool IsStaggered;
    /// <summary>A parry window (ParryWindow) is open: block was pressed just now, even if it was already let go.</summary>
    public bool ParryOpen;
}

/// <summary>Everything to apply to the defender (and, for a parry, the attacker) after an attack is resolved.</summary>
public struct HitOutcome
{
    public HitResult Result;
    public float Damage;
    public float StaminaCost;
    public float PoiseDamage;
    /// <summary>A guard was up but in the wrong direction (Result is Hit).</summary>
    public bool WrongGuard;
    /// <summary>A guard in the right direction broke because stamina was empty (Result is Hit).</summary>
    public bool GuardBroken;
    /// <summary>Poise damage to deal to the attacker (only from a parry).</summary>
    public float AttackerPoiseDamage;

    public override string ToString()
    {
        string detail = WrongGuard ? " (wrong guard)" : GuardBroken ? " (guard broken)" : "";
        string attacker = AttackerPoiseDamage > 0f ? $", {AttackerPoiseDamage:0.#} poise to the attacker" : "";
        return $"{Result}{detail}: {Damage:0.#} damage, {StaminaCost:0.#} stamina, {PoiseDamage:0.#} poise{attacker}";
    }
}

/// <summary>
/// How an attack is resolved against a defender (GDD section 4). The same
/// rules apply to the player and to every enemy. Fields are starting values
/// to be tuned in playtesting. Checked in this order:
///   1. Dead      -> Ignored.
///   2. Dodging   -> Dodged: nothing happens.
///   3. Parry window open, attacker in front, not staggered, guard in the
///      right direction -> Parried: no damage, stamina or poise for the
///      defender, and parryPoiseDamage poise damage to the attacker. Heavy
///      attacks can be parried, and so can anything with empty stamina: a
///      parry is a timing reward, not a block. In the wrong direction it is
///      no parry, and the attack goes on to step 4 (or 5 once block is let go).
///   4. Guard up, attacker in front, not staggered:
///        stamina empty -> the guard breaks, whatever its direction: a full hit.
///        right direction -> Blocked: blockedDamageShare of the damage,
///            stamina cost blockBaseCost + blockCostPerDamage x damage (may
///            empty the stamina), and a blocked heavy attack still deals
///            blockedHeavyPoiseShare of its poise damage.
///        wrong direction -> the hit lands at wrongGuardDamageShare of the
///            damage, and the guard still costs wrongGuardCostMultiplier x
///            the block cost.
///   5. Otherwise -> Hit: full damage and poise damage.
/// A staggered defender can't block or parry and takes staggerDamageMultiplier x damage.
/// </summary>
[Serializable]
public class DefenceRules
{
    [Tooltip("Stamina a block costs per hit, before the per-damage part.")]
    public float blockBaseCost = 10f;
    [Tooltip("Extra stamina a block costs per point of the attack's damage.")]
    public float blockCostPerDamage = 0.5f;
    [Tooltip("Share of damage that still gets through a block in the right direction. 0 = blocks stop everything.")]
    [Range(0f, 1f)] public float blockedDamageShare = 0f;
    [Tooltip("Share of a heavy attack's poise damage that still gets through a block in the right direction.")]
    [Range(0f, 1f)] public float blockedHeavyPoiseShare = 0.5f;
    [Tooltip("Share of damage that lands through a guard in the wrong direction (slightly reduced).")]
    [Range(0f, 1f)] public float wrongGuardDamageShare = 0.75f;
    [Tooltip("A guard in the wrong direction costs this many times the normal block cost.")]
    [Min(0f)] public float wrongGuardCostMultiplier = 1.5f;
    [Tooltip("Damage multiplier against a staggered fighter.")]
    [Min(0f)] public float staggerDamageMultiplier = 1.5f;
    [Tooltip("Poise damage a parry deals to the attacker (GDD section 4: 40).")]
    [Min(0f)] public float parryPoiseDamage = 40f;

    /// <summary>Stamina a block in the right direction costs against 'damage'.</summary>
    public float BlockCost(float damage)
    {
        return blockBaseCost + blockCostPerDamage * Mathf.Max(0f, damage);
    }

    public HitOutcome Resolve(AttackInfo attack, DefenderState defender)
    {
        var outcome = new HitOutcome();
        if (defender.IsDead)
        {
            outcome.Result = HitResult.Ignored;
            return outcome;
        }
        if (defender.IsDodging)
        {
            outcome.Result = HitResult.Dodged;
            return outcome;
        }

        bool canDefend = defender.AttackerInFront && !defender.IsStaggered;
        bool rightSide = GuardMath.Blocks(defender.Guard, attack.Direction);
        if (defender.ParryOpen && canDefend && rightSide)
        {
            outcome.Result = HitResult.Parried;
            outcome.AttackerPoiseDamage = parryPoiseDamage;
            return outcome;
        }

        float damage = Mathf.Max(0f, attack.Damage);
        float poise = Mathf.Max(0f, attack.PoiseDamage);

        outcome.Result = HitResult.Hit;
        outcome.Damage = defender.IsStaggered ? damage * staggerDamageMultiplier : damage;
        outcome.PoiseDamage = poise;

        bool guarding = defender.IsBlocking && canDefend;
        if (!guarding)
            return outcome;

        // Checked before the direction, so an empty guard is never better
        // off in the wrong direction (which would only take reduced damage).
        if (defender.StaminaEmpty)
        {
            outcome.GuardBroken = true;   // full hit, as if no guard
            return outcome;
        }

        float cost = BlockCost(damage);
        if (!rightSide)
        {
            outcome.WrongGuard = true;
            outcome.Damage = damage * wrongGuardDamageShare;
            outcome.StaminaCost = cost * wrongGuardCostMultiplier;
            return outcome;
        }

        outcome.Result = HitResult.Blocked;
        outcome.Damage = damage * blockedDamageShare;
        outcome.StaminaCost = cost;
        outcome.PoiseDamage = attack.IsHeavy ? poise * blockedHeavyPoiseShare : 0f;
        return outcome;
    }
}
