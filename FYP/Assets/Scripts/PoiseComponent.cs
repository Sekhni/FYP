using System;
using UnityEngine;

/// <summary>
/// A fighter's poise and stagger (GDD section 4), shared by the player and
/// enemies. The rules live in PoisePool (CombatMath, unit tested); this
/// component runs one pool in game time and raises StaggerStarted /
/// StaggerEnded. Health applies poise damage; CombatStateMachine and
/// TrainingDummy react to the stagger.
/// </summary>
public class PoiseComponent : MonoBehaviour
{
    [Tooltip("Full poise.")]
    [SerializeField] private float maxPoise = 100f;
    [Tooltip("Poise regained per second, once regenDelay has passed without poise damage. 0 = poise only resets after a stagger.")]
    [SerializeField] private float regenRate = 10f;
    [Tooltip("Seconds without poise damage before poise starts to come back.")]
    [SerializeField] private float regenDelay = 3f;
    [Tooltip("Seconds a fighter is staggered when poise reaches zero.")]
    [SerializeField] private float staggerDuration = 1.5f;
    [SerializeField] private bool logChanges = true;

    private PoisePool pool;

    public float Current => Pool.Current;
    public float Max => Pool.Max;
    public bool IsStaggered => Pool.IsStaggered;

    public event Action StaggerStarted;
    public event Action StaggerEnded;

    // Created on first use, so other components can read it in their own Awake.
    private PoisePool Pool => pool ??= new PoisePool(maxPoise, regenRate, regenDelay, staggerDuration);

    private void Update()
    {
        if (Pool.Tick(Time.deltaTime))
        {
            if (logChanges)
                Debug.Log($"[Poise] {name}: stagger over, poise reset");
            StaggerEnded?.Invoke();
        }
    }

    /// <summary>Take poise damage; staggers the fighter if poise reaches zero.</summary>
    public void Damage(float amount)
    {
        if (amount <= 0f || Pool.IsStaggered)
            return;

        bool broke = Pool.Damage(amount);
        if (logChanges)
            Debug.Log($"[Poise] {name}: -{amount:0.#} -> {Pool.Current:0}/{Pool.Max:0}");
        if (broke)
        {
            if (logChanges)
                Debug.Log($"[Poise] {name}: STAGGERED for {staggerDuration:0.#} s");
            StaggerStarted?.Invoke();
        }
    }

    /// <summary>Full poise and no stagger (for a respawn). Raises StaggerEnded if a stagger is cut short.</summary>
    public void Refill()
    {
        bool wasStaggered = Pool.IsStaggered;
        Pool.Refill();
        if (wasStaggered)
            StaggerEnded?.Invoke();
    }
}
