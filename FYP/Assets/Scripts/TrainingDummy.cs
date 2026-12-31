using UnityEngine;

/// <summary>
/// A practice target that guards and attacks in the three directions (GDD
/// section 4), so you can test hitting, blocking, rolling, stamina and poise.
///
/// Guard: while waiting between swings the dummy holds a guard on one side,
/// shown by a blue ball on that side (its Left, its Right, or above its
/// head), and changes side every few seconds. It blocks your attacks that
/// arrive on that side; to hit it, attack from another direction, or empty
/// its stamina (each block costs some) so the guard breaks.
///
/// Stamina: like any fighter it gets none back while guarding or attacking.
/// When it runs out it rests (body green, guard down, no attacks) until its
/// stamina is back to restUntilStamina (a share of full; half by default):
/// a window to punish it.
///
/// Attack: wait -> wind up (body yellow, a yellow ball on the side the
/// strike comes from) -> strike. Block on the side the yellow ball is on as
/// you see it (that is the dummy's attack direction, mirrored). The strike
/// is a range-and-arc check, not a blade sweep: this is a test target, not
/// a fighter. Its body colour after the strike tells you what happened:
///   red = you got hit,   blue = you blocked,   white = you rolled through,
///   cyan = you parried (tap block on that side just before the strike; the
///   dummy loses poise, so a few parries stagger it, and it reels with its
///   guard down for parriedReelTime: hit it with a light attack for a riposte).
/// Each swing costs stamina; with none left it rests instead (see Stamina).
///
/// Poise: hits (and blocked heavy attacks) wear down its poise
/// (PoiseComponent); at zero it is staggered (purple, leaning, no guard and
/// no attacks) and takes bonus damage until the stagger ends.
/// When its health hits 0 it tips over, then stands back up when Health refills.
///
/// Hitting the dummy uses the blade (it has a HitBody). Add it with the menu
/// Tools > Blade and Reflex > Add Training Dummy.
/// </summary>
[RequireComponent(typeof(Health))]
public class TrainingDummy : MonoBehaviour, IGuard, IActing, IAttacker
{
    [Header("Attacking")]
    [SerializeField] private bool attacks = true;
    [Tooltip("Seconds between swings (from the end of one swing to the start of the next wind-up).")]
    [SerializeField] private float timeBetweenAttacks = 2.5f;
    [Tooltip("How long it glows yellow before striking. This is your reaction window.")]
    [SerializeField] private float windUpTime = 0.7f;
    [Tooltip("Seconds the result colour shows after a strike. The guard stays down.")]
    [SerializeField] private float resultTime = 0.4f;
    [Tooltip("Seconds the guard stays down after the player parries a strike (also if that parry staggers it). Keep it longer than the riposte window (1.2) plus the time a light attack takes to land (about 0.5), so no riposte is blocked.")]
    [SerializeField] private float parriedReelTime = 1.8f;
    [SerializeField] private float attackDamage = 15f;
    [Tooltip("Poise damage dealt by a strike that lands.")]
    [SerializeField] private float attackPoiseDamage = 20f;
    [Tooltip("Stamina each strike costs (like a light attack).")]
    [SerializeField] private float attackStaminaCost = 15f;
    [Tooltip("How far the strike reaches, in metres.")]
    [SerializeField] private float attackRange = 2.5f;
    [Tooltip("How wide the strike is, in degrees.")]
    [SerializeField] private float attackArc = 120f;
    [Tooltip("Only start attacking when the player is closer than this.")]
    [SerializeField] private float noticeRange = 6f;

    [Header("Guarding")]
    [SerializeField] private bool guards = true;
    [Tooltip("Shortest and longest time, in seconds, before the guard moves to another side.")]
    [SerializeField] private Vector2 guardChangeInterval = new Vector2(2f, 4f);
    [Tooltip("Share of full stamina it must get back before a rest ends. It rests (guard down, no attacks) when its stamina runs out, since its guard stops stamina coming back.")]
    [Range(0.1f, 1f)]
    [SerializeField] private float restUntilStamina = 0.5f;

    [Header("Facing")]
    [SerializeField] private bool facePlayer = true;
    [SerializeField] private float turnSpeed = 180f;

