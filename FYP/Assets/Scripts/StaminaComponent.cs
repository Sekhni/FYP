using UnityEngine;

/// <summary>
/// A fighter's stamina (GDD section 4), shared by the player and enemies.
/// The rules live in StaminaPool (CombatMath, unit tested); this component
/// runs one pool in game time and reports changes.
///   - Attacks and rolls pay with TrySpend: refused only when stamina is
///     empty (CombatStateMachine, PlayerController, TrainingDummy).
///   - Blocks (decided by Health / DefenceRules) and missed parries
///     (CombatStateMachine) pay with Spend, which is never refused.
///   - A feint returns part of its attack's cost with GiveBack
///     (CombatStateMachine); so does a winded enemy's second wind
///     (EnemyBrain).
///   - Stamina only comes back while the fighter isn't acting (IActing on
///     the same object: CombatStateMachine or TrainingDummy), so attacking,
///     blocking or rolling holds it where it is.
/// </summary>
public class StaminaComponent : MonoBehaviour
{
    [Tooltip("Full stamina.")]
    [SerializeField] private float maxStamina = 100f;
    [Tooltip("Stamina regained per second while idle or walking, once regenDelay has passed.")]
    [SerializeField] private float regenRate = 15f;
    [Tooltip("Seconds without spending or acting before stamina starts to come back.")]
    [SerializeField] private float regenDelay = 0.8f;
    [SerializeField] private bool logChanges = true;

    private StaminaPool pool;
    private IActing actor;

    public float Current => Pool.Current;
    public float Max => Pool.Max;
    public bool IsEmpty => Pool.IsEmpty;

    // Created on first use, so other components can spend in their own Awake.
    private StaminaPool Pool => pool ??= new StaminaPool(maxStamina, regenRate, regenDelay);

    private void Awake()
    {
        actor = GetComponent<IActing>();
    }

    private void Update()
    {
        bool acting = actor != null && actor.IsActing;
        Pool.Tick(Time.deltaTime, canRegenerate: !acting);
    }

    /// <summary>Pay for an action. False (nothing spent) if stamina is already empty.</summary>
    public bool TrySpend(float cost, string reason)
    {
        if (!Pool.TrySpend(cost))
        {
            if (logChanges)
                Debug.Log($"[Stamina] {name}: no stamina for {reason}");
            return false;
        }
        Report(cost, reason);
        return true;
    }

    /// <summary>Spend whatever is left (blocks and missed parries), stopping at zero.</summary>
    public void Spend(float cost, string reason)
    {
        if (cost <= 0f)
            return;
        bool wasEmpty = Pool.IsEmpty;
        Pool.Spend(cost);
        Report(cost, reason, wasEmpty);
    }

    /// <summary>Return part of what an action cost (a feint, or a winded enemy's second wind). Doesn't restart the regen delay.</summary>
    public void GiveBack(float amount, string reason)
    {
        if (amount <= 0f)
            return;
        Pool.GiveBack(amount);
        if (logChanges)
            Debug.Log($"[Stamina] {name}: +{amount:0.#} ({reason}) -> {Pool.Current:0}/{Pool.Max:0}");
    }

    public void Refill()
    {
        Pool.Refill();
    }

    private void Report(float cost, string reason, bool wasEmpty = false)
    {
        if (logChanges)
            Debug.Log($"[Stamina] {name}: -{cost:0.#} ({reason}) -> {Pool.Current:0}/{Pool.Max:0}");
        if (logChanges && Pool.IsEmpty && !wasEmpty)
            Debug.Log($"[Stamina] {name}: empty");
    }
}
