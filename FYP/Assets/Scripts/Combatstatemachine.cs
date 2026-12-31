using System;
using UnityEngine;

public enum CombatState
{
    Idle,
    Windup,     // attack started, blade not dangerous yet
    Active,     // blade can hit (hit maths runs only in this state)
    Recovery,   // swing finished, fighter is vulnerable
    Stunned,    // just got hit (flinching) or parried (reeling): can't act
    Staggered   // poise broken (GDD section 4): can't act or block, takes bonus damage
}

/// <summary>
/// Combat state machine for Blade & Reflex, shared by the player and the
/// enemies. A FighterController on the same object says which buttons are
/// pressed and where the guard is: PlayerController reads the real ones,
/// EnemyController turns commands into pretend ones (and starts its attacks
/// with TryLightAttack).
/// Attacks (left mouse button, gamepad: West / Square / X):
///   Tap  -> light attack, decided when the button is released. Locked on,
///           the guard direction (FighterController.Guard; GDD section 3)
///           picks the swing; not locked on, swings take turns through
///           freeSwingOrder (Left, Right) so each click shows a new one. The
///           Animator gets the side in "AttackIndex" (0 Left, 1 Right, 2 Top)
///           with the "AttackLight" trigger.
///   Hold -> heavy attack once held for heavyHoldTime: slower, more damage and
///           poise damage ("AttackHeavy"; one animation for every direction).
/// Every attack keeps the side it started with (AttackDirection): the light
/// attack's side above, or the guard direction for a heavy. Each attack
/// costs stamina (StaminaComponent, if present): refused only when stamina
/// is empty.
/// Hold right mouse button (gamepad: left bumper) to block in the guard
/// direction. You can't attack while blocking, and rolling (PlayerController)
/// drops the block. Health decides what a block stops (DefenceRules).
/// Parry: every block press made while idle and not rolling opens a parry window
/// (ParryWindow: parryWindowLength, a tap is enough). An attack that arrives
/// inside it, on the guarded side, is Parried (DefenceRules): no damage or
/// stamina, and the attacker loses poise. Holding block through the window
/// is a normal block; a tap that parried nothing is a miss, even if an attack
/// or roll cut it short: it costs parryMissStaminaCost, and neither block nor
/// parry works for parryMissRecovery. Getting hit during the window is not a
/// miss.
/// Riposte: a parry opens a riposte window (RiposteWindow: riposteWindowLength).
/// The next light attack started inside it deals riposteDamageMultiplier times
/// its damage, and uses the window up even if it misses or is blocked. A heavy
/// attack or a roll neither gets the bonus nor uses it up; getting hit loses it.
/// Feint: pressing block or roll during an attack's Windup cancels it
/// (TryFeint) and gives back feintRefundShare of its stamina. Block goes up at
/// once if held (unless still recovering from a missed parry), but that press opens no parry window, so tapping block to
/// feint is never a missed parry. No new attack can start for feintRecovery.
/// Feinting a riposte does not give the riposte window back.
/// Three Animation Events on every attack clip move the state forward:
///     ActiveStart  ->  Active
///     ActiveEnd    ->  Recovery
///     AttackEnd    ->  Idle
/// The events must be on a clip played by the Animator that sits on the same
/// GameObject as this script (the Player root).
///
/// Getting hit (needs a Health component on the same object):
///   Hit     -> Stunned for stunTime: a hit reaction plays (one of several,
///              picked at random through "HitVariant"), any attack in
///              progress is cancelled, and you slide back knockbackDistance.
///   Blocked -> a block reaction plays (random, "BlockHitVariant") and you
///              slide back a little; you keep your guard.
///   Dodged  -> nothing.
/// Being parried -> Stunned for parriedReelTime, guard down, so the opponent's
///              riposte can land. If the parry also broke poise, the stagger
///              comes first and the rest of the reel follows it. The riposte
///              (or any other hit) ends the reel early.
/// Poise broken (PoiseComponent) -> Staggered until the stagger ends: like a
/// stun but longer, and set by PoiseComponent rather than stunTime.
///
/// Hits: while the state is Active, HitCalculator (same object) sweeps the
/// blade against every HitBody's capsules. When it reports a target, that
/// target's Health resolves the attack. Each target can be hit once per swing.
/// </summary>
public class CombatStateMachine : MonoBehaviour, IGuard, IActing, IParry, IAttacker
{
    [Header("References (auto-filled if left empty)")]
    [SerializeField] private Animator animator;

