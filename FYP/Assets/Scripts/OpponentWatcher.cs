using System;
using UnityEngine;

/// <summary>
/// Watches one fighter for an EnemyBrain: what it is doing right now (Look)
/// and its last few actions (History). It sees everything at once; the
/// reaction delay is added by EnemyBrain. Make a new one for each fight,
/// call Tick once every frame, and Dispose it when the fight is over.
/// </summary>
public sealed class OpponentWatcher : IDisposable
{
    private readonly FighterController fighter;
    private readonly CombatStateMachine combat;
    private readonly Health health;
    private readonly StaminaComponent stamina;
    private readonly PoiseComponent poise;

    private CombatState lastState;
    private int feintFrame = -10;     // Time.frameCount of the last feint
    private bool wasDodging;
    private bool blockPressOpen;      // a block press whose parry window is still open
    private bool parried;             // ...and it has parried an attack

    public ActionHistory History { get; } = new ActionHistory();

    public float StaminaShare => stamina != null ? stamina.Current / stamina.Max : 1f;
    public float PoiseShare => poise != null ? poise.Current / poise.Max : 1f;

    public OpponentWatcher(FighterController fighter)
    {
        this.fighter = fighter;
        combat = fighter.GetComponent<CombatStateMachine>();
        health = fighter.GetComponent<Health>();
        stamina = fighter.GetComponent<StaminaComponent>();
        poise = fighter.GetComponent<PoiseComponent>();

        lastState = combat.State;
        wasDodging = fighter.IsDodging;
        combat.StateChanged += OnStateChanged;
        if (health != null)
            health.HitReceived += OnHitReceived;
    }

    public void Dispose()
    {
        combat.StateChanged -= OnStateChanged;
        if (health != null)
            health.HitReceived -= OnHitReceived;
    }

    /// <summary>What the fighter is doing this moment.</summary>
    public OpponentView Look()
    {
        return new OpponentView
        {
            Stance = Stance(),
            Guard = combat.Guard,
            AttackSide = combat.AttackDirection,
            IsHeavy = combat.IsHeavyAttack
        };
    }

    private PlayerStance Stance()
    {
        switch (combat.State)
        {
            case CombatState.Windup:    return PlayerStance.WindingUp;
            case CombatState.Active:    return PlayerStance.Striking;
            case CombatState.Recovery:
            case CombatState.Stunned:   return PlayerStance.Open;
            case CombatState.Staggered: return PlayerStance.Staggered;
        }
        if (fighter.IsDodging)
            return PlayerStance.Dodging;
        if (combat.IsBlocking)
            return PlayerStance.Guarding;
        return combat.IsRecoveringFromMissedParry ? PlayerStance.Open : PlayerStance.Neutral;
    }

    /// <summary>Remember rolls and block presses (attacks and feints are remembered as they happen).</summary>
    public void Tick()
    {
        // A roll that cancelled an attack is already remembered as a feint.
        bool dodging = fighter.IsDodging;
        if (dodging && !wasDodging && Time.frameCount - feintFrame > 1)
            History.Record(ActionKind.Roll);
        wasDodging = dodging;

        // Every block press opens a parry window, except one that feints. When
        // the window closes it is known whether the press was a parry or a block.
        if (combat.IsParryOpen)
        {
            blockPressOpen = true;
        }
        else if (blockPressOpen)
        {
            History.Record(parried ? ActionKind.Parry : ActionKind.Block);
            blockPressOpen = false;
            parried = false;
        }
    }

    private void OnStateChanged(CombatState next)
    {
        // An attack counts once its blade is no longer dangerous, also when it
        // was cut short by a parry or a hit (see ActionHistory).
        if (lastState == CombatState.Active)
            History.Record(combat.IsHeavyAttack ? ActionKind.HeavyAttack : ActionKind.LightAttack, combat.AttackDirection);
        // Normally only a feint goes from the wind-up straight back to Idle.
        else if (lastState == CombatState.Windup && next == CombatState.Idle)
        {
            History.Record(ActionKind.Feint);
            feintFrame = Time.frameCount;
        }
        lastState = next;
    }

    private void OnHitReceived(HitResult result, Transform attacker)
    {
        if (result == HitResult.Parried)
        {
            blockPressOpen = true;   // also if the press and the parry fell between two Ticks
            parried = true;
        }
    }
}
