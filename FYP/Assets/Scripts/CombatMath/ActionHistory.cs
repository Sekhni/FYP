using UnityEngine;

/// <summary>A kind of action the enemy AI remembers its opponent doing.</summary>
public enum ActionKind
{
    LightAttack,
    HeavyAttack,
    Block,
    Parry,
    Roll,
    Feint
}

/// <summary>
/// A fighter's last few actions (GDD section 5: the last five player
/// actions), so the enemy AI can spot habits such as repeating one attack.
///
/// Record an attack once its swing is over (the blade is no longer
/// dangerous), not when it starts: a wind-up may still turn into a feint, and
/// until the swing is over the last recorded attack must be the previous one,
/// for an enemy that guards the last-used side. Record a block press once: as
/// a Parry if it parried an attack, otherwise as a Block. A block press or
/// roll that cancels an attack is recorded only as a Feint.
/// </summary>
public sealed class ActionHistory
{
    /// <summary>How many actions are remembered; older ones are forgotten.</summary>
    public const int Capacity = 5;

    private struct Entry
    {
        public ActionKind Kind;
        public GuardDirection Side;
    }

    // Newest first.
    private readonly Entry[] entries = new Entry[Capacity];

    /// <summary>How many actions are remembered now (0 to Capacity).</summary>
    public int Count { get; private set; }

    /// <summary>
    /// Remember an action as the newest one. 'side' is from the point of view
    /// of the fighter doing it, and is only used for attacks.
    /// </summary>
    public void Record(ActionKind kind, GuardDirection side = GuardDirection.Top)
    {
        for (int i = Capacity - 1; i > 0; i--)
            entries[i] = entries[i - 1];
        entries[0] = new Entry { Kind = kind, Side = side };
        Count = Mathf.Min(Count + 1, Capacity);
    }

    /// <summary>Forget everything (a new duel).</summary>
    public void Clear()
    {
        Count = 0;
    }

    /// <summary>The side of the newest attack. Returns false if no attack is remembered.</summary>
    public bool TryGetLastAttackSide(out GuardDirection side)
    {
        for (int i = 0; i < Count; i++)
        {
            if (!IsAttack(entries[i].Kind))
                continue;
            side = entries[i].Side;
            return true;
        }
        side = GuardDirection.Top;
        return false;
    }

    /// <summary>
    /// How many times in a row the same attack (same kind and side) was just
    /// used. 0 if the newest action is not an attack. Light attacks made
    /// without lock-on take turns between Left and Right, so they don't count.
    /// </summary>
    public int RepeatedAttacks()
    {
        if (Count == 0 || !IsAttack(entries[0].Kind))
            return 0;
        int run = 1;
        while (run < Count && entries[run].Kind == entries[0].Kind && entries[run].Side == entries[0].Side)
            run++;
        return run;
    }

    /// <summary>
    /// How much of the memory is this kind of action, 0 to 1. Always out of
    /// Capacity, so one action at the start of a duel is not yet a habit.
    /// </summary>
    public float Share(ActionKind kind)
    {
        int found = 0;
        for (int i = 0; i < Count; i++)
        {
            if (entries[i].Kind == kind)
                found++;
        }
        return (float)found / Capacity;
    }

    private static bool IsAttack(ActionKind kind)
    {
        return kind == ActionKind.LightAttack || kind == ActionKind.HeavyAttack;
    }
}