    [Header("Light attack (tap)")]
    [Tooltip("Damage dealt when a light attack's blade touches a target (before its guard or dodge is applied).")]
    [SerializeField] private float attackDamage = 20f;
    [Tooltip("Poise damage dealt by a light attack that lands.")]
    [SerializeField] private float lightPoiseDamage = 15f;
    [Tooltip("Stamina a light attack costs (GDD frame data: 15).")]
    [SerializeField] private float lightStaminaCost = 15f;

    [Header("Heavy attack (hold)")]
    [Tooltip("Damage dealt when the heavy attack's blade touches a target.")]
    [SerializeField] private float heavyDamage = 35f;
    [Tooltip("Poise damage dealt by a heavy attack that lands (blocked: a share of it, see DefenceRules).")]
    [SerializeField] private float heavyPoiseDamage = 40f;
    [Tooltip("Stamina a heavy attack costs (GDD frame data: 30).")]
    [SerializeField] private float heavyStaminaCost = 30f;
    [Tooltip("Seconds the attack button must be held for a heavy attack. A shorter press is a light attack.")]
    [SerializeField] private float heavyHoldTime = 0.25f;

    [Header("Light swings while not locked on")]
    [Tooltip("Not locked on, light attacks take turns through these sides, so each click shows a different swing. Locked on, the guard direction picks the side instead. (Top currently shows the Right swing; see AnimationVarietySetup.)")]
    [SerializeField] private GuardDirection[] freeSwingOrder = { GuardDirection.Left, GuardDirection.Right };

    [Header("Parry")]
    [Tooltip("Seconds each block press keeps the parry window open (GDD section 4: 0.18).")]
    [SerializeField] private float parryWindowLength = 0.18f;
    [Tooltip("Seconds after a missed parry (block tapped, nothing parried) before you can block or parry again (GDD: 0.4).")]
    [SerializeField] private float parryMissRecovery = 0.4f;
    [Tooltip("Stamina a missed parry costs (GDD frame data: 10).")]
    [SerializeField] private float parryMissStaminaCost = 10f;

    [Tooltip("Seconds this fighter reels, guard down, when its attack is parried. Keep it longer than the riposte window (1.2) plus the time a light attack takes to land (about 0.5), so no riposte is blocked.")]
    [SerializeField] private float parriedReelTime = 1.8f;

    [Header("Riposte")]
    [Tooltip("Seconds after a parry in which the next light attack is a riposte (GDD section 4: 1.2). 0 = no ripostes.")]
    [SerializeField] private float riposteWindowLength = 1.2f;
    [Tooltip("A riposte deals this many times the light attack's damage (GDD section 4: 2). Poise damage is not changed.")]
    [SerializeField] private float riposteDamageMultiplier = 2f;

    [Header("Feint")]
    [Tooltip("Share of an attack's stamina given back when it is cancelled during its wind-up (GDD section 4: a feint costs half, so 0.5).")]
    [Range(0f, 1f)]
    [SerializeField] private float feintRefundShare = 0.5f;
    [Tooltip("Seconds after a feint before a new attack can start; block, parry and roll work at once (GDD frame data: 0.2). Keep it above the Animator's 0.15 s feint blend, or the cancelled swing's Animation Events could reach the next attack.")]
    [Min(0.16f)]
    [SerializeField] private float feintRecovery = 0.2f;

    [Header("Reaction variety")]
    [Tooltip("Number of hit-reaction clips in the Animator's HitReact blend tree.")]
    [SerializeField] private int hitVariants = 2;
    [Tooltip("Number of block-reaction clips in the Animator's BlockImpact blend tree.")]
    [SerializeField] private int blockHitVariants = 2;

