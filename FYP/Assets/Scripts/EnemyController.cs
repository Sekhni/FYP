using UnityEngine;

/// <summary>
/// An enemy's body (GDD section 5): it carries out commands with the same
/// movement, combat, stamina and poise components as the player, but decides
/// nothing itself. EnemyBrain (the enemy AI) gives the commands.
///
/// Always faces its target (the player), except in the middle of an attack.
/// Commands:
///   Approach / Retreat / Stop   keep going until another of the three.
///                Approach runs when far away and stops at closeDistance.
///   Attack       a light attack from one side. Can be refused, like the
///                player's (busy, blocking, or out of stamina). A guard only
///                comes down in the next update, so after LowerGuard try
///                again a frame later.
///   RaiseGuard / LowerGuard     block on one side until lowered. This never
///                opens a parry window, so an enemy doesn't parry by luck.
///   Parry        a tap of block: opens a parry window, and costs stamina and
///                recovery if it parries nothing, as for the player. Lowers
///                a raised guard, or the block would hide the miss.
///   Feint        cancels its own attack during the wind-up.
/// A dead enemy drops its guard, stands still and ignores commands until its
/// Health refills.
/// </summary>
[RequireComponent(typeof(CombatStateMachine))]
[DefaultExecutionOrder(-10)]   // before CombatStateMachine, so each block press is seen for exactly one of its updates
public class EnemyController : FighterController
{
    [Header("Enemy")]
    [Tooltip("Who to fight. Empty = the player.")]
    [SerializeField] private FighterController target;
    [Tooltip("Degrees per second it turns to keep facing its target.")]
    [SerializeField] private float turnSpeed = 360f;
    [Tooltip("Approach stops this close to the target, in metres (centre to centre). A light attack lands from up to about 1.5 m (measured in play).")]
    [SerializeField] private float closeDistance = 1.3f;
    [Tooltip("Approach runs while the target is further away than this, in metres.")]
    [SerializeField] private float runDistance = 5f;

    private enum Move { Stop, Approach, Retreat }

    private Health health;
    private Health targetHealth;
    private Move move = Move.Stop;
    private GuardDirection guard = GuardDirection.Top;
    private bool guardRaised;
    private bool parryRequested;    // Parry was called: press block in the next Update
    private bool blockPressed;

    public override GuardDirection Guard => guard;
    public override bool AimsAttacks => true;
    public override bool BlockPressed => blockPressed;
    public override bool BlockHeld => guardRaised || blockPressed;
    // Attack starts attacks directly, so the attack button is never used.
    public override bool AttackPressed => false;
    public override bool AttackHeld => false;

    public bool IsDead => health != null && health.IsDead;

    /// <summary>Who it fights (null until Start, or if there is no player).</summary>
    public FighterController Target => target;

    /// <summary>There is a target and it is alive.</summary>
    public bool HasTarget => target != null && target.isActiveAndEnabled && (targetHealth == null || !targetHealth.IsDead);

    /// <summary>Metres to the target along the ground (infinite without one).</summary>
    public float DistanceToTarget => target != null ? ToTarget().magnitude : float.PositiveInfinity;

    /// <summary>Degrees between where it faces and the target (0 = straight ahead).</summary>
    public float AngleToTarget => Vector3.Angle(transform.forward, ToTarget());

    /// <summary>Close enough that Approach has stopped (with a little slack).</summary>
    public bool IsClose => DistanceToTarget <= closeDistance + 0.1f;

    protected override void Awake()
    {
        base.Awake();
        health = GetComponent<Health>();
        if (health != null)
            health.Died += OnDied;
    }

    private void Start()
    {
        if (target == null)
            target = FindAnyObjectByType<PlayerController>();
        if (target != null)
            targetHealth = target.GetComponent<Health>();
        else
            Debug.LogWarning($"EnemyController on {name}: no PlayerController found in the scene, so it has nobody to fight.");
    }

    private void OnDestroy()
    {
        if (health != null)
            health.Died -= OnDied;
    }

    private void Update()
    {
        blockPressed = parryRequested;
        parryRequested = false;

        UpdateAttackStep();
        if (!IsBusy && !IsDead)
            TurnTowards(ToTarget(), turnSpeed);
        MoveAndAnimate(TargetVelocity());
    }

    private Vector3 TargetVelocity()
    {
        if (target == null)
            return Vector3.zero;

        float distance = DistanceToTarget;
        switch (move)
        {
            case Move.Approach when distance > closeDistance:
                return transform.forward * (distance > runDistance ? runSpeed : walkSpeed);
            case Move.Retreat:
                return transform.forward * (-walkSpeed * backwardSpeedFactor);
            default:
                return Vector3.zero;
        }
    }

    // --------------------------------------------------------------- Commands

    public void Approach() => SetMove(Move.Approach);
    public void Retreat() => SetMove(Move.Retreat);
    public void Stop() => SetMove(Move.Stop);

    /// <summary>Start a light attack from 'side'. Returns false if it can't attack right now.</summary>
    public bool Attack(GuardDirection side)
    {
        if (IsDead)
            return false;
        GuardDirection before = guard;
        guard = side;   // the attack comes from the guard side
        if (combat.TryLightAttack())
        {
            parryRequested = false;   // a block press now would feint the attack
            return true;
        }
        guard = before;   // refused: a raised guard must stay where it was
        return false;
    }

    /// <summary>Block on 'side' until LowerGuard. If it is busy, the guard goes up when it is free again.</summary>
    public void RaiseGuard(GuardDirection side)
    {
        if (IsDead)
            return;
        guard = side;
        guardRaised = true;
    }

    public void LowerGuard()
    {
        guardRaised = false;
    }

    /// <summary>
    /// Try to parry an attack arriving on 'side'. Returns false if it is busy
    /// (a block press during its own wind-up would be a feint). True only means
    /// that block was tapped: no window opens while still recovering from a
    /// missed parry.
    /// </summary>
    public bool Parry(GuardDirection side)
    {
        if (IsDead || combat.State != CombatState.Idle)
            return false;
        guard = side;
        guardRaised = false;
        parryRequested = true;
        return true;
    }

    /// <summary>Cancel its own attack during the wind-up. Returns false if no attack is winding up.</summary>
    public bool Feint()
    {
        return combat.TryFeint("nothing");
    }

    private void SetMove(Move next)
    {
        move = IsDead ? Move.Stop : next;
    }

    private void OnDied()
    {
        ClearOrders();
    }

    // While disabled nothing updates the pretend buttons, so let go of them.
    private void OnDisable()
    {
        ClearOrders();
    }

    private void ClearOrders()
    {
        move = Move.Stop;
        guardRaised = false;
        parryRequested = false;
        blockPressed = false;
    }

    private Vector3 ToTarget()
    {
        if (target == null)
            return Vector3.zero;
        Vector3 to = target.transform.position - transform.position;
        to.y = 0f;
        return to;
    }
}
