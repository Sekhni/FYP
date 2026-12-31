using System;
using UnityEngine;

/// <summary>The actions an enemy chooses between (GDD section 5). The numbers index the scores array.</summary>
public enum EnemyAction
{
    AttackLeft = 0,
    AttackRight = 1,
    AttackTop = 2,
    Block = 3,
    Parry = 4,
    Feint = 5,
    Retreat = 6,
    /// <summary>No action: rest, or let the enemy walk closer or turn to face the player.</summary>
    Wait = 7
}

/// <summary>What the player is doing, as far as the enemy AI cares.</summary>
public enum PlayerStance
{
    /// <summary>Standing, walking or running with no guard up.</summary>
    Neutral,
    Guarding,
    WindingUp,
    /// <summary>The blade is dangerous.</summary>
    Striking,
    /// <summary>Unable to defend for a moment: recovering from an attack or a missed parry, or stunned by a hit.</summary>
    Open,
    Dodging,
    Staggered
}

/// <summary>What an enemy knows when it decides. Shares go from 0 (empty) to 1 (full).</summary>
public struct CombatSituation
{
    public float OwnStamina;
    public float OwnPoise;
    public float OwnHealth;
    /// <summary>The enemy is taking a short pause between its attacks: no attack or feint for now.</summary>
    public bool PausesAttacks;

    public float PlayerStamina;
    public float PlayerPoise;
    public PlayerStance PlayerStance;
    /// <summary>The side the player holds their guard on, from their point of view (also when the guard is down).</summary>
    public GuardDirection PlayerGuard;
    /// <summary>The side of the player's attack, from their point of view. Only used while WindingUp or Striking.</summary>
    public GuardDirection PlayerAttackSide;

    /// <summary>Metres to the player.</summary>
    public float Distance;
    /// <summary>Degrees between the enemy's facing and the player (0 = straight ahead; either sign).</summary>
    public float Angle;
}

/// <summary>
/// What makes one enemy type fight differently from another. The weights
/// multiply the action scores: 1 = normal, 0 = never.
/// </summary>
[Serializable]
public class EnemyPersonality
{
    [Tooltip("How much this enemy likes to attack.")]
    [Min(0f)] public float attackWeight = 1f;
    [Tooltip("How much this enemy likes to block.")]
    [Min(0f)] public float blockWeight = 1f;
    [Tooltip("How much this enemy likes to try a parry.")]
    [Min(0f)] public float parryWeight = 1f;
    [Tooltip("How much this enemy likes to feint.")]
    [Min(0f)] public float feintWeight = 1f;
    [Tooltip("How much this enemy likes to back away.")]
    [Min(0f)] public float retreatWeight = 1f;
    [Tooltip("How much this enemy likes to wait. Waiting is also how it walks closer, so don't set it to 0.")]
    [Min(0f)] public float waitWeight = 1f;

    [Tooltip("How much low stamina holds this enemy back. 0 = it ignores its own stamina.")]
    [Range(0f, 1f)] public float staminaCaution = 0.5f;
    [Tooltip("How strongly this enemy answers a player who repeats one attack. 0 = it doesn't notice.")]
    [Min(0f)] public float spamResponse = 1f;
    [Tooltip("On: guards the side the player attacked from last, so changing sides beats it. Off: guards the side of the attack it sees coming.")]
    public bool guardsLastUsedSide = false;
}

/// <summary>What an enemy decided to do.</summary>
public struct EnemyDecision
{
    public EnemyAction Action;
    /// <summary>
    /// The enemy's own side for the action: where an attack or feint comes
    /// from, or where to hold the guard. Not used by Retreat and Wait.
    /// </summary>
    public GuardDirection Side;
    public float Score;

    public override string ToString()
    {
        // The attack names already say the side, and Retreat and Wait have none.
        bool showSide = Action == EnemyAction.Block || Action == EnemyAction.Parry || Action == EnemyAction.Feint;
        return showSide ? $"{Action} {Side} ({Score:0.00})" : $"{Action} ({Score:0.00})";
    }
}

