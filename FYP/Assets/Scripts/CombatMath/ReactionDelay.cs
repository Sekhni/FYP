using System.Collections.Generic;
using UnityEngine;

/// <summary>What an enemy can see its opponent doing. Sides are from the opponent's point of view.</summary>
public struct OpponentView
{
    public PlayerStance Stance;
    /// <summary>The side the guard is held on (also when it is down).</summary>
    public GuardDirection Guard;
    /// <summary>The side of the current attack. Only means something while WindingUp or Striking.</summary>
    public GuardDirection AttackSide;
    /// <summary>The current attack is a heavy one.</summary>
    public bool IsHeavy;

    /// <summary>Doing the same thing, wherever the guard is held.</summary>
    public bool SameAction(OpponentView other)
    {
        return Stance == other.Stance && AttackSide == other.AttackSide && IsHeavy == other.IsHeavy;
    }

    public bool Same(OpponentView other)
    {
        return SameAction(other) && Guard == other.Guard;
    }
}

/// <summary>
/// An enemy's reaction delay (GDD section 5): every change in what the
/// opponent does is only noticed a moment after it happens, so the AI can't
/// answer faster than a person could. Changes are noticed in the order they
/// happened and one per Tick, so a quick feint is still seen as a wind-up
/// first.
/// Times are in seconds on any clock that only goes forward.
/// </summary>
public sealed class ReactionDelay
{
    private struct Change
    {
        public OpponentView View;
        public float StartedAt;
        public float NoticedAt;
    }

    private readonly Queue<Change> waiting = new Queue<Change>();
    private Change newest;   // the last change that happened, noticed or not

    /// <summary>What the enemy believes the opponent is doing.</summary>
    public OpponentView Noticed { get; private set; }

    /// <summary>When the opponent really started doing that (earlier than the enemy noticed it). Moving the guard meanwhile doesn't change it.</summary>
    public float NoticedStart { get; private set; }

    /// <summary>Start again from this view, noticed at once.</summary>
    public void Reset(OpponentView view, float now)
    {
        waiting.Clear();
        newest = new Change { View = view, StartedAt = now, NoticedAt = now };
        Noticed = view;
        NoticedStart = now;
    }

    /// <summary>Tell it what the opponent is really doing now. A change will be noticed 'delay' seconds later.</summary>
    public void Observe(OpponentView view, float now, float delay)
    {
        if (view.Same(newest.View))
            return;
        // Never before an earlier change, even if this delay is shorter.
        float noticedAt = Mathf.Max(now + Mathf.Max(0f, delay), newest.NoticedAt);
        float startedAt = view.SameAction(newest.View) ? newest.StartedAt : now;
        newest = new Change { View = view, StartedAt = startedAt, NoticedAt = noticedAt };
        waiting.Enqueue(newest);
    }

    /// <summary>Notice the next change if its delay is over. Returns true if there was one. Call once every frame.</summary>
    public bool Tick(float now)
    {
        if (waiting.Count == 0 || waiting.Peek().NoticedAt > now)
            return false;
        Change change = waiting.Dequeue();
        Noticed = change.View;
        NoticedStart = change.StartedAt;
        return true;
    }
}