    [Header("Colours")]
    [SerializeField] private Color idleColour = new Color(0.55f, 0.45f, 0.35f);
    [SerializeField] private Color windUpColour = new Color(1f, 0.8f, 0.1f);
    [SerializeField] private Color hitPlayerColour = new Color(0.9f, 0.15f, 0.15f);
    [SerializeField] private Color blockedColour = new Color(0.3f, 0.6f, 1f);
    [SerializeField] private Color dodgedColour = Color.white;
    [Tooltip("Body colour after the player parried its strike.")]
    [SerializeField] private Color parriedColour = new Color(0.3f, 1f, 0.95f);
    [SerializeField] private Color hurtColour = new Color(1f, 0.5f, 0.5f);
    [SerializeField] private Color staggeredColour = new Color(0.6f, 0.3f, 0.9f);
    [Tooltip("Body colour while resting to get its stamina back (guard down).")]
    [SerializeField] private Color restingColour = new Color(0.35f, 0.75f, 0.45f);
    [SerializeField] private Color guardMarkerColour = new Color(0.3f, 0.6f, 1f);

    [Header("Direction markers (dummy's local space)")]
    [Tooltip("Where the Left and Right balls sit: x = sideways distance, y = height, z = forward.")]
    [SerializeField] private Vector3 sideMarker = new Vector3(0.65f, 1.3f, 0.25f);
    [Tooltip("Where the Top ball sits.")]
    [SerializeField] private Vector3 topMarker = new Vector3(0f, 2.25f, 0.25f);
    [SerializeField] private float markerSize = 0.22f;

    private enum Phase { Waiting, WindUp, ShowResult }

    private Health health;
    private StaminaComponent stamina;
    private PoiseComponent poise;
    private Health player;
    private Renderer[] renderers;
    private MaterialPropertyBlock block;
    private Phase phase = Phase.Waiting;
    private float timer;
    private float guardTimer;
    private float waitAfterResult;   // the wait that follows the result phase
    private float reelUntil;   // Time.time until which a parry keeps the guard down
    private Color currentColour;
    private float hurtFlash;
    private float blockFlash;
    private Quaternion uprightRotation;
    private GuardDirection attackDirection;
    private Transform marker;
    private Renderer markerRenderer;
    private bool resting;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    // ---- IGuard (read by Health) ----

    /// <summary>The guard is up only while waiting between swings (so not while reeling from a parry), alive, not staggered and not resting.</summary>
    public bool IsBlocking => guards && phase == Phase.Waiting && !resting && !health.IsDead && !IsStaggered
                           && !IsReeling;

    public GuardDirection Guard { get; private set; } = GuardDirection.Top;

    /// <summary>The side of the current (or last) strike, from the dummy's point of view.</summary>
    public GuardDirection AttackDirection => attackDirection;

    /// <summary>True while winding up a strike (the HUD shows the incoming direction).</summary>
    public bool IsWindingUp => phase == Phase.WindUp && !health.IsDead;

    /// <summary>
    /// True while guarding, winding up, striking, reeling or staggered (GDD section 4:
    /// stamina comes back only while idle). With guards on, the dummy guards
    /// whenever it waits, so its stamina only comes back while it rests after
    /// running out.
    /// </summary>
    public bool IsActing => phase != Phase.Waiting || IsStaggered || IsReeling || IsBlocking;

    private bool IsStaggered => poise != null && poise.IsStaggered;
    private bool IsReeling => Time.time < reelUntil;

    private void Awake()
    {
        health = GetComponent<Health>();
        stamina = GetComponent<StaminaComponent>();
        poise = GetComponent<PoiseComponent>();
        renderers = GetComponentsInChildren<Renderer>();   // before the marker is added
        block = new MaterialPropertyBlock();
        uprightRotation = transform.rotation;
        currentColour = idleColour;
        timer = timeBetweenAttacks;
        Guard = RandomOtherDirection(GuardDirection.Top);
        guardTimer = Random.Range(guardChangeInterval.x, guardChangeInterval.y);
        CreateMarker();

        health.Damaged += OnDamaged;
        health.Died += OnDied;
        health.Refilled += OnRefilled;
        if (poise != null)
        {
            poise.StaggerStarted += OnStaggerStarted;
            poise.StaggerEnded += OnStaggerEnded;
        }
    }

