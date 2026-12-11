using UnityEngine;

/// <summary>
/// Poise and stagger as pure maths (GDD section 4). Hits and blocked heavy
/// attacks reduce poise. When it reaches zero the fighter is staggered for
/// StaggerDuration seconds (taking bonus damage, see DefenceRules), then
/// poise resets to full. While staggered, more poise damage is ignored.
/// Outside a stagger, poise regenerates at RegenRate per second once
/// RegenDelay seconds have passed without poise damage (set RegenRate to 0
/// to only reset through a stagger).
/// PoiseComponent runs one of these on a fighter.
/// </summary>
public sealed class PoisePool
{
    public float Max { get; }
    public float RegenRate { get; }
    public float RegenDelay { get; }
    public float StaggerDuration { get; }
    public float Current { get; private set; }
    public bool IsStaggered => staggerLeft > 0f;
    /// <summary>Seconds of stagger left (0 when not staggered).</summary>
    public float StaggerTimeLeft => staggerLeft;

    private float sinceDamage;
    private float staggerLeft;

    public PoisePool(float max, float regenRate, float regenDelay, float staggerDuration)
    {
        Max = Mathf.Max(0f, max);
        RegenRate = Mathf.Max(0f, regenRate);
        RegenDelay = Mathf.Max(0f, regenDelay);
        // A zero-length stagger would never be seen, so keep it at least a tiny bit long.
        StaggerDuration = Mathf.Max(0.0001f, staggerDuration);
        Current = Max;
        sinceDamage = RegenDelay;
    }

    /// <summary>
    /// Take poise damage. Returns true if this breaks poise and starts a
    /// stagger. Ignored while already staggered.
    /// </summary>
    public bool Damage(float amount)
    {
        if (amount <= 0f || IsStaggered)
            return false;

        Current = Mathf.Max(0f, Current - amount);
        sinceDamage = 0f;
        if (Current > 0f)
            return false;

        staggerLeft = StaggerDuration;
        return true;
    }

    /// <summary>
    /// Advance time by 'deltaTime' seconds. Returns true if a stagger ended
    /// during this step (poise is then full again).
    /// </summary>
    public bool Tick(float deltaTime)
    {
        if (deltaTime <= 0f)
            return false;

        if (IsStaggered)
        {
            staggerLeft -= deltaTime;
            if (staggerLeft > 0f)
                return false;
            staggerLeft = 0f;
            Current = Max;
            sinceDamage = RegenDelay;
            return true;
        }

        // Same delayed regen as StaminaPool.Tick: only the time past the delay counts.
        float waitLeft = Mathf.Max(0f, RegenDelay - sinceDamage);
        sinceDamage += deltaTime;
        float regenTime = deltaTime - waitLeft;
        if (regenTime > 0f)
            Current = Mathf.Min(Max, Current + RegenRate * regenTime);
        return false;
    }

    /// <summary>Full poise and no stagger (for a respawn).</summary>
    public void Refill()
    {
        Current = Max;
        staggerLeft = 0f;
        sinceDamage = RegenDelay;
    }
}
