using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Player movement, lock-on and input for Blade & Reflex. CombatStateMachine
/// reads the block and attack buttons and the guard direction from here.
/// - W A S D (gamepad: left stick, analogue) move relative to the camera, and
///   the player turns to face the way they are moving (GDD section 3
///   controls). The mouse / right stick turn the camera (LockOnCamera), not
///   the player.
/// - Hold Left Shift (or click the left stick) to run.
/// - Tab (gamepad: click the right stick) locks on to the enemy nearest the
///   middle of the view, and again to let go. While locked on the player
///   always faces the target: W / S walk towards and away from it, A / D
///   strafe around it, and there is no running. The camera then follows the
///   lock, so the mouse / right stick choose the guard direction instead
///   (GDD section 3): a quick mouse flick or a stick push left, right or up
///   sets Guard, which CombatStateMachine uses for blocks and
///   attacks. The lock breaks if the target dies, is disabled, or gets
///   further than lockOnBreakRange away.
/// - Space rolls in the direction you are pressing: relative to the camera,
///   or relative to the target while locked on (forward if nothing is pressed).
///   A roll costs rollStaminaCost (StaminaComponent, if present) and is
///   refused when stamina is empty. Rolling during an attack's wind-up
///   cancels the attack (a feint, CombatStateMachine.TryFeint).
/// - While blocking (right mouse, handled by CombatStateMachine) you can turn
///   (towards the direction you press) but not walk. You can roll out of a block.
/// - The mouse cursor is locked to the game window. Esc frees it, click to lock again.
/// - Speeding up, gravity, the Animator's movement values and the attack step
///   are shared with the enemies (FighterController).
/// - No root motion is used anywhere. The roll is moved by this script: each
///   frame it reads how far through its animation the player is (Animator
///   normalizedTime, which already includes the state's playback speed) and
///   moves the matching share of rollDistance. So the movement always lasts
///   exactly as long as the animation plays, even if you change the clip or
///   its speed. rollProgress describes how the distance is spread over the
///   animation (measured from the clip).
/// </summary>
public class PlayerController : FighterController
{
    [Header("Roll (Space)")]
    [Tooltip("Metres travelled by one roll.")]
    [SerializeField] private float rollDistance = 3.6f;
    [Tooltip("How the roll distance is spread over the roll (x = animation progress 0-1, y = share of distance 0-1). Default is measured from the dive clip.")]
    [SerializeField] private AnimationCurve rollProgress = new AnimationCurve(
        new Keyframe(0f, 0f), new Keyframe(0.25f, 0.27f), new Keyframe(0.5f, 0.68f),
        new Keyframe(0.75f, 0.9f), new Keyframe(1f, 1f));
    [Tooltip("Safety: end the roll after this many seconds even if the animation never reported finishing.")]
    [SerializeField] private float rollFailSafeSeconds = 3f;
    [Tooltip("Stamina a roll costs (GDD frame data: 20). Refused only when stamina is empty.")]
    [SerializeField] private float rollStaminaCost = 20f;

    [Header("Guard direction (while locked on)")]
    [Tooltip("Guard direction at the start.")]
    [SerializeField] private GuardDirection startGuard = GuardDirection.Top;
    [Tooltip("Mouse movement, in pixels, that counts as a flick (left, right or up).")]
    [SerializeField] private float mouseFlickDistance = 40f;
    [Tooltip("A flick must happen within this many seconds of mouse movement; a slower drift is ignored.")]
    [SerializeField] private float mouseFlickTime = 0.15f;
    [Tooltip("How far the right stick must be pushed (0-1) to choose a direction.")]
    [Range(0.2f, 1f)]
    [SerializeField] private float stickGuardThreshold = 0.6f;

    [Header("Turning")]
    [Tooltip("Degrees per second the player turns to face the direction they are moving (not locked on).")]
    [SerializeField] private float freeTurnSpeed = 720f;
    [Tooltip("Lock and hide the mouse cursor while playing.")]
    [SerializeField] private bool lockCursor = true;

