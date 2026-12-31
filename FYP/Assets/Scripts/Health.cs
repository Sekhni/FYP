using System;
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// Health for anything that can be hit (the player, the enemies and the training dummy),
/// and the place where an incoming attack is resolved. Call TakeHit with the
/// attack; DefenceRules (CombatMath, unit tested) decides the result from
/// the defender's state, read from components on the same GameObject:
///   rolling        FighterController.IsDodging
///   guard          IGuard (CombatStateMachine or TrainingDummy): IsBlocking
///                  and Guard direction; only covers attackers within blockArc
///   stamina        StaminaComponent (none = blocks never break)
///   stagger        PoiseComponent (none = never staggered)
///   parry          IParry (CombatStateMachine): a parry window is open
/// Results: Dodged (nothing), Parried (nothing to this fighter; the
/// attacker's PoiseComponent, on it or a parent, takes the parry's poise
/// damage), Blocked (stamina cost, chip damage, poise only
/// from heavy attacks), or Hit (damage and poise damage; reduced through a
/// wrong-direction guard; full when an empty-stamina guard breaks).
/// Then this applies the damage, on a parry tells IParry (ConsumeParry) and
/// deals the attacker's poise damage, spends the stamina and deals the poise
/// damage (which may stagger), and raises Damaged and HitReceived (with
/// Parried and 0 damage for a parry).
/// The bars are drawn by CombatHud.
/// </summary>
public class Health : MonoBehaviour
{
    [Tooltip("Name shown on the HUD. Empty = the GameObject's name.")]
    [FormerlySerializedAs("barLabel")]
    [SerializeField] private string displayName = "";

    [Header("Health")]
    [SerializeField] private float maxHealth = 100f;
    [Tooltip("Seconds after reaching 0 before health, stamina and poise refill. 0 = never (stays dead).")]
    [SerializeField] private float refillAfterDeath = 2f;

    [Header("Defence")]
    [Tooltip("How wide the guard covers, in degrees. 120 = attacks from the front and front-sides can be blocked, attacks from behind cannot.")]
    [Range(0f, 360f)]
    [SerializeField] private float blockArc = 120f;
    [Tooltip("Block, wrong-guard and stagger rules (GDD section 4). Keep them the same on every fighter.")]
    [SerializeField] private DefenceRules rules = new DefenceRules();

    private IGuard guard;
    private IParry parry;
    private FighterController fighter;
    private StaminaComponent stamina;
    private PoiseComponent poise;
    private float deadTimer;

    // A disabled PoiseComponent doesn't tick, so its stagger never ends: treat it as no poise.
    private bool PoiseActive => poise != null && poise.isActiveAndEnabled;

    public string DisplayName => string.IsNullOrEmpty(displayName) ? name : displayName;
    public float Current { get; private set; }
    public float Max => maxHealth;
    public bool IsDead => Current <= 0f;

    /// <summary>Raised on every hit attempt that isn't ignored.</summary>
    public event Action<HitResult, float> Damaged;
    /// <summary>Like Damaged, but also says who attacked (for knockback and reactions).</summary>
    public event Action<HitResult, Transform> HitReceived;
    public event Action Died;
    public event Action Refilled;

    private void Awake()
    {
        Current = maxHealth;
        guard = GetComponent<IGuard>();
        parry = GetComponent<IParry>();
        fighter = GetComponent<FighterController>();
        stamina = GetComponent<StaminaComponent>();
        poise = GetComponent<PoiseComponent>();
    }

    private void Update()
    {
        if (IsDead && refillAfterDeath > 0f)
        {
            deadTimer += Time.deltaTime;
            if (deadTimer >= refillAfterDeath)
                Refill();
        }
    }

    /// <summary>
    /// Resolve an attack against this fighter and apply the result.
    /// 'attacker' is used for the guard's arc (null = treated as in front).
    /// </summary>
    public HitResult TakeHit(AttackInfo attack, Transform attacker)
    {
        var defender = new DefenderState
        {
            IsDead = IsDead,
            IsDodging = fighter != null && fighter.IsDodging,
            IsBlocking = guard != null && guard.IsBlocking,
            AttackerInFront = IsInFront(attacker),
            Guard = guard != null ? guard.Guard : GuardDirection.Top,
            StaminaEmpty = stamina != null && stamina.IsEmpty,
            IsStaggered = PoiseActive && poise.IsStaggered,
            ParryOpen = parry != null && parry.IsParryOpen,
        };
        HitOutcome outcome = rules.Resolve(attack, defender);
        if (outcome.Result == HitResult.Ignored)
            return outcome.Result;

        Current = Mathf.Max(0f, Current - outcome.Damage);

        string from = attacker != null ? attacker.name : "?";
        string guardText = defender.IsBlocking ? defender.Guard + " guard" : "no guard";
        if (defender.ParryOpen)
            guardText = defender.IsBlocking ? guardText + ", parry window" : $"parry window ({defender.Guard})";
        Debug.Log($"[Health] {name}: {attack.Direction} {(attack.IsHeavy ? "heavy" : "light")} from {from} " +
                  $"vs {guardText} -> {outcome} -> {Current:0}/{maxHealth:0}");

        if (outcome.Result == HitResult.Parried)
        {
            parry.ConsumeParry(attacker);   // closes the window: one press parries one attack
            // The attacker loses poise (and may be staggered) before the events below.
            PoiseComponent attackerPoise = attacker != null ? attacker.GetComponentInParent<PoiseComponent>() : null;
            if (attackerPoise != null && attackerPoise.isActiveAndEnabled)
                attackerPoise.Damage(outcome.AttackerPoiseDamage);
        }

        if (stamina != null && outcome.StaminaCost > 0f)
            stamina.Spend(outcome.StaminaCost, outcome.Result == HitResult.Blocked ? "block" : "wrong guard");
        // Poise before HitReceived, so a reaction already knows the hit staggered.
        if (PoiseActive && !IsDead)
            poise.Damage(outcome.PoiseDamage);

        Damaged?.Invoke(outcome.Result, outcome.Damage);
        HitReceived?.Invoke(outcome.Result, attacker);

        if (IsDead)
        {
            deadTimer = 0f;
            Debug.Log($"[Health] {name} died");
            Died?.Invoke();
        }

        return outcome.Result;
    }

    /// <summary>Full health, stamina and poise (a respawn).</summary>
    public void Refill()
    {
        Current = maxHealth;
        deadTimer = 0f;
        if (stamina != null)
            stamina.Refill();
        if (poise != null)
            poise.Refill();
        Refilled?.Invoke();
    }

    private bool IsInFront(Transform attacker)
    {
        if (attacker == null)
            return true;

        Vector3 toAttacker = attacker.position - transform.position;
        toAttacker.y = 0f;
        if (toAttacker.sqrMagnitude < 0.0001f)
            return true;

        return Vector3.Angle(transform.forward, toAttacker) <= blockArc * 0.5f;
    }
}