/// <summary>
/// Picks an enemy's next action by scoring all of them (GDD section 5). Each
/// score starts from a base value, is raised or lowered by the situation and
/// the player's habits, then multiplied by the personality's weight; the
/// highest wins. Fields are starting values to be tuned in playtesting.
///
///   Attack  (each side)  better against an open, staggered or tired player,
///           worse into their guard or their own attack.
///   Block   mostly an answer to an attack that is coming; without one, only
///           up close and never against a player who can't attack.
///   Parry   only against a wind-up; better against repeated attacks, worse
///           against a player who feints a lot.
///   Feint   better against a player who blocks and parries a lot.
///   Retreat when low on stamina, poise or health.
///   Wait    when low on stamina, or when nothing else is worth doing; 0
///           in front of a coming attack that it is facing.
///
/// An action that can't work now scores 0: out of range, facing away, no
/// stamina for an attack, feint or block, attacking a rolling player, or an
/// attack or feint during a pause between attacks. This
/// only picks an action: the reaction delay, the timing of a parry and the
/// movement belong to the caller, which also shouldn't ask while the enemy
/// can't act (staggered, or in the middle of an attack).
/// </summary>
[Serializable]
public class ActionScorer
{
    /// <summary>Length of the scores array.</summary>
    public const int ActionCount = 8;

    // The attacks are the first actions in EnemyAction, one per side.
    private const int AttackCount = 3;

    // Scores this close count as equal, so float rounding can't decide between two sides.
    private const float TieMargin = 1e-4f;

    [Header("Range")]
    [Tooltip("The enemy can attack or feint within this distance, in metres centre to centre. Light attacks land from up to about 1.5 m (measured in play).")]
    [Min(0f)] public float attackRange = 1.5f;
    [Tooltip("The player's attacks are a threat within this distance. Longer than attackRange, because the heavy attack lunges about 1 m.")]
    [Min(0f)] public float threatRange = 2.5f;
    [Tooltip("Backing away is only worth it when the player is closer than this.")]
    [Min(0f)] public float safeRange = 5f;
    [Tooltip("The player must be within this many degrees of straight ahead to be attacked, blocked or parried.")]
    [Range(0f, 180f)] public float facingAngle = 45f;

    [Header("Attack")]
    public float attackBase = 0.4f;
    [Tooltip("Added when the player can't defend for a moment (recovering or stunned).")]
    public float attackOpenBonus = 0.4f;
    [Tooltip("Added when the player is staggered.")]
    public float attackStaggeredBonus = 0.6f;
    [Tooltip("Added in proportion to the stamina the player has lost.")]
    public float attackTiredPlayerBonus = 0.3f;
    [Tooltip("Added in proportion to the poise the player has lost.")]
    public float attackLowPoisePlayerBonus = 0.2f;
    [Tooltip("Taken off the side the player's raised guard would block.")]
    public float attackGuardedPenalty = 0.3f;
    [Tooltip("Share of that penalty while the guard is on that side but not raised.")]
    [Range(0f, 1f)] public float loweredGuardShare = 0.3f;
    [Tooltip("Taken off while the player is attacking (both would be hit).")]
    public float attackTradePenalty = 0.4f;

    [Header("Block")]
    public float blockBase = 0.2f;
    [Tooltip("Added while a player attack is on its way.")]
    public float blockThreatBonus = 0.5f;
    [Tooltip("Added while an attack the player keeps repeating is on its way.")]
    public float blockSpamBonus = 0.1f;
    [Tooltip("Added while an attack is on its way, in proportion to the health the enemy has lost.")]
    public float blockLowHealthBonus = 0.1f;

    [Header("Parry")]
    public float parryBase = 0.5f;
    [Tooltip("Added while an attack the player keeps repeating is on its way. Above blockSpamBonus, so spam gets parried.")]
    public float parrySpamBonus = 0.4f;
    [Tooltip("Taken off in proportion to how many of the player's last actions were feints.")]
    public float parryFeintPenalty = 0.5f;