    [Header("Getting hit")]
    [Tooltip("Seconds you can't move, attack, block or roll after being hit.")]
    [SerializeField] private float stunTime = 0.6f;
    [Tooltip("Metres pushed back by a hit that lands.")]
    [SerializeField] private float knockbackDistance = 0.6f;
    [Tooltip("Metres pushed back by a blocked hit.")]
    [SerializeField] private float blockKnockbackDistance = 0.25f;
    [Tooltip("Seconds the push-back takes.")]
    [SerializeField] private float knockbackTime = 0.15f;

    [Header("Safety")]
    [Tooltip("If an attack never reaches Idle (for example a missing Animation Event), force Idle after this many seconds.")]
    [SerializeField] private float failSafeSeconds = 2f;

    [Header("Debug")]
    [SerializeField] private bool logStateChanges = true;

    private static readonly int AttackLightHash = Animator.StringToHash("AttackLight");
    private static readonly int AttackHeavyHash = Animator.StringToHash("AttackHeavy");
    private static readonly int AttackIndexHash = Animator.StringToHash("AttackIndex");
    private static readonly int FeintHash = Animator.StringToHash("Feint");
    private static readonly int BlockingHash = Animator.StringToHash("Blocking");
    private static readonly int HitHash = Animator.StringToHash("Hit");
    private static readonly int BlockHitHash = Animator.StringToHash("BlockHit");
    private static readonly int HitVariantHash = Animator.StringToHash("HitVariant");
    private static readonly int BlockHitVariantHash = Animator.StringToHash("BlockHitVariant");

    private int freeSwingIndex;   // next entry of freeSwingOrder
    private bool attackPressPending;
    private float attackPressStart;
    private float attackStaminaPaid;    // what the current attack really cost (less than its price if stamina ran out)
    private float feintRecoveryLeft;    // seconds until an attack can start again after a feint

    private Health health;
    private StaminaComponent stamina;
    private PoiseComponent poise;
    private CharacterController characterController;
    private Vector3 knockbackVelocity;
    private float knockbackTimer;

    private FighterController fighter;
    private HitCalculator hitCalculator;
    private ParryWindow parryWindow;
    private RiposteWindow riposteWindow;

    private float timeInState;
    private float stunLength;     // how long the current stun lasts: stunTime, or a reel
    private float reelUntil;      // Time.time until which being parried keeps this fighter reeling

    public CombatState State { get; private set; } = CombatState.Idle;

    /// <summary>The fighter may only walk while idle.</summary>
    public bool CanMove => State == CombatState.Idle;

    /// <summary>True only while the blade is allowed to hit something.</summary>
    public bool IsAttackActive => State == CombatState.Active;

    /// <summary>An attack has started and its blade is not dangerous yet: the time to block, or to feint.</summary>
    public bool IsWindingUp => State == CombatState.Windup;

    /// <summary>True while the guard is up.</summary>
    public bool IsBlocking { get; private set; }

    /// <summary>
    /// True while doing anything but standing or walking: attacking, blocking,
    /// rolling, running, stunned or staggered. Stamina only regenerates while this is
    /// false (StaminaComponent).
    /// </summary>
    public bool IsActing => State != CombatState.Idle || IsBlocking
                         || (fighter != null && (fighter.IsDodging || fighter.IsRunning));

    /// <summary>The guard direction, chosen by the FighterController (Top if there is none).</summary>
    public GuardDirection Guard => fighter != null ? fighter.Guard : GuardDirection.Top;

    /// <summary>True if the current (or last) attack is the heavy one.</summary>
    public bool IsHeavyAttack { get; private set; }

    /// <summary>True if the current (or last) attack is a riposte: a light attack started inside the riposte window.</summary>
    public bool IsRiposte { get; private set; }

    /// <summary>The direction the current (or last) attack comes from.</summary>
    public GuardDirection AttackDirection { get; private set; } = GuardDirection.Top;

    public event Action<CombatState> StateChanged;

