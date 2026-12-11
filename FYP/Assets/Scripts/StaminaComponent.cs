using UnityEngine;

/// <summary>
/// A fighter's stamina (GDD section 4), shared by the player and enemies.
/// The rules live in StaminaPool (CombatMath, unit tested); this component
/// runs one pool in game time and reports changes.
///   - Attacks and rolls pay with TrySpend: refused only when stamina is
///     empty (CombatStateMachine, PlayerController, TrainingDummy).
///   - Blocks pay with Spend, decided by Health / DefenceRules.
/// </summary>
public class StaminaComponent : MonoBehaviour
{
    [Tooltip("Full stamina.")]
    [SerializeField] private float maxStamina = 100f;
    [Tooltip("Stamina regained per second, once regenDelay has passed without spending.")]
    [SerializeField] private float regenRate = 25f;
    [Tooltip("Seconds without spending before stamina starts to come back.")]
    [SerializeField] private float regenDelay = 0.8f;
    [SerializeField] private bool logChanges = true;

    private StaminaPool pool;

    public float Current => Pool.Current;
    public float Max => Pool.Max;
    public bool IsEmpty => Pool.IsEmpty;

    // Created on first use, so other components can spend in their own Awake.
    private StaminaPool Pool => pool ??= new StaminaPool(maxStamina, regenRate, regenDelay);

    private void Update()
    {
        Pool.Tick(Time.deltaTime);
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

    /// <summary>Spend whatever is left (blocks), stopping at zero.</summary>
    public void Spend(float cost, string reason)
    {
        if (cost <= 0f)
            return;
        bool wasEmpty = Pool.IsEmpty;
        Pool.Spend(cost);
        Report(cost, reason, wasEmpty);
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