    [Header("Feint")]
    public float feintBase = 0.2f;
    [Tooltip("Added in proportion to how many of the player's last actions were blocks or parries.")]
    public float feintDefensivePlayerBonus = 0.4f;

    [Header("Retreat")]
    public float retreatBase = 0.1f;
    [Tooltip("Added in proportion to the stamina the enemy has lost, times its staminaCaution.")]
    public float retreatLowStaminaBonus = 0.5f;
    [Tooltip("Added in proportion to the poise the enemy has lost.")]
    public float retreatLowPoiseBonus = 0.4f;
    [Tooltip("Added in proportion to the health the enemy has lost.")]
    public float retreatLowHealthBonus = 0.1f;

    [Header("Wait")]
    public float waitBase = 0.25f;
    [Tooltip("Added in proportion to the stamina the enemy has lost, times its staminaCaution.")]
    public float waitLowStaminaBonus = 0.6f;

    [Header("Habits")]
    [Tooltip("The same attack this many times in a row counts fully as spam (one fewer counts partly).")]
    [Min(2)] public int spamCount = 3;

    /// <summary>
    /// Score every action and pick the best. 'scores' (length ActionCount) is
    /// filled in, indexed by EnemyAction, for the debug overlay. 'tieRoll' is
    /// a random number from 0 to 1 that picks between equal scores, so an
    /// enemy doesn't always favour the same side.
    /// </summary>
    public EnemyDecision Choose(CombatSituation situation, ActionHistory playerHistory,
        EnemyPersonality personality, float tieRoll, float[] scores)
    {
        for (int i = 0; i < ActionCount; i++)
            scores[i] = Score((EnemyAction)i, situation, playerHistory, personality);

        EnemyAction action = Best(scores, ActionCount, tieRoll);
        if (scores[(int)action] <= 0f)
            action = EnemyAction.Wait;   // nothing is worth doing

        return new EnemyDecision
        {
            Action = action,
            Side = SideFor(action, situation, playerHistory, personality, tieRoll, scores),
            Score = scores[(int)action]
        };
    }

    /// <summary>The score of one action (never below 0).</summary>
    public float Score(EnemyAction action, CombatSituation situation, ActionHistory playerHistory,
        EnemyPersonality personality)
    {
        switch (action)
        {
            case EnemyAction.AttackLeft:
            case EnemyAction.AttackRight:
            case EnemyAction.AttackTop:
                return Weighted(AttackScore(AttackSide(action), situation, personality), personality.attackWeight);
            case EnemyAction.Block:
                return Weighted(BlockScore(situation, playerHistory, personality), personality.blockWeight);
            case EnemyAction.Parry:
                return Weighted(ParryScore(situation, playerHistory, personality), personality.parryWeight);
            case EnemyAction.Feint:
                return Weighted(FeintScore(situation, playerHistory, personality), personality.feintWeight);
            case EnemyAction.Retreat:
                return Weighted(RetreatScore(situation, personality), personality.retreatWeight);
            default:
                return Weighted(WaitScore(situation, personality), personality.waitWeight);
        }
    }

    private float AttackScore(GuardDirection side, CombatSituation s, EnemyPersonality personality)
    {
        // A rolling player can't be hit.
        if (!CanSwing(s) || s.PlayerStance == PlayerStance.Dodging)
            return 0f;

        float score = attackBase
            + attackTiredPlayerBonus * Lost(s.PlayerStamina)
            + attackLowPoisePlayerBonus * Lost(s.PlayerPoise);

        // With no stamina any guard breaks, so no side is really guarded.
        bool intoGuard = s.PlayerStamina > 0f && GuardMath.Blocks(s.PlayerGuard, side);
        switch (s.PlayerStance)
        {
            case PlayerStance.Staggered:
                score += attackStaggeredBonus;
                break;
            case PlayerStance.Open:
                score += attackOpenBonus;
                break;
            case PlayerStance.WindingUp:
            case PlayerStance.Striking:
                score -= attackTradePenalty;
                break;
            case PlayerStance.Guarding:
                if (intoGuard)
                    score -= attackGuardedPenalty;
                break;
            case PlayerStance.Neutral:
                if (intoGuard)
                    score -= attackGuardedPenalty * loweredGuardShare;
                break;
        }
        return score * StaminaFactor(s, personality);
    }