    [Header("Lock-on (Tab / right stick click)")]
    [Tooltip("Only targets this close can be locked on to, in metres.")]
    [SerializeField] private float lockOnRange = 15f;
    [Tooltip("The lock breaks when the target gets further away than this, in metres.")]
    [SerializeField] private float lockOnBreakRange = 20f;
    [Tooltip("Only targets within this many degrees of the camera's view direction can be picked.")]
    [Range(10f, 180f)]
    [SerializeField] private float lockOnMaxAngle = 70f;
    [Tooltip("Height above the target's feet that the camera and reticle aim at, in metres.")]
    [SerializeField] private float lockPointHeight = 1.2f;
    [Tooltip("Sideways speed while locked on, in metres per second. The strafe clips travel at 1.05-1.19 m/s.")]
    [SerializeField] private float strafeSpeed = 1.1f;
    [Tooltip("Degrees per second the player turns to keep facing the target.")]
    [SerializeField] private float lockTurnSpeed = 540f;

    [Header("Input")]
    [Tooltip("Gamepad stick values below this are ignored.")]
    [SerializeField] private float stickDeadZone = 0.15f;

    private static readonly int DodgeHash = Animator.StringToHash("Dodge");

    private int cursorLockedFrame = -1;

    private StaminaComponent stamina;
    private GuardDirection guard;
    private Vector2 flickSum;      // mouse movement in the current flick
    private float flickAge;        // seconds since the current flick started
    private bool rolling;
    private bool rollStarted;     // the Dodge animation has begun
    private float rollElapsed;
    private float rollLastProgress;

    // Target choice: one metre of distance counts as much as this many degrees off the view centre.
    private const float DegreesPerMetre = 2f;

    private const string RollTag = "Dodge";     // tag on the Dodge state in PlayerAnimator

    /// <summary>True while a roll is playing.</summary>
    public override bool IsDodging => rolling;

    /// <summary>The body the player is locked on to, or null.</summary>
    public HitBody LockTarget { get; private set; }

    /// <summary>True while locked on to a live target.</summary>
    public bool IsLockedOn => LockTarget != null;

    /// <summary>The point on the target the camera and reticle aim at.</summary>
    public Vector3 LockPoint => LockTarget != null
        ? LockTarget.transform.position + Vector3.up * lockPointHeight
        : transform.position;

    /// <summary>
    /// True if a left click this frame would only take back the mouse (the
    /// cursor is free, or was locked by a click this frame), so it shouldn't
    /// also attack. Valid whichever of this script and CombatStateMachine
    /// updates first.
    /// </summary>
    public bool IsClickForCursor =>
        lockCursor && enabled
        && (Cursor.lockState != CursorLockMode.Locked || cursorLockedFrame == Time.frameCount);

    /// <summary>Raised when the lock-on target changes (null = lock released).</summary>
    public event Action<HitBody> LockTargetChanged;

    /// <summary>
    /// The guard direction (GDD section 3): which side blocks cover and which
    /// side attacks come from. Changed only while locked on.
    /// </summary>
    public override GuardDirection Guard => guard;

    /// <summary>The guard is only chosen while locked on; otherwise light attacks take turns.</summary>
    public override bool AimsAttacks => IsLockedOn;

    // Block / parry button: right mouse button or the gamepad's left bumper.
    public override bool BlockPressed =>
        (Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame)
        || (Gamepad.current != null && Gamepad.current.leftShoulder.wasPressedThisFrame);
    public override bool BlockHeld =>
        (Mouse.current != null && Mouse.current.rightButton.isPressed)
        || (Gamepad.current != null && Gamepad.current.leftShoulder.isPressed);