    private void Awake()
    {
        if (animator == null)
            animator = GetComponentInChildren<Animator>();

        fighter = GetComponent<FighterController>();
        characterController = GetComponent<CharacterController>();
        stamina = GetComponent<StaminaComponent>();
        parryWindow = new ParryWindow(parryWindowLength, parryMissRecovery);
        riposteWindow = new RiposteWindow(riposteWindowLength);

        health = GetComponent<Health>();
        if (health != null)
            health.HitReceived += OnHitReceived;

        poise = GetComponent<PoiseComponent>();
        if (poise != null)
        {
            poise.StaggerStarted += OnStaggerStarted;
            poise.StaggerEnded += OnStaggerEnded;
        }

        hitCalculator = GetComponent<HitCalculator>();
        if (hitCalculator != null)
            hitCalculator.TargetHit += OnBladeHit;
        else
            Debug.LogWarning($"CombatStateMachine on {name}: no HitCalculator, so attacks can't hit anything.");
    }

    private void OnDestroy()
    {
        if (health != null)
            health.HitReceived -= OnHitReceived;
        if (poise != null)
        {
            poise.StaggerStarted -= OnStaggerStarted;
            poise.StaggerEnded -= OnStaggerEnded;
        }
        if (hitCalculator != null)
            hitCalculator.TargetHit -= OnBladeHit;
    }

    private void Update()
    {
        UpdateKnockback();

        bool dodging = fighter != null && fighter.IsDodging;
        bool blockPressed = fighter != null && fighter.BlockPressed;
        bool blockHeld = fighter != null && fighter.BlockHeld;
        feintRecoveryLeft = Mathf.Max(0f, feintRecoveryLeft - Time.deltaTime);
        // A block press that cancels an attack is used up by the feint: the
        // guard goes up below if it is held, but no parry window opens.
        if (blockPressed && TryFeint("block"))
            blockPressed = false;
        UpdateBlock(blockHeld, dodging);
        UpdateParry(blockPressed, blockHeld, dodging);
        if (riposteWindow.Tick(Time.deltaTime) && logStateChanges)
            Debug.Log($"[Combat] {name} riposte window over");

        if (State == CombatState.Idle && !IsBlocking && !dodging && feintRecoveryLeft <= 0f)
        {
            UpdateAttackInput();
            return;
        }

        // A press made while blocking, rolling, swinging, stunned, staggered or
        // recovering from a feint doesn't carry over.
        attackPressPending = false;

        if (State == CombatState.Idle)
            return;

        if (State == CombatState.Staggered)
        {
            // PoiseComponent ends a stagger (OnStaggerEnded). Fail-safe: if it
            // was disabled or removed mid-stagger, or the end was missed, don't
            // stay staggered for ever.
            if (poise == null || !poise.isActiveAndEnabled || !poise.IsStaggered)
            {
                Debug.LogWarning($"CombatStateMachine on {name}: stagger not ended by PoiseComponent " +
                                 "(missing, disabled, or its StaggerEnded was missed). Forcing Idle.");
                EndStagger();
            }
            return;
        }

        timeInState += Time.deltaTime;

        if (State == CombatState.Stunned)
        {
            if (timeInState >= stunLength)
            {
                animator.ResetTrigger(HitHash);
                SetState(CombatState.Idle);
            }
            return;   // the timed fail-safe below is only for attacks
        }

        if (timeInState > failSafeSeconds)
        {
            Debug.LogWarning($"CombatStateMachine: stuck in {State} for {failSafeSeconds}s. " +
                             "Check the Animation Events on the attack clip. Forcing Idle.");
            SetState(CombatState.Idle);
        }
    }

    // The guard can go up (block or parry window): idle and not rolling.
    private bool CanGuardNow(bool dodging) => State == CombatState.Idle && !dodging;

    // The guard stays down during the recovery from a missed parry. Block still
    // held when that ends goes up as a normal block (no parry window), as it
    // does after a roll or a stun.
    private void UpdateBlock(bool held, bool dodging)
    {
        bool blocking = held && CanGuardNow(dodging) && !parryWindow.InMissRecovery;
        if (blocking == IsBlocking)
            return;

        IsBlocking = blocking;
        if (animator != null)
        {
            animator.SetBool(BlockingHash, blocking);
            // A block reaction set while the guard was still rising (common
            // with a quick parry) must not wait and play on the next block.
            if (!blocking)
                animator.ResetTrigger(BlockHitHash);
        }
        if (logStateChanges)
            Debug.Log($"[Combat] {name} block {(blocking ? $"up ({Guard})" : "down")}");
    }