    private float BlockScore(CombatSituation s, ActionHistory history, EnemyPersonality personality)
    {
        // An empty guard breaks at once, so it is no use.
        if (s.OwnStamina <= 0f || !IsFacing(s))
            return 0f;

        float score = blockBase;
        if (IsThreatened(s))
        {
            score += blockThreatBonus
                + blockSpamBonus * Spam(s, history, personality)
                + blockLowHealthBonus * Lost(s.OwnHealth);
        }
        else if (s.Distance > attackRange || IsHelpless(s.PlayerStance))
        {
            // Nothing to guard against: walking closer or attacking is
            // better than standing behind a guard.
            return 0f;
        }
        return score * StaminaFactor(s, personality);
    }

    private float ParryScore(CombatSituation s, ActionHistory history, EnemyPersonality personality)
    {
        // Once the blade is dangerous it is too late to start a parry. Empty
        // stamina is fine: a parry works without any (see DefenceRules).
        if (s.PlayerStance != PlayerStance.WindingUp || !IsThreatened(s))
            return 0f;

        return parryBase
            + parrySpamBonus * Spam(s, history, personality)
            - parryFeintPenalty * history.Share(ActionKind.Feint);
    }

    private float FeintScore(CombatSituation s, ActionHistory history, EnemyPersonality personality)
    {
        // A feint is bait, so it needs a player who is free to react to it.
        bool canReact = s.PlayerStance == PlayerStance.Neutral || s.PlayerStance == PlayerStance.Guarding;
        if (!CanSwing(s) || !canReact)
            return 0f;

        float defensive = history.Share(ActionKind.Block) + history.Share(ActionKind.Parry);
        return (feintBase + feintDefensivePlayerBonus * defensive) * StaminaFactor(s, personality);
    }

    private float RetreatScore(CombatSituation s, EnemyPersonality personality)
    {
        // No reason to back away from a player who is far off or can't attack.
        if (s.Distance > safeRange || IsHelpless(s.PlayerStance))
            return 0f;

        return retreatBase
            + retreatLowStaminaBonus * Lost(s.OwnStamina) * personality.staminaCaution
            + retreatLowPoiseBonus * Lost(s.OwnPoise)
            + retreatLowHealthBonus * Lost(s.OwnHealth);
    }

    private float WaitScore(CombatSituation s, EnemyPersonality personality)
    {
        // Never just stand there and take a hit, however tired.
        if (IsThreatened(s))
            return 0f;
        return waitBase + waitLowStaminaBonus * Lost(s.OwnStamina) * personality.staminaCaution;
    }

    private static GuardDirection SideFor(EnemyAction action, CombatSituation s, ActionHistory history,
        EnemyPersonality personality, float tieRoll, float[] scores)
    {
        switch (action)
        {
            case EnemyAction.AttackLeft:
            case EnemyAction.AttackRight:
            case EnemyAction.AttackTop:
                return AttackSide(action);
            case EnemyAction.Feint:
                // Feint from the side a real attack would come from.
                return AttackSide(Best(scores, AttackCount, tieRoll));
            default:   // Block and Parry (Retreat and Wait don't use it)
                return GuardSide(s, history, personality);
        }
    }