    // Attack button: left mouse button or the gamepad's West button. A click
    // that only takes back the mouse cursor is not an attack.
    public override bool AttackPressed =>
        (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && !IsClickForCursor)
        || (Gamepad.current != null && Gamepad.current.buttonWest.wasPressedThisFrame);
    public override bool AttackHeld =>
        (Mouse.current != null && Mouse.current.leftButton.isPressed)
        || (Gamepad.current != null && Gamepad.current.buttonWest.isPressed);

    protected override void Awake()
    {
        base.Awake();
        stamina = GetComponent<StaminaComponent>();
        guard = startGuard;
    }

    private void Start()
    {
        if (lockCursor)
            SetCursorLocked(true);
    }

    private void OnValidate()
    {
        // A break range shorter than the pick range would drop every new lock at once.
        lockOnBreakRange = Mathf.Max(lockOnBreakRange, lockOnRange);
    }

    private void Update()
    {
        UpdateCursorLock();
        UpdateLockOn();
        UpdateGuardDirection();

        Vector2 input = ReadMoveInput();   // x = A/D, y = W/S

        // Free: W A S D move relative to the camera (a world direction, length 0-1).
        // Locked on: they move relative to the player, who faces the target.
        Vector3 moveDir = IsLockedOn ? Vector3.zero : CameraRelative(input);

        // ---- Roll ----
        if (rolling)
            UpdateRoll();
        else if (IsRollPressed() && controller.isGrounded
                 // Rolling out of a wind-up is a feint. Keep it before TrySpend: its refund can pay for the roll.
                 && (!IsBusy || combat.TryFeint("roll"))
                 && (stamina == null || stamina.TrySpend(rollStaminaCost, "roll")))
            StartRoll(input);

        // ---- Attack step ----
        UpdateAttackStep();

        // ---- Turn (not mid-attack or mid-roll: you commit to it) ----
        // Free: turn to face the way you are moving. Locked on: face the target.
        if (!IsBusy && !IsDodging)
        {
            if (IsLockedOn)
                TurnTowards(LockTarget.transform.position - transform.position, lockTurnSpeed);
            else
                TurnTowards(moveDir, freeTurnSpeed);
        }

        // ---- Horizontal movement ----
        Vector3 targetVelocity;
        if (IsLockedOn)
        {
            // W/S towards and away from the target, A/D strafe around it, no
            // running. Keep diagonals (W+D) at walking pace, or the blend tree
            // would mix in the run clip.
            Vector2 move = input.sqrMagnitude > 1f ? input.normalized : input;
            float forwardSpeed = move.y < 0f ? walkSpeed * backwardSpeedFactor : walkSpeed;
            targetVelocity = transform.forward * (move.y * forwardSpeed) + transform.right * (move.x * strafeSpeed);
        }
        else
        {
            // Speed up only as far as the player already faces the new
            // direction, so a sharp change of direction turns first instead of
            // briefly sliding backwards or sideways (which would play the
            // walk-back or strafe clips at running speed).
            float facing = moveDir.sqrMagnitude > 0.0001f
                ? Mathf.Clamp01(Vector3.Dot(transform.forward, moveDir.normalized))
                : 0f;
            targetVelocity = moveDir * ((IsRunHeld() ? runSpeed : walkSpeed) * facing);
        }

        MoveAndAnimate(targetVelocity);
    }

    // ---------------------------------------------------------------- Lock-on

    private void UpdateLockOn()
    {
        // Let go of a target that has died, been disabled or destroyed, or
        // moved out of range. (ReferenceEquals: a destroyed target compares
        // equal to null, but the lock still has to be released and announced.)
        if (!ReferenceEquals(LockTarget, null) && !IsValidTarget(LockTarget, lockOnBreakRange))
            SetLockTarget(null);

        if (IsLockOnPressed())
            ToggleLockOn();
    }

    /// <summary>
    /// Lock on to the best target in view, or let go if already locked on.
    /// Returns whether the player is locked on afterwards.
    /// </summary>
    public bool ToggleLockOn()
    {
        SetLockTarget(IsLockedOn ? null : FindLockTarget());
        return IsLockedOn;
    }