    private void Start()
    {
        PlayerController pc = FindAnyObjectByType<PlayerController>();
        if (pc == null)
        {
            Debug.LogWarning("TrainingDummy: no PlayerController found in the scene, so the dummy has nothing to attack.");
            return;
        }

        player = pc.GetComponent<Health>();
        if (player == null)
            Debug.LogWarning("TrainingDummy: the Player has no Health component, so the dummy's swings can't hurt it.");
    }

    private void OnDestroy()
    {
        if (health != null)
        {
            health.Damaged -= OnDamaged;
            health.Died -= OnDied;
            health.Refilled -= OnRefilled;
        }
        if (poise != null)
        {
            poise.StaggerStarted -= OnStaggerStarted;
            poise.StaggerEnded -= OnStaggerEnded;
        }
    }

    private void Update()
    {
        if (hurtFlash > 0f)
            hurtFlash -= Time.deltaTime;
        if (blockFlash > 0f)
            blockFlash -= Time.deltaTime;

        if (health.IsDead)
        {
            ApplyColour(Color.grey);
            ShowMarker(false, default, default);
            return;
        }

        if (IsStaggered)
        {
            ApplyColour(hurtFlash > 0f ? hurtColour : staggeredColour);
            ShowMarker(false, default, default);
            return;
        }

        if (facePlayer && player != null)
            TurnTowards(player.transform.position);

        UpdateRest();
        UpdateGuard();
        if (attacks && player != null && !resting)
            UpdateAttack();

        Color body = hurtFlash > 0f ? hurtColour : blockFlash > 0f ? blockedColour
                   : resting ? restingColour : currentColour;
        ApplyColour(body);

        if (phase == Phase.WindUp)
            ShowMarker(true, attackDirection, windUpColour);
        else
            ShowMarker(IsBlocking, Guard, guardMarkerColour);
    }

    // Out of stamina between swings: lower the guard and rest until enough is back.
    private void UpdateRest()
    {
        if (stamina == null)
            return;
        if (!resting && phase == Phase.Waiting && stamina.IsEmpty)
        {
            resting = true;
            Debug.Log($"[Stamina] {name}: out of stamina, resting with its guard down");
        }
        else if (resting && stamina.Current >= restUntilStamina * stamina.Max)
        {
            resting = false;
            timer = timeBetweenAttacks;   // a full gap before the next strike
            Debug.Log($"[Stamina] {name}: rested");
        }
    }

    private void UpdateGuard()
    {
        if (!guards)
            return;
        guardTimer -= Time.deltaTime;
        if (guardTimer > 0f)
            return;
        Guard = RandomOtherDirection(Guard);
        guardTimer = Random.Range(guardChangeInterval.x, guardChangeInterval.y);
    }

    private void UpdateAttack()
    {
        timer -= Time.deltaTime;

        switch (phase)
        {
            case Phase.Waiting:
                if (timer <= 0f)
                {
                    if (Flat(player.transform.position - transform.position).magnitude > noticeRange
                        || (stamina != null && !stamina.TrySpend(attackStaminaCost, "strike")))
                    {
                        timer = 0.5f;   // player too far, or out of stamina: check again shortly
                        break;
                    }
                    phase = Phase.WindUp;
                    timer = windUpTime;
                    attackDirection = RandomDirection();
                    currentColour = windUpColour;
                }
                break;

            case Phase.WindUp:
                if (timer <= 0f)
                {
                    HitResult result = Strike();
                    if (result == HitResult.Parried)
                        reelUntil = Time.time + parriedReelTime;   // outlasts the stagger if the parry caused one
                    if (IsStaggered)
                        break;   // a parry broke its poise: OnStaggerStarted has already reset the swing
                    currentColour = ResultColour(result);
                    phase = Phase.ShowResult;
                    timer = result == HitResult.Parried ? parriedReelTime : resultTime;
                    // A longer reel shortens the wait, so strikes keep their rhythm
                    // and its poise gets no extra time to come back between parries.
                    waitAfterResult = Mathf.Max(0f, timeBetweenAttacks - (timer - resultTime));
                }
                break;

            case Phase.ShowResult:
                if (timer <= 0f)
                {
                    currentColour = idleColour;
                    phase = Phase.Waiting;
                    timer = waitAfterResult;
                }
                break;
        }
    }