    /// <summary>
    /// The side to guard, from the enemy's point of view: against the attack
    /// it sees coming, else the side the player used last, else the side the
    /// player is holding (their next attack comes from there).
    /// </summary>
    private static GuardDirection GuardSide(CombatSituation s, ActionHistory history, EnemyPersonality personality)
    {
        bool hasLast = history.TryGetLastAttackSide(out GuardDirection last);
        bool useLast = hasLast && (personality.guardsLastUsedSide || !IsAttacking(s.PlayerStance));
        if (useLast)
            return GuardMath.Mirror(last);
        return GuardMath.Mirror(IsAttacking(s.PlayerStance) ? s.PlayerAttackSide : s.PlayerGuard);
    }

    /// <summary>The highest of the first 'count' scores; 'tieRoll' picks between equal ones.</summary>
    private static EnemyAction Best(float[] scores, int count, float tieRoll)
    {
        float best = scores[0];
        for (int i = 1; i < count; i++)
            best = Mathf.Max(best, scores[i]);

        int ties = 0;
        for (int i = 0; i < count; i++)
        {
            if (scores[i] >= best - TieMargin)
                ties++;
        }

        // A roll of exactly 1 would be one past the last tie.
        int pick = Mathf.Clamp((int)(tieRoll * ties), 0, ties - 1);
        for (int i = 0; i < count; i++)
        {
            if (scores[i] >= best - TieMargin && pick-- == 0)
                return (EnemyAction)i;
        }
        return EnemyAction.Wait;   // not reached: the best score always ties with itself
    }

    private static GuardDirection AttackSide(EnemyAction attack)
    {
        switch (attack)
        {
            case EnemyAction.AttackLeft:  return GuardDirection.Left;
            case EnemyAction.AttackRight: return GuardDirection.Right;
            default:                      return GuardDirection.Top;
        }
    }

    private bool CanSwing(CombatSituation s)
    {
        return s.OwnStamina > 0f && !s.PausesAttacks && IsFacing(s) && s.Distance <= attackRange;
    }

    private bool IsFacing(CombatSituation s)
    {
        return Mathf.Abs(s.Angle) <= facingAngle;
    }

    private static bool IsAttacking(PlayerStance stance)
    {
        return stance == PlayerStance.WindingUp || stance == PlayerStance.Striking;
    }

    /// <summary>The player can't attack or defend for a moment.</summary>
    private static bool IsHelpless(PlayerStance stance)
    {
        return stance == PlayerStance.Open || stance == PlayerStance.Staggered;
    }

    /// <summary>A player attack is on its way that the enemy could block.</summary>
    private bool IsThreatened(CombatSituation s)
    {
        return IsAttacking(s.PlayerStance) && IsFacing(s) && s.Distance <= threatRange;
    }

    /// <summary>
    /// How much the attack that is coming looks like spam: 0 = not at all,
    /// 1 = after spamCount or more of the same attack in a row, times the
    /// personality's response. An attack the enemy can see comes from another
    /// side is not spam, but one that guards the last-used side is fooled.
    /// </summary>
    private float Spam(CombatSituation s, ActionHistory history, EnemyPersonality personality)
    {
        bool sameSide = history.TryGetLastAttackSide(out GuardDirection last) && last == s.PlayerAttackSide;
        if (!sameSide && !personality.guardsLastUsedSide)
            return 0f;

        float spam = Mathf.Clamp01((history.RepeatedAttacks() - 1f) / Mathf.Max(1, spamCount - 1));
        return spam * personality.spamResponse;
    }

    /// <summary>Scales down actions that cost stamina as it runs low: 1 at full stamina or with no caution.</summary>
    private static float StaminaFactor(CombatSituation s, EnemyPersonality personality)
    {
        return 1f - personality.staminaCaution * Lost(s.OwnStamina);
    }

    /// <summary>The missing part of a 0 to 1 share.</summary>
    private static float Lost(float share)
    {
        return 1f - Mathf.Clamp01(share);
    }

    private static float Weighted(float score, float weight)
    {
        return Mathf.Max(0f, score * weight);
    }
}