    // Every block press opens a parry window (ParryWindow, CombatMath), but
    // only when the guard can go up. Starting an attack or a roll abandons the
    // window (a miss if block was let go); being hit just closes it. A recovery
    // that has already started carries on through both; a stagger clears it.
    private void UpdateParry(bool pressed, bool held, bool dodging)
    {
        bool free = CanGuardNow(dodging);

        bool opened = pressed && free && parryWindow.Press();
        if (opened && logStateChanges)
            Debug.Log($"[Combat] {name} parry window open ({Guard}, {parryWindow.WindowLength * 1000f:0} ms)");
        if (!held && parryWindow.IsHeld)
            parryWindow.Release();

        bool missed = false;
        if (State == CombatState.Stunned || State == CombatState.Staggered)
            parryWindow.CloseWindow();
        else if (!free)
            missed = parryWindow.Abandon();

        // This frame's deltaTime is the time before the press, so don't take
        // it off a window that has only just opened.
        if (!opened && parryWindow.Tick(Time.deltaTime))
            missed = true;

        if (missed)
            OnParryMissed();
    }

    // Spend, not TrySpend: a miss takes whatever is left, and with no stamina
    // it still has its recovery.
    private void OnParryMissed()
    {
        if (logStateChanges)
            Debug.Log($"[Combat] {name} parry missed (no block or parry for {parryWindow.MissRecovery * 1000f:0} ms)");
        if (stamina != null)
            stamina.Spend(parryMissStaminaCost, "missed parry");
    }

    /// <summary>
    /// A parry window is open (read by Health). Checks the state again because
    /// an attack can arrive after an attack or roll started this frame, before
    /// the next UpdateParry closes the window.
    /// </summary>
    public bool IsParryOpen => parryWindow != null && parryWindow.IsOpen
                            && CanGuardNow(fighter != null && fighter.IsDodging);

    /// <summary>A parry was missed a moment ago: no block or parry until this is over (read by the enemy AI).</summary>
    public bool IsRecoveringFromMissedParry => parryWindow != null && parryWindow.InMissRecovery;

    /// <summary>Health parried an attack: use up the parry window, so one press parries one attack, and open the riposte window.</summary>
    public void ConsumeParry(Transform attacker)
    {
        parryWindow.TryParry();   // always true here: Health only parries while IsParryOpen
        riposteWindow.Open();
        if (logStateChanges)
            Debug.Log($"[Combat] {name} PARRIED {(attacker != null ? attacker.name : "?")} " +
                      $"(riposte window {riposteWindow.Length * 1000f:0} ms)");
    }

    // Tap = light attack (on release), hold = heavy attack (once held long enough).
    private void UpdateAttackInput()
    {
        if (fighter == null)
            return;

        if (fighter.AttackPressed)
        {
            attackPressPending = true;
            attackPressStart = Time.time;
        }
        if (!attackPressPending)
            return;

        if (!fighter.AttackHeld)
        {
            attackPressPending = false;
            TryLightAttack();
        }
        else if (Time.time - attackPressStart >= heavyHoldTime)
        {
            attackPressPending = false;
            TryHeavyAttack();
        }
    }

    /// <summary>
    /// Start a light attack. Aimed (an enemy, or the player locked on): from
    /// the guard direction. Not aimed: the next side in freeSwingOrder, so each
    /// click shows a different swing. Inside the riposte window it is a riposte
    /// (IsRiposte). Returns false if the fighter can't attack right now (busy,
    /// blocking, just feinted or out of stamina).
    /// </summary>
    public bool TryLightAttack()
    {
        if (!CanStartAttack(lightStaminaCost, "light attack"))
            return false;

        IsHeavyAttack = false;
        IsRiposte = riposteWindow.TryUse();
        AttackDirection = NextLightDirection();

        SetState(CombatState.Windup);
        animator.ResetTrigger(FeintHash);   // one left over from an earlier feint must not cancel this swing
        animator.SetInteger(AttackIndexHash, (int)AttackDirection);
        animator.SetTrigger(AttackLightHash);
        return true;
    }