    // Ignored = out of reach (or the player is already dead).
    private HitResult Strike()
    {
        Vector3 toPlayer = Flat(player.transform.position - transform.position);
        bool inReach = toPlayer.magnitude <= attackRange
                    && Vector3.Angle(transform.forward, toPlayer) <= attackArc * 0.5f;
        if (!inReach)
            return HitResult.Ignored;   // whiffed

        var attack = new AttackInfo(attackDamage, attackPoiseDamage, attackDirection, false);
        return player.TakeHit(attack, transform);
    }

    private Color ResultColour(HitResult result)
    {
        switch (result)
        {
            case HitResult.Blocked: return blockedColour;
            case HitResult.Parried: return parriedColour;
            case HitResult.Dodged:  return dodgedColour;
            case HitResult.Hit:     return hitPlayerColour;
            default:                return idleColour;
        }
    }

    // ------------------------------------------------------------ Reactions

    private void OnDamaged(HitResult result, float amount)
    {
        if (result == HitResult.Hit)
            hurtFlash = 0.15f;
        else if (result == HitResult.Blocked)
            blockFlash = 0.15f;
    }

    private void OnStaggerStarted()
    {
        // Lose the swing in progress and lean forward, off balance.
        phase = Phase.Waiting;
        timer = timeBetweenAttacks;
        currentColour = idleColour;
        transform.rotation = uprightRotation * Quaternion.Euler(20f, 0f, 0f);
    }

    private void OnStaggerEnded()
    {
        if (!health.IsDead)
            transform.rotation = uprightRotation;
    }

    private void OnDied()
    {
        // Tip over backwards.
        transform.rotation = uprightRotation * Quaternion.Euler(-80f, 0f, 0f);
        phase = Phase.Waiting;
        timer = timeBetweenAttacks;
        currentColour = idleColour;
    }

    private void OnRefilled()
    {
        transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
        uprightRotation = transform.rotation;
        resting = false;   // Refill also fills its stamina
        reelUntil = 0f;
    }

    // ------------------------------------------------------------ Marker

    // One small ball that shows the guard side (blue) or the incoming strike (yellow).
    private void CreateMarker()
    {
        GameObject ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        ball.name = "Direction Marker";
        Destroy(ball.GetComponent<Collider>());   // combat uses no colliders; this is only a visual
        marker = ball.transform;
        marker.SetParent(transform, false);
        marker.localScale = Vector3.one * markerSize;
        markerRenderer = ball.GetComponent<Renderer>();
        markerRenderer.enabled = false;
    }

    private void ShowMarker(bool show, GuardDirection direction, Color colour)
    {
        if (markerRenderer == null)
            return;
        markerRenderer.enabled = show;
        if (!show)
            return;

        // The dummy's own Left is its local -x.
        marker.localPosition = direction == GuardDirection.Top ? topMarker
            : new Vector3(direction == GuardDirection.Left ? -sideMarker.x : sideMarker.x, sideMarker.y, sideMarker.z);
        markerRenderer.GetPropertyBlock(block);
        block.SetColor(BaseColorId, colour);
        block.SetColor(ColorId, colour);
        markerRenderer.SetPropertyBlock(block);
    }

    // ------------------------------------------------------------ Helpers

    private static GuardDirection RandomDirection()
    {
        return (GuardDirection)Random.Range(0, 3);
    }

    private static GuardDirection RandomOtherDirection(GuardDirection current)
    {
        return (GuardDirection)(((int)current + Random.Range(1, 3)) % 3);
    }

    private void TurnTowards(Vector3 point)
    {
        Vector3 dir = Flat(point - transform.position);
        if (dir.sqrMagnitude < 0.0001f)
            return;
        Quaternion target = Quaternion.LookRotation(dir, Vector3.up);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, target, turnSpeed * Time.deltaTime);
        uprightRotation = transform.rotation;
    }

    private void ApplyColour(Color c)
    {
        foreach (Renderer r in renderers)
        {
            r.GetPropertyBlock(block);
            block.SetColor(BaseColorId, c);   // URP Lit
            block.SetColor(ColorId, c);       // Built-in / other shaders
            r.SetPropertyBlock(block);
        }
    }

    private static Vector3 Flat(Vector3 v)
    {
        v.y = 0f;
        return v;
    }
}
