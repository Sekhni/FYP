using UnityEngine;

/// <summary>
/// Riposte timing as pure maths (GDD section 4, "Parry and riposte"). One of
/// these runs per fighter that can parry.
///
/// A successful parry opens the window for Length seconds (Open). The first
/// light attack started while it is open is the riposte and uses it up
/// (TryUse), so one parry gives one riposte. Another parry starts the window
/// again from full. Close ends it unused (the fighter was hit or staggered).
/// What a riposte does (the damage multiplier) is left to the caller.
/// </summary>
public sealed class RiposteWindow
{
    // Same reason as in ParryWindow: repeated frame steps can leave a tiny
    // float remainder where 0 is meant.
    private const float Epsilon = 1e-5f;

    public float Length { get; }
    /// <summary>A light attack started now is a riposte.</summary>
    public bool IsOpen => timeLeft > 0f;
    /// <summary>Seconds left to start the riposte (0 when closed).</summary>
    public float TimeLeft => timeLeft;

    private float timeLeft;

    /// <summary>A length of 0 (or less) turns ripostes off.</summary>
    public RiposteWindow(float length)
    {
        Length = Mathf.Max(0f, length);
    }

    /// <summary>An attack was parried: open the window, or restart it if it is already open.</summary>
    public void Open()
    {
        timeLeft = Length;
    }

    /// <summary>A light attack starts. Returns true if it is a riposte, and closes the window.</summary>
    public bool TryUse()
    {
        bool open = IsOpen;
        timeLeft = 0f;
        return open;
    }

    /// <summary>Close the window with no riposte.</summary>
    public void Close()
    {
        timeLeft = 0f;
    }

    /// <summary>Advance time by 'deltaTime' seconds. Returns true if the window ran out during this step.</summary>
    public bool Tick(float deltaTime)
    {
        if (deltaTime <= 0f || !IsOpen)
            return false;
        timeLeft -= deltaTime;
        if (timeLeft > Epsilon)
            return false;
        timeLeft = 0f;
        return true;
    }
}