    /// <summary>Start a heavy attack from the current guard direction. Returns false if the fighter can't attack right now.</summary>
    public bool TryHeavyAttack()
    {
        if (!CanStartAttack(heavyStaminaCost, "heavy attack"))
            return false;

        IsHeavyAttack = true;
        IsRiposte = false;
        // Placeholder: the rules use the guard direction, but the one heavy clip
        // always swings from the left ("heavy attack variations" are item 2 in
        // the GDD section 11 cut order).
        AttackDirection = Guard;

        SetState(CombatState.Windup);
        animator.ResetTrigger(FeintHash);
        animator.SetTrigger(AttackHeavyHash);
        return true;
    }

    /// <summary>
    /// Feint (GDD section 4): cancel the current attack during its wind-up and
    /// give back feintRefundShare of the stamina it cost. Called for a block
    /// press here, for a roll by PlayerController, and by EnemyController;
    /// 'into' is only for the log. Returns false (nothing changes) if no
    /// attack is winding up.
    /// </summary>
    public bool TryFeint(string into)
    {
        if (State != CombatState.Windup)
            return false;

        CancelAttack();
        animator.SetTrigger(FeintHash);
        feintRecoveryLeft = feintRecovery;
        if (logStateChanges)
            Debug.Log($"[Combat] {name} FEINT into {into}");
        if (stamina != null)
            stamina.GiveBack(attackStaminaPaid * feintRefundShare, "feint");
        SetState(CombatState.Idle);
        return true;
    }

    // The player only chooses the guard while locked on; otherwise take turns through
    // freeSwingOrder. AttackDirection is set from it, so blocks are judged on
    // the side the swing visibly comes from.
    private GuardDirection NextLightDirection()
    {
        bool aimed = fighter != null && fighter.AimsAttacks;
        if (aimed || freeSwingOrder == null || freeSwingOrder.Length == 0)
            return Guard;
        GuardDirection next = freeSwingOrder[freeSwingIndex % freeSwingOrder.Length];
        freeSwingIndex = (freeSwingIndex + 1) % freeSwingOrder.Length;
        return next;
    }

    // Checks the state, then pays the stamina (nothing is spent if refused)
    // and remembers what was paid, for a feint's refund.
    private bool CanStartAttack(float cost, string what)
    {
        if (State != CombatState.Idle || IsBlocking || feintRecoveryLeft > 0f)
            return false;
        if (stamina == null)
            return true;

        float before = stamina.Current;
        if (!stamina.TrySpend(cost, what))
            return false;
        attackStaminaPaid = before - stamina.Current;
        return true;
    }

    // ---- Getting hit ----

    private void OnHitReceived(HitResult result, Transform attacker)
    {
        if (result == HitResult.Hit)
        {
            riposteWindow.Close();   // the chance is lost
            reelUntil = 0f;          // one parry gives one free hit
            // A hit that broke poise has already started the stagger
            // (Health applies poise first); don't shorten it to a stun.
            if (State != CombatState.Staggered)
            {
                CancelAttack();
                Stun(stunTime);
            }
            PlayHitReaction();
            StartKnockback(attacker, knockbackDistance);
        }
        else if (result == HitResult.Parried)
        {
            // Placeholder: the block reaction, and only with the guard still
            // up (after a tap its trigger would wait and fire on the next
            // block). No push-back: a parry stops the attack dead.
            if (IsBlocking)
                PlayBlockReaction();
        }
        else if (result == HitResult.Blocked)
        {
            // A blocked heavy can break poise: the stagger has already started
            // and dropped the guard, so play no block reaction (its trigger
            // would stay set and fire the next time the guard goes up).
            if (State != CombatState.Staggered)
                PlayBlockReaction();
            StartKnockback(attacker, blockKnockbackDistance);
        }
    }

    private void OnStaggerStarted()
    {
        CancelAttack();
        parryWindow.Reset();   // a stagger ends any parry window and miss recovery
        riposteWindow.Close();
        animator.ResetTrigger(BlockHitHash);   // a block reaction from an earlier hit must not play after the stagger
        PlayHitReaction();   // placeholder: there is no stumble clip yet
        SetState(CombatState.Staggered);
    }

