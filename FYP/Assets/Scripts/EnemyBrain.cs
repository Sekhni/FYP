using UnityEngine;

/// <summary>
/// The enemy AI (GDD section 5): decides what an enemy does and tells its
/// body (EnemyController) to do it. How it fights comes from its EnemyProfile.
///
/// Every frame:
///   1. Watch the player (OpponentWatcher) and pass what they do through the
///      reaction delay (ReactionDelay), so it answers a moment late, as a
///      person would. Distance, the stamina and poise bars and the player's
///      last actions are read directly.
///   2. If it is free to act, score all actions (ActionScorer) and take the
///      best. It thinks again when it notices a change, when it is free
///      again after an attack or a hit, and every thinkInterval.
///   3. Carry the decision out. Three things the scorer leaves to this class:
///        Wait    walk closer if the player is out of reach, else stand still.
///        Parry   wait for the right moment, then tap block. It goes by when
///                the attack started, so it is fooled by a feint. One try
///                per attack; when it works, it sees its chance at once.
///        Feint   start an attack and cancel it shortly after.
///
/// Winded: when its stamina runs out it stops coming closer, and can't attack
/// or block, until part of it is back (EnemyProfile.windedUntilStamina). Being
/// hit stops stamina from coming back, so after a few hits (windedHits) it
/// gets that part at once and guards first.
/// Pause: after an attack it sometimes stops attacking for a moment, and
/// mostly guards (EnemyProfile.pauseChance).
/// Logs each new kind of action as "[AI]".
/// </summary>
[RequireComponent(typeof(EnemyController))]
[DefaultExecutionOrder(-20)]   // before EnemyController, so its commands count this frame
public class EnemyBrain : MonoBehaviour
{
    [Tooltip("The kind of enemy: what it likes to do and how fast it reacts.")]
    [SerializeField] private EnemyProfile profile;
    [Tooltip("Only fights while the player is closer than this, in metres.")]
    [SerializeField] private float noticeRange = 20f;
    [Tooltip("Seconds between decisions while nothing changes.")]
    [Min(0.02f)]
    [SerializeField] private float thinkInterval = 0.15f;
    [Tooltip("How actions are scored. Keep this the same on every enemy; differences belong in the profile.")]
    [SerializeField] private ActionScorer scorer = new ActionScorer();

    [Header("Timing")]
    [Tooltip("Seconds from the start of a light attack until its blade usually lands (measured in play). Used to time parries.")]
    [SerializeField] private float lightImpactTime = 0.5f;
    [Tooltip("The same for a heavy attack.")]
    [SerializeField] private float heavyImpactTime = 0.6f;
    [Tooltip("Seconds into its own wind-up at which it cancels a feint. Must be shorter than the light attack's wind-up.")]
    [SerializeField] private float feintAfter = 0.2f;

    [Header("Debug")]
    [SerializeField] private bool logDecisions = true;

    // A parry is tapped this long before the blade should land: half the 0.18 s window.
    private const float ParryLead = 0.09f;
    // After a tap, do nothing until the parry window is over: raising the guard would turn it into a block.
    private const float ParryCommit = 0.2f;

    private EnemyController enemy;
    private CombatStateMachine combat;
    private Health health;
    private StaminaComponent stamina;
    private PoiseComponent poise;

    private OpponentWatcher watcher;   // only during a fight
    private readonly ReactionDelay reaction = new ReactionDelay();
    private readonly float[] scores = new float[ActionScorer.ActionCount];

    private EnemyDecision decision;
    private bool fighting;
    private bool wasFree;
    private float nextThink;
    private float parryAt;          // when to tap block, while the decision is Parry
    private float committedUntil;   // no new decision before this (a parry was just tapped)
    private float answeredAttack;   // start time of the attack it last tried to parry
    private bool hasParried;        // its parry has just worked
    private bool attacking;         // it has started an attack that isn't over yet
    private float pauseUntil;       // no attacks before this
    private int hitsWhileWinded;
    private bool feinting;          // the attack in progress is a feint
    private float feintAt;
    private EnemyAction? loggedAction;   // the last one logged in this fight

    /// <summary>What it is doing now.</summary>
    public EnemyDecision Decision => decision;

    /// <summary>The last score of each action, indexed by EnemyAction (for a debug overlay).</summary>
    public float[] Scores => scores;

    /// <summary>Out of stamina, and resting until enough of it is back.</summary>
    public bool IsWinded { get; private set; }

    private bool CanFight => profile != null && !enemy.IsDead && enemy.HasTarget && enemy.DistanceToTarget <= noticeRange;

    private void Awake()
    {
        enemy = GetComponent<EnemyController>();
        combat = GetComponent<CombatStateMachine>();
        health = GetComponent<Health>();
        stamina = GetComponent<StaminaComponent>();
        poise = GetComponent<PoiseComponent>();
        if (health != null)
            health.HitReceived += OnHitReceived;
        if (profile == null)
            Debug.LogWarning($"EnemyBrain on {name}: no Enemy Profile, so it won't fight.");
    }

    private void OnDestroy()
    {
        if (health != null)
            health.HitReceived -= OnHitReceived;
    }

    private void OnDisable()
    {
        StopFighting();
    }

    private void OnHitReceived(HitResult result, Transform attacker)
    {
        if (result == HitResult.Parried)
            hasParried = true;
        else if (result == HitResult.Hit && IsWinded && ++hitsWhileWinded >= profile.windedHits && !health.IsDead)
        {
            stamina.GiveBack(stamina.Max * profile.windedUntilStamina - stamina.Current, "second wind");
            IsWinded = false;
            pauseUntil = Time.time + profile.pauseTime;   // guard first: attacking at once would lose to the player's next swing
        }
    }

