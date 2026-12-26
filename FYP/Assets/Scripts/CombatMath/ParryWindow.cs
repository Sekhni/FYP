using UnityEngine;

/// <summary>
/// Parry timing as pure maths (GDD section 4, "Parry and riposte" and the
/// frame data table). One of these runs per fighter.
///
/// Pressing block opens a parry window of WindowLength seconds. An attack
/// that arrives while it is open can be parried (TryParry), even if block
/// was already let go: a tap is enough. When the window closes without a
/// parry:
///   - block still held -> it simply carries on as a normal block, so
///     holding block is never punished;
///   - block let go     -> a missed parry: MissRecovery seconds in which no
///     new window can open. The miss stamina cost, and keeping the guard
///     down during the recovery, are left to the caller.
/// Starting an attack or a roll while the window is open closes it early
/// (Abandon), by the same rule: a miss if block was let go. Being hit closes
/// it with no miss (CloseWindow), since the hit is punishment enough.
/// Pressing again while a window is open or during miss recovery opens no
/// new window, so mashing block cannot keep a window open.
/// </summary>
public sealed class ParryWindow
{
    // Repeatedly subtracting a frame step from the window length can leave a
    // float remainder of about 1e-8 where 0 is meant (9 steps of 0.02 from
    // 0.18), which would keep the window open one frame too long.
    private const float Epsilon = 1e-5f;

    public float WindowLength { get; }
    public float MissRecovery { get; }

    /// <summary>An attack arriving now can be parried.</summary>
    public bool IsOpen => openLeft > 0f;
    /// <summary>A parry was missed: no new window can open yet.</summary>
    public bool InMissRecovery => recoveryLeft > 0f;
    /// <summary>Seconds of miss recovery left (0 when not recovering).</summary>
    public float MissRecoveryTimeLeft => recoveryLeft;
    /// <summary>
    /// Block is held (between Press and Release). Only used to tell a held
    /// block from a missed tap; read the combat state for "is blocking".
    /// </summary>
    public bool IsHeld { get; private set; }

    private float openLeft;
    private float recoveryLeft;

    public ParryWindow(float windowLength, float missRecovery)
    {
        // A zero-length window could never parry anything, so keep it at least a tiny bit long.
        WindowLength = Mathf.Max(0.0001f, windowLength);
        MissRecovery = Mathf.Max(0f, missRecovery);
    }

    /// <summary>
    /// Block was pressed. Returns true if this opened a parry window (false
    /// while one is already open or during miss recovery; the press still
    /// counts as holding block).
    /// </summary>
    public bool Press()
    {
        IsHeld = true;
        if (IsOpen || InMissRecovery)
            return false;
        openLeft = WindowLength;
        return true;
    }

    /// <summary>Block was let go. An open window stays open until it runs out.</summary>
    public void Release()
    {
        IsHeld = false;
    }

    /// <summary>
    /// An attack the parry can answer has arrived (the caller checks the
    /// direction). Returns true if the window is open: the attack is parried
    /// and the window closes, so one press parries one attack.
    /// </summary>
    public bool TryParry()
    {
        if (!IsOpen)
            return false;
        openLeft = 0f;
        return true;
    }

    /// <summary>
    /// Advance time by 'deltaTime' seconds. Returns true if a parry was
    /// missed during this step (the window ran out with block let go).
    /// </summary>
    public bool Tick(float deltaTime)
    {
        if (deltaTime <= 0f)
            return false;

        if (IsOpen)
        {
            openLeft -= deltaTime;
            if (openLeft > Epsilon)
                return false;

            float overflow = Mathf.Max(0f, -openLeft);   // time of this step after the window closed
            openLeft = 0f;
            if (IsHeld)
                return false;                            // carries on as a normal block

            recoveryLeft = MissRecovery - overflow;
            if (recoveryLeft <= Epsilon)
                recoveryLeft = 0f;
            return true;
        }

        if (InMissRecovery)
        {
            recoveryLeft -= deltaTime;
            if (recoveryLeft <= Epsilon)
                recoveryLeft = 0f;
        }
        return false;
    }

    /// <summary>
    /// The fighter chose to do something else (an attack or a roll): close an
    /// open window early. Returns true if that is a missed parry (block was
    /// let go), which starts the miss recovery, so rolling or attacking is no
    /// free way out of a badly timed tap. Does nothing if no window is open.
    /// </summary>
    public bool Abandon()
    {
        if (!IsOpen)
            return false;
        openLeft = 0f;
        if (IsHeld)
            return false;
        recoveryLeft = MissRecovery;
        return true;
    }

    /// <summary>
    /// Close an open window with no parry and no miss (the fighter was hit).
    /// Keeps any miss recovery and IsHeld.
    /// </summary>
    public void CloseWindow()
    {
        openLeft = 0f;
    }

    /// <summary>
    /// No window and no recovery (CombatStateMachine calls it on a stagger). Keeps
    /// IsHeld, since the block button may still be down.
    /// </summary>
    public void Reset()
    {
        openLeft = 0f;
        recoveryLeft = 0f;
    }
}