    private void OnStaggerEnded()
    {
        if (State == CombatState.Staggered)
            EndStagger();
    }

    private void EndStagger()
    {
        animator.ResetTrigger(HitHash);
        float reelLeft = reelUntil - Time.time;
        if (reelLeft > 0f)
            Stun(reelLeft);   // the parry that broke its poise keeps its guard down a little longer
        else
            SetState(CombatState.Idle);
    }

    private void Stun(float seconds)
    {
        stunLength = seconds;
        SetState(CombatState.Stunned);
    }

    // This fighter's attack was parried. The poise damage has already been
    // dealt (Health), so it may be staggered by now.
    private void OnAttackParried()
    {
        reelUntil = Time.time + parriedReelTime;
        if (State == CombatState.Staggered)
            return;   // EndStagger carries on with the reel
        CancelAttack();
        PlayHitReaction();   // placeholder: there is no recoil clip yet
        Stun(parriedReelTime);
    }

    // Drop any queued attack trigger so it can't fire after the stun or feint.
    private void CancelAttack()
    {
        animator.ResetTrigger(AttackLightHash);
        animator.ResetTrigger(AttackHeavyHash);
    }

    private void PlayHitReaction()
    {
        animator.SetFloat(HitVariantHash, UnityEngine.Random.Range(0, Mathf.Max(1, hitVariants)));
        animator.SetTrigger(HitHash);
    }

    private void PlayBlockReaction()
    {
        animator.SetFloat(BlockHitVariantHash, UnityEngine.Random.Range(0, Mathf.Max(1, blockHitVariants)));
        animator.SetTrigger(BlockHitHash);
    }

    private void StartKnockback(Transform attacker, float distance)
    {
        if (attacker == null || distance <= 0f || knockbackTime <= 0f)
            return;

        Vector3 away = transform.position - attacker.position;
        away.y = 0f;
        if (away.sqrMagnitude < 0.0001f)
            away = -transform.forward;

        knockbackVelocity = away.normalized * (distance / knockbackTime);
        knockbackTimer = knockbackTime;
    }

    private void UpdateKnockback()
    {
        if (knockbackTimer <= 0f || characterController == null)
            return;

        float dt = Mathf.Min(Time.deltaTime, knockbackTimer);
        knockbackTimer -= dt;
        characterController.Move(knockbackVelocity * dt);
    }

    // ---- Dealing hits ----

    // HitCalculator found a target this swing (once per target per swing).
    // Every attack rule goes through here; the target's Health resolves the
    // guard, stamina and poise (DefenceRules). Body-part
    // multipliers will read 'hit' (which part, where on the blade, when).
    private void OnBladeHit(HitBody target, BladeHit hit)
    {
        if (target.Health == null)
            return;
        float lightDamage = IsRiposte ? attackDamage * riposteDamageMultiplier : attackDamage;
        var attack = IsHeavyAttack
            ? new AttackInfo(heavyDamage, heavyPoiseDamage, AttackDirection, true)
            : new AttackInfo(lightDamage, lightPoiseDamage, AttackDirection, false);
        if (target.Health.TakeHit(attack, transform) == HitResult.Parried)
            OnAttackParried();
    }

    // ---- Animation Event receivers (names must match the events exactly) ----

    public void ActiveStart()
    {
        if (State == CombatState.Windup)
            SetState(CombatState.Active);
    }

    public void ActiveEnd()
    {
        if (State == CombatState.Active)
            SetState(CombatState.Recovery);
    }

    public void AttackEnd()
    {
        // Ignore it while stunned or staggered: an attack that was interrupted
        // can still fire its last event as it blends out.
        if (State == CombatState.Windup || State == CombatState.Active || State == CombatState.Recovery)
            SetState(CombatState.Idle);
    }

    private void SetState(CombatState next)
    {
        State = next;
        timeInState = 0f;

        if (logStateChanges)
        {
            string detail = next == CombatState.Windup
                ? $" ({AttackDirection} {(IsHeavyAttack ? "heavy" : IsRiposte ? "riposte" : "light")})"
                : "";
            Debug.Log($"[Combat] {name} -> {next}{detail}");
        }

        StateChanged?.Invoke(next);
    }
}