    private void SetLockTarget(HitBody target)
    {
        if (ReferenceEquals(target, LockTarget))
            return;
        LockTarget = target;
        // The guard is only chosen, and shown, while locked on, so on unlocking
        // go back to the default guard: blocks and attacks while unlocked use
        // it, and the next lock starts from it.
        if (target == null)
            SetGuard(startGuard);
        LockTargetChanged?.Invoke(target);
    }

    /// <summary>
    /// The valid target closest to the middle of the camera's view, with
    /// distance as a tie-breaker (one metre counts like two degrees).
    /// </summary>
    private HitBody FindLockTarget()
    {
        Camera cam = Camera.main;
        Vector3 viewDir = cam != null ? cam.transform.forward : transform.forward;
        viewDir.y = 0f;
        if (viewDir.sqrMagnitude < 0.0001f)
            viewDir = transform.forward;

        HitBody best = null;
        float bestScore = float.MaxValue;
        foreach (HitBody body in HitBody.All)
        {
            if (!IsValidTarget(body, lockOnRange))
                continue;

            Vector3 to = body.transform.position - transform.position;
            to.y = 0f;
            float angle = Vector3.Angle(viewDir, to);
            if (angle > lockOnMaxAngle)
                continue;

            float score = angle + to.magnitude * DegreesPerMetre;
            if (score < bestScore)
            {
                bestScore = score;
                best = body;
            }
        }
        return best;
    }

    private bool IsValidTarget(HitBody body, float range)
    {
        if (body == null || !body.isActiveAndEnabled || body.transform.IsChildOf(transform))
            return false;
        if (body.Health != null && body.Health.IsDead)
            return false;

        Vector3 to = body.transform.position - transform.position;
        to.y = 0f;
        return to.sqrMagnitude <= range * range;
    }

    // ------------------------------------------------------- Guard direction

    // While locked on, a quick mouse flick or a right-stick push left, right
    // or up picks the guard (GDD section 3; down does nothing). The mouse
    // isn't turning the camera then (LockOnCamera follows the target).
    private void UpdateGuardDirection()
    {
        if (!IsLockedOn)
        {
            flickSum = Vector2.zero;
            return;
        }

        Mouse mouse = Mouse.current;
        if (mouse != null && Cursor.lockState == CursorLockMode.Locked)
        {
            Vector2 delta = mouse.delta.ReadValue();
            if (delta.sqrMagnitude > 0f)
            {
                // Start a new flick if the last movement was too long ago.
                if (flickSum == Vector2.zero || flickAge > mouseFlickTime)
                {
                    flickSum = Vector2.zero;
                    flickAge = 0f;
                }
                flickSum += delta;
                if (GuardMath.TryReadDirection(flickSum, mouseFlickDistance, out GuardDirection flicked))
                {
                    SetGuard(flicked);
                    flickSum = Vector2.zero;
                }
            }
            flickAge += Time.deltaTime;
        }

        Gamepad pad = Gamepad.current;
        if (pad != null && GuardMath.TryReadDirection(pad.rightStick.ReadValue(), stickGuardThreshold, out GuardDirection pushed))
            SetGuard(pushed);
    }

    private void SetGuard(GuardDirection direction)
    {
        if (direction == guard)
            return;
        guard = direction;
        Debug.Log($"[Combat] {name} guard -> {direction}");
    }

    // ------------------------------------------------------------------ Roll

    private void StartRoll(Vector2 input)
    {
        // Face the pressed direction, then roll forward. Free: the direction
        // is relative to the camera. Locked on: relative to the player (W/S =
        // towards/away from the target, A/D = sideways around it).
        if (input.sqrMagnitude > 0.01f)
        {
            Vector3 direction = IsLockedOn
                ? transform.TransformDirection(new Vector3(input.x, 0f, input.y))
                : CameraRelative(input);
            SnapTo(direction);
        }

        rolling = true;
        rollStarted = false;
        rollElapsed = 0f;
        rollLastProgress = 0f;

        if (animator != null)
            animator.SetTrigger(DodgeHash);
    }

