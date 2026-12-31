using UnityEngine;

/// <summary>
/// Stamina as pure maths (GDD section 4): actions spend it, and it
/// regenerates at RegenRate per second once RegenDelay seconds have passed
/// without spending and without acting (only while idle or walking; see
/// Tick). An action is allowed while there is any stamina left,
/// even if it costs more than what is left (stamina then stops at zero); at
/// zero the fighter can't attack or dodge, and a block breaks.
/// StaminaComponent runs one of these on a fighter.
/// </summary>
public sealed class StaminaPool
{
    public float Max { get; }
    public float RegenRate { get; }
    public float RegenDelay { get; }
    public float Current { get; private set; }
    public bool IsEmpty => Current <= 0f;

    private float sinceSpend;

    public StaminaPool(float max, float regenRate, float regenDelay)
    {
        Max = Mathf.Max(0f, max);
        RegenRate = Mathf.Max(0f, regenRate);
        RegenDelay = Mathf.Max(0f, regenDelay);
        Current = Max;
        sinceSpend = RegenDelay;   // a full pool has nothing to wait for
    }

    /// <summary>
    /// Pay for an action. Fails (and spends nothing) only when stamina is
    /// already empty; otherwise spends 'cost', stopping at zero.
    /// </summary>
    public bool TrySpend(float cost)
    {
        if (IsEmpty)
            return false;
        Spend(cost);
        return true;
    }

    /// <summary>Spend 'cost' whatever is left (blocks and missed parries use this), stopping at zero. Restarts the regen delay.</summary>
    public void Spend(float cost)
    {
        if (cost <= 0f)
            return;
        Current = Mathf.Max(0f, Current - cost);
        sinceSpend = 0f;
    }

    /// <summary>Return part of an earlier cost (a feint, or a winded enemy's second wind), stopping at Max. Doesn't restart the regen delay.</summary>
    public void GiveBack(float amount)
    {
        if (amount <= 0f)
            return;
        Current = Mathf.Min(Max, Current + amount);
    }

    /// <summary>
    /// Advance time by 'deltaTime' seconds. 'canRegenerate' is false while
    /// the fighter is acting (attacking, blocking, rolling, stunned or
    /// staggered): stamina then doesn't come back, and the RegenDelay wait
    /// starts again once the action is over.
    /// </summary>
    public void Tick(float deltaTime, bool canRegenerate = true)
    {
        if (deltaTime <= 0f)
            return;
        if (!canRegenerate)
        {
            sinceSpend = 0f;
            return;
        }

        // Only the part of this step after the delay runs out regenerates, so
        // the result doesn't depend on the frame rate.
        float waitLeft = Mathf.Max(0f, RegenDelay - sinceSpend);
        sinceSpend += deltaTime;
        float regenTime = deltaTime - waitLeft;
        if (regenTime > 0f)
            Current = Mathf.Min(Max, Current + RegenRate * regenTime);
    }

    public void Refill()
    {
        Current = Max;
        sinceSpend = RegenDelay;
    }
}