    private void Update()
    {
        if (!CanFight)
        {
            StopFighting();
            return;
        }
        if (!fighting)
            StartFighting();

        float now = Time.time;
        watcher.Tick();
        reaction.Observe(watcher.Look(), now, profile.RollReactionDelay());   // the delay only counts if something changed
        bool noticed = reaction.Tick(now);
        if (hasParried)
        {
            // It feels its own parry work, so it needs no time to notice.
            hasParried = false;
            reaction.Reset(watcher.Look(), now);
            committedUntil = 0f;
            pauseUntil = 0f;   // never miss the chance to riposte
        }
        UpdateWinded();

        // Busy: attacking, stunned or staggered.
        if (combat.State != CombatState.Idle)
        {
            wasFree = false;
            if (feinting && combat.State == CombatState.Windup && now >= feintAt)
                enemy.Feint();
            return;
        }
        feinting = false;
        if (attacking)
        {
            attacking = false;
            if (Random.value < profile.pauseChance)
                pauseUntil = now + profile.pauseTime;
        }

        // After a try to parry, don't answer the same attack again: because of
        // the reaction delay it is still seen for a moment when it is over.
        if (now < committedUntil || (SeesAttack() && reaction.NoticedStart == answeredAttack))
            return;
        // Waiting for the moment to parry, unless it sees that the attack is gone.
        bool waitingToParry = wasFree && decision.Action == EnemyAction.Parry && SeesAttack();
        if (!waitingToParry && (noticed || !wasFree || now >= nextThink))
            Think(now);
        wasFree = true;
        Act(now);
    }

    private void StartFighting()
    {
        watcher = new OpponentWatcher(enemy.Target);
        reaction.Reset(watcher.Look(), Time.time);
        fighting = true;
        wasFree = false;
        committedUntil = 0f;
        answeredAttack = -1f;
        attacking = false;
        pauseUntil = 0f;
        hasParried = false;
        loggedAction = null;
    }

    private void StopFighting()
    {
        if (!fighting)
            return;
        fighting = false;
        feinting = false;
        watcher.Dispose();
        watcher = null;
        decision = new EnemyDecision { Action = EnemyAction.Wait };
        enemy.Stop();
        enemy.LowerGuard();
    }

    private void UpdateWinded()
    {
        if (stamina == null)
            return;
        if (stamina.IsEmpty)
        {
            if (!IsWinded)
                hitsWhileWinded = 0;
            IsWinded = true;
        }
        else if (stamina.Current >= stamina.Max * profile.windedUntilStamina)
            IsWinded = false;
    }

    // --------------------------------------------------------------- Deciding

    private void Think(float now)
    {
        nextThink = now + thinkInterval;
        decision = scorer.Choose(Situation(), watcher.History, profile.personality, Random.value, scores);

        if (decision.Action == EnemyAction.Parry)
        {
            float impact = reaction.Noticed.IsHeavy ? heavyImpactTime : lightImpactTime;
            float error = Random.Range(-profile.parryTimingError, profile.parryTimingError);
            parryAt = reaction.NoticedStart + impact - ParryLead + error;
        }

        if (logDecisions && decision.Action != loggedAction)
            Debug.Log($"[AI] {name}: {decision}{(IsWinded ? " (winded)" : "")}, sees {reaction.Noticed.Stance} at {enemy.DistanceToTarget:0.0} m");
        loggedAction = decision.Action;
    }

    private CombatSituation Situation()
    {
        OpponentView seen = reaction.Noticed;
        return new CombatSituation
        {
            // Winded counts as empty: no attack, block or feint.
            OwnStamina = IsWinded ? 0f : stamina != null ? stamina.Current / stamina.Max : 1f,
            OwnPoise = poise != null ? poise.Current / poise.Max : 1f,
            OwnHealth = health != null ? health.Current / health.Max : 1f,
            PausesAttacks = Time.time < pauseUntil,
            PlayerStamina = watcher.StaminaShare,
            PlayerPoise = watcher.PoiseShare,
            PlayerStance = seen.Stance,
            PlayerGuard = seen.Guard,
            PlayerAttackSide = seen.AttackSide,
            Distance = enemy.DistanceToTarget,
            Angle = enemy.AngleToTarget
        };
    }

    private bool SeesAttack()
    {
        PlayerStance stance = reaction.Noticed.Stance;
        return stance == PlayerStance.WindingUp || stance == PlayerStance.Striking;
    }

    // --------------------------------------------------------------- Acting

    // Called every frame while free, so a command that is refused (the guard
    // is still coming down, or it has just feinted) is simply tried again.
    private void Act(float now)
    {
        if (decision.Action == EnemyAction.Block)
        {
            enemy.Stop();
            enemy.RaiseGuard(decision.Side);
            return;
        }
        enemy.LowerGuard();

        switch (decision.Action)
        {
            case EnemyAction.AttackLeft:
            case EnemyAction.AttackRight:
            case EnemyAction.AttackTop:
                enemy.Stop();
                attacking = enemy.Attack(decision.Side);
                break;
            case EnemyAction.Feint:
                enemy.Stop();
                if (enemy.Attack(decision.Side))
                {
                    feinting = true;
                    feintAt = now + feintAfter;
                }
                break;
            case EnemyAction.Parry:
                enemy.Stop();
                if (now >= parryAt && enemy.Parry(decision.Side))
                {
                    committedUntil = now + ParryCommit;
                    answeredAttack = reaction.NoticedStart;
                    wasFree = false;   // think again after it
                }
                break;
            case EnemyAction.Retreat:
                enemy.Retreat();
                break;
            default:   // Wait
                if (IsWinded || enemy.IsClose)
                    enemy.Stop();
                else
                    enemy.Approach();
                break;
        }
    }
}
