using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// What the player and the enemies have in common when it comes to moving,
/// so both follow the same rules (GDD section 9). PlayerController fills it
/// in from the keyboard, mouse and gamepad; EnemyController from commands
/// given by the enemy AI.
///
/// - Orders for CombatStateMachine (same object): the guard direction and
///   the block and attack buttons. For an enemy these are pretend buttons.
/// - Movement: speed builds up and falls off over a short time, gravity, and
///   the Animator's "MoveX" / "MoveZ" floats (the real ground velocity in
///   metres per second, sideways and forward), which drive the 2D Locomotion
///   blend tree. A fighter stands still while attacking, blocking or dodging.
/// - The step forward during an attack. It is moved here in script, not by
///   root motion: the distance is set in metres, and the curve says how it is
///   spread over the animation (measured from the clips).
/// - While standing still, the idle clip changes now and then.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public abstract class FighterController : MonoBehaviour
{
    [Header("Movement (match the clip speeds to avoid foot sliding)")]
    [Tooltip("Metres per second. The Walk clip travels at about 1.43 m/s.")]
    [SerializeField] protected float walkSpeed = 1.43f;
    [Tooltip("Metres per second. The Run clip travels at about 3.95 m/s.")]
    [SerializeField] protected float runSpeed = 3.95f;
    [Tooltip("Speed walking backward while facing an opponent, as a fraction of walk speed. No running backward. " +
             "The walk-back clip travels at about 1.09 m/s (0.76 of walk speed).")]
    [Range(0.3f, 1f)]
    [SerializeField] protected float backwardSpeedFactor = 0.8f;
    [Tooltip("Smoothing time in seconds while speeding up or turning (almost complete after about 2.5 times this). Larger values feel slippery.")]
    [SerializeField] private float accelerationTime = 0.08f;
    [Tooltip("Smoothing time in seconds while slowing down (almost complete after about 2.5 times this). Larger values feel slippery.")]
    [SerializeField] private float decelerationTime = 0.04f;
    [SerializeField] private float gravity = -20f;

    [Header("Attacks")]
    [Tooltip("Metres each light swing steps forward (it leaves the swing at ~0.7 of the clip, so about 93% of this is covered). The light clips swing in place, so keep this small. 0 = attack in place.")]
    [SerializeField] private float lightAttackDistance = 0.3f;
    [Tooltip("Metres the heavy attack lunges forward over the whole swing. 0 = attack in place.")]
    [FormerlySerializedAs("attackDistance")]
    [SerializeField] private float heavyAttackDistance = 1f;
    [Tooltip("How the attack distance is spread over the swing (x = animation progress 0-1, y = share of distance 0-1). Shared by the light and heavy attacks; the default is measured from the heavy attack clip.")]
    [SerializeField] private AnimationCurve attackProgress = new AnimationCurve(
        new Keyframe(0f, 0f), new Keyframe(0.23f, 0.17f), new Keyframe(0.40f, 0.51f),
        new Keyframe(0.52f, 0.68f), new Keyframe(0.72f, 0.94f), new Keyframe(1f, 1f));

    [Header("Idle variety")]
    [Tooltip("Number of idle clips in the Animator's 'Idle Variants' blend tree.")]
    [SerializeField] private int idleVariants = 4;
    [Tooltip("Shortest and longest time, in seconds, standing still before the idle changes.")]
    [SerializeField] private Vector2 idleChangeInterval = new Vector2(6f, 12f);
    [Tooltip("Seconds the cross-fade to the next idle takes (roughly).")]
    [SerializeField] private float idleBlendTime = 0.6f;

    [Header("References (auto-filled if left empty)")]
    [SerializeField] protected Animator animator;

    private static readonly int SpeedHash = Animator.StringToHash("Speed");
    private static readonly int MoveXHash = Animator.StringToHash("MoveX");
    private static readonly int MoveZHash = Animator.StringToHash("MoveZ");
    private static readonly int IdleVariantHash = Animator.StringToHash("IdleVariant");

    private const string AttackTag = "Attack";  // tag on every attack state (Attack_Light_Left / _Right / _Top, Attack_Heavy)

    protected CharacterController controller;
    protected CombatStateMachine combat;

    private Vector3 horizontalVelocity;
    private Vector3 velocitySmoothing;
    private float verticalVelocity;
    private float yaw;
    private float attackLastTime;
    private float attackLastProgress;
    private int idleVariant;
    private float idleTimer;

    // ------------------------------------------- Orders for CombatStateMachine

    /// <summary>The guard direction (GDD section 3): which side blocks cover and which side attacks come from.</summary>
    public abstract GuardDirection Guard { get; }

    /// <summary>True if light attacks come from the Guard side; false if they take turns (the player without lock-on).</summary>
    public abstract bool AimsAttacks { get; }

    /// <summary>The block button went down this frame (also opens a parry window, or feints a wind-up).</summary>
    public abstract bool BlockPressed { get; }

    /// <summary>The block button is down.</summary>
    public abstract bool BlockHeld { get; }

    /// <summary>The attack button went down this frame.</summary>
    public abstract bool AttackPressed { get; }

    /// <summary>The attack button is down.</summary>
    public abstract bool AttackHeld { get; }

    // ------------------------------------------------------------------ State

    /// <summary>True while dodging: attacks pass through. Only the player can dodge.</summary>
    public virtual bool IsDodging => false;

    /// <summary>Current horizontal speed in metres per second.</summary>
    public float CurrentSpeed => horizontalVelocity.magnitude;

    /// <summary>True while running (faster than walking pace). Running costs no stamina, but stamina doesn't regenerate meanwhile.</summary>
    public bool IsRunning => horizontalVelocity.sqrMagnitude > walkSpeed * walkSpeed * 1.1f * 1.1f;

    /// <summary>True while attacking, stunned or staggered (not free to move).</summary>
    protected bool IsBusy => combat != null && !combat.CanMove;
    protected bool IsBlocking => combat != null && combat.IsBlocking;

    protected virtual void Awake()
    {
        controller = GetComponent<CharacterController>();
        combat = GetComponent<CombatStateMachine>();

        if (animator == null)
            animator = GetComponentInChildren<Animator>();

        yaw = transform.eulerAngles.y;

        // All movement comes from this script, never from the clips.
        if (animator != null)
            animator.applyRootMotion = false;
    }

    // --------------------------------------------------------------- Movement

    /// <summary>Turn towards a flat world direction, at most 'degreesPerSecond'. A zero direction changes nothing.</summary>
    protected void TurnTowards(Vector3 direction, float degreesPerSecond)
    {
        direction.y = 0f;
        if (direction.sqrMagnitude <= 0.0001f)
            return;
        float targetYaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
        yaw = Mathf.MoveTowardsAngle(yaw, targetYaw, degreesPerSecond * Time.deltaTime);
        transform.rotation = Quaternion.Euler(0f, yaw, 0f);
    }

    /// <summary>Face a flat world direction at once.</summary>
    protected void SnapTo(Vector3 direction)
    {
        yaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
        transform.rotation = Quaternion.Euler(0f, yaw, 0f);
    }

    /// <summary>
    /// Move for this frame, speeding up or slowing down towards
    /// 'targetVelocity' (flat, metres per second), and drive the Animator
    /// with the result. Call once every frame.
    /// </summary>
    protected void MoveAndAnimate(Vector3 targetVelocity)
    {
        if (IsBusy || IsDodging || IsBlocking)
        {
            // Stop at once: rolls and attacks have their own timed movement,
            // and blocking holds you in place.
            horizontalVelocity = Vector3.zero;
            velocitySmoothing = Vector3.zero;
        }
        else
        {
            bool speedingUp = targetVelocity.sqrMagnitude > horizontalVelocity.sqrMagnitude;
            float smoothTime = speedingUp ? accelerationTime : decelerationTime;
            horizontalVelocity = Vector3.SmoothDamp(
                horizontalVelocity, targetVelocity, ref velocitySmoothing, smoothTime);
        }

        // ---- Gravity ----
        if (controller.isGrounded && verticalVelocity < 0f)
            verticalVelocity = -2f;
        verticalVelocity += gravity * Time.deltaTime;

        Vector3 velocity = horizontalVelocity;
        velocity.y = verticalVelocity;
        controller.Move(velocity * Time.deltaTime);

        // ---- Drive the animator with the real ground velocity ----
        if (animator != null)
        {
            Vector3 local = transform.InverseTransformDirection(horizontalVelocity);
            animator.SetFloat(SpeedHash, horizontalVelocity.magnitude, 0.05f, Time.deltaTime);
            animator.SetFloat(MoveXHash, local.x, 0.05f, Time.deltaTime);
            animator.SetFloat(MoveZHash, local.z, 0.05f, Time.deltaTime);
            UpdateIdleVariant();
        }
    }

    // While standing still, every few seconds drift to a neighbouring idle
    // clip (the 1D 'Idle Variants' blend tree cross-fades between neighbours).
    private void UpdateIdleVariant()
    {
        bool standingStill = horizontalVelocity.sqrMagnitude < 0.01f && !IsBusy && !IsDodging && !IsBlocking;
        if (standingStill && idleVariants > 1)
        {
            idleTimer -= Time.deltaTime;
            if (idleTimer <= 0f)
            {
                int step = Random.value < 0.5f ? -1 : 1;
                if (idleVariant + step < 0 || idleVariant + step >= idleVariants)
                    step = -step;
                idleVariant += step;
                idleTimer = Random.Range(idleChangeInterval.x, idleChangeInterval.y);
            }
        }
        else
        {
            idleTimer = Random.Range(idleChangeInterval.x, idleChangeInterval.y);
        }

        animator.SetFloat(IdleVariantHash, idleVariant, idleBlendTime * 0.5f, Time.deltaTime);
    }

    // ------------------------------------------------------------ Attack step

    /// <summary>Step forward with the current attack. Call once every frame, before MoveAndAnimate.</summary>
    protected void UpdateAttackStep()
    {
        float attackDistance = combat != null && !combat.IsHeavyAttack ? lightAttackDistance : heavyAttackDistance;
        if (!IsBusy || attackDistance <= 0f
            || !TryGetAnimProgress(AttackTag, out float t, out bool leaving))
        {
            attackLastTime = 0f;
            attackLastProgress = 0f;
            return;
        }

        // The previous swing is still blending out and the new one hasn't
        // started in the Animator yet (a fast chained tap): don't move on the
        // old swing's progress, or the fighter would jump forward.
        if (leaving)
            return;

        // A new swing started (chained attack): measure from zero again.
        if (t < attackLastTime)
            attackLastProgress = 0f;
        attackLastTime = t;

        MoveAlongCurve(attackProgress, attackDistance, t, ref attackLastProgress);
    }

    /// <summary>
    /// Moves forward by the part of 'distance' covered since last frame,
    /// according to how far through the animation we are.
    /// </summary>
    protected void MoveAlongCurve(AnimationCurve curve, float distance, float t, ref float lastProgress)
    {
        float progress = curve.Evaluate(Mathf.Clamp01(t));
        float step = (progress - lastProgress) * distance;
        lastProgress = progress;

        if (Mathf.Abs(step) > 0f)
            controller.Move(transform.forward * step);
    }

    /// <summary>
    /// How far (0-1) the state with this tag has played. Uses the Animator's own
    /// clock, so it already accounts for clip length and playback speed.
    /// 'leaving' is true while that state is blending out to another state.
    /// </summary>
    protected bool TryGetAnimProgress(string tag, out float t, out bool leaving)
    {
        t = 0f;
        leaving = false;
        if (animator == null)
            return false;

        AnimatorStateInfo current = animator.GetCurrentAnimatorStateInfo(0);
        bool inTransition = animator.IsInTransition(0);

        if (inTransition)
        {
            AnimatorStateInfo next = animator.GetNextAnimatorStateInfo(0);
            if (next.IsTag(tag))
            {
                t = next.normalizedTime;      // blending in
                return true;
            }
        }

        if (current.IsTag(tag))
        {
            t = current.normalizedTime;
            leaving = inTransition;           // blending out
            return true;
        }

        return false;
    }
}