    private void UpdateRoll()
    {
        rollElapsed += Time.deltaTime;

        if (TryGetAnimProgress(RollTag, out float t, out bool leaving))
        {
            rollStarted = true;
            MoveAlongCurve(rollProgress, rollDistance, t, ref rollLastProgress);

            // Hand control back as soon as the roll starts blending out.
            if (leaving || t >= 1f)
                EndRoll();
        }
        else if (rollStarted || rollElapsed > rollFailSafeSeconds || animator == null)
        {
            EndRoll();
        }
    }

    private void EndRoll()
    {
        rolling = false;
        if (animator != null)
            animator.ResetTrigger(DodgeHash);
    }

    // ---------------------------------------------------------------- Input

    private Vector2 ReadMoveInput()
    {
        Vector2 input = Vector2.zero;

        Keyboard kb = Keyboard.current;
        if (kb != null)
        {
            input.x = (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
            input.y = (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f);
        }

        Gamepad pad = Gamepad.current;
        if (pad != null)
        {
            // (The right stick turns the camera, or chooses the guard
            // direction while locked on; it never moves the player.)
            Vector2 stick = pad.leftStick.ReadValue();
            if (stick.magnitude > stickDeadZone && stick.sqrMagnitude > input.sqrMagnitude)
                input = stick;
        }

        input.x = Mathf.Clamp(input.x, -1f, 1f);
        input.y = Mathf.Clamp(input.y, -1f, 1f);
        return input;
    }

    private static bool IsRollPressed()
    {
        Keyboard kb = Keyboard.current;
        Gamepad pad = Gamepad.current;
        return (kb != null && kb.spaceKey.wasPressedThisFrame)
            || (pad != null && pad.buttonEast.wasPressedThisFrame);
    }

    private static bool IsLockOnPressed()
    {
        Keyboard kb = Keyboard.current;
        Gamepad pad = Gamepad.current;
        return (kb != null && kb.tabKey.wasPressedThisFrame)
            || (pad != null && pad.rightStickButton.wasPressedThisFrame);
    }

    private static bool IsRunHeld()
    {
        Keyboard kb = Keyboard.current;
        Gamepad pad = Gamepad.current;
        return (kb != null && kb.leftShiftKey.isPressed)
            || (pad != null && pad.leftStickButton.isPressed);
    }

    /// <summary>
    /// W A S D / stick input turned into a flat world direction relative to
    /// the camera (W = away from the camera, D = to its right), length 0-1.
    /// </summary>
    private Vector3 CameraRelative(Vector2 input)
    {
        Camera cam = Camera.main;
        Vector3 forward = cam != null ? cam.transform.forward : transform.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.0001f)
            forward = transform.forward;   // camera looking straight down
        forward.Normalize();
        Vector3 right = new Vector3(forward.z, 0f, -forward.x);

        Vector3 dir = forward * input.y + right * input.x;
        return dir.sqrMagnitude > 1f ? dir.normalized : dir;
    }

    private void UpdateCursorLock()
    {
        if (!lockCursor)
            return;

        Keyboard kb = Keyboard.current;
        Mouse mouse = Mouse.current;

        if (kb != null && kb.escapeKey.wasPressedThisFrame)
        {
            SetCursorLocked(false);
        }
        else if (mouse != null && mouse.leftButton.wasPressedThisFrame
                 && Cursor.lockState != CursorLockMode.Locked)
        {
            SetCursorLocked(true);
            cursorLockedFrame = Time.frameCount;
        }
    }

    // Clicking back into a built game's window after Alt-Tab is also only
    // for taking back the mouse.
    private void OnApplicationFocus(bool hasFocus)
    {
        if (hasFocus)
            cursorLockedFrame = Time.frameCount;
    }

    private static void SetCursorLocked(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }
}
