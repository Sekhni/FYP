using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The basic combat HUD (GDD section 7), built from Unity UI at start-up so
/// the scene needs no prefabs:
///   Bottom left  - the player's health bar, with the stamina bar under it
///                  (the stamina bar pulses red while empty).
///   Top centre   - the target's name, health bar and poise bar (the poise
///                  bar flashes while it is staggered). The target is the
///                  lock-on target, or else the nearest enemy within
///                  showEnemyRange.
///   Lock-on      - a reticle on the target with the guard direction
///                  indicator around it: three marks (Left, Right, Top)
///                  drawn from the player's point of view. White = the
///                  player's guard. Yellow = a strike is coming from that
///                  side (block there). A red dot = the enemy's guard covers
///                  that side (attacking from there is blocked).
/// Reads PlayerController, Health, StaminaComponent, PoiseComponent and the
/// target's IGuard / TrainingDummy; it changes nothing in the game.
/// Add it with Tools > Blade and Reflex > Set Up HUD.
/// </summary>
public class CombatHud : MonoBehaviour
{
    [SerializeField] private PlayerController player;
    [Tooltip("Without a lock, show the nearest enemy within this many metres at the top of the screen.")]
    [SerializeField] private float showEnemyRange = 8f;
    [Tooltip("Distance of the guard marks from the reticle centre, in reference pixels (1920 x 1080).")]
    [SerializeField] private float guardMarkRadius = 46f;

    [Header("Colours")]
    [SerializeField] private Color healthColour = new Color(0.8f, 0.15f, 0.15f);
    [SerializeField] private Color staminaColour = new Color(0.25f, 0.8f, 0.35f);
    [SerializeField] private Color staminaEmptyColour = new Color(1f, 0.1f, 0.1f);
    [SerializeField] private Color poiseColour = new Color(0.95f, 0.85f, 0.4f);
    [Tooltip("The poise bar's background flashes this colour while the target is staggered.")]
    [SerializeField] private Color staggerFlashColour = Color.white;
    [SerializeField] private Color reticleColour = new Color(1f, 0.85f, 0.3f, 0.9f);
    [SerializeField] private Color guardIdleColour = new Color(1f, 1f, 1f, 0.25f);
    [SerializeField] private Color guardActiveColour = Color.white;
    [SerializeField] private Color incomingColour = new Color(1f, 0.8f, 0.1f);
    [SerializeField] private Color enemyGuardColour = new Color(1f, 0.25f, 0.2f);

    // One bar: a dark background with a coloured fill whose width is the value.
    private class Bar
    {
        public Image Background;
        public RectTransform Fill;
        public Image FillImage;
        public Text Label;

        public void Set(float current, float max, Color colour, string text)
        {
            float share = max > 0f ? Mathf.Clamp01(current / max) : 0f;
            Fill.anchorMax = new Vector2(share, 1f);
            // The fill is inset by BarInset on each side, so if its share is no
            // wider than the two insets together it would turn inside out and
            // show a thin sliver: hide it instead.
            float width = ((RectTransform)Fill.parent).rect.width;
            FillImage.enabled = share * width > 2f * BarInset;
            FillImage.color = colour;
            if (Label != null)
                Label.text = text;
        }

        // An empty bar has no fill to flash, so it flashes its background.
        public void Flash(bool on, Color colour, float amount)
        {
            Background.color = on ? Color.Lerp(BarBackground, colour, amount) : BarBackground;
        }
    }

    private Health playerHealth;
    private StaminaComponent playerStamina;
    private Bar healthBar, staminaBar, enemyHealthBar, enemyPoiseBar;
    private GameObject enemyPanel;
    private Text enemyName;
    private RectTransform canvasRect, reticle;
    private readonly Image[] guardMarks = new Image[3];     // by GuardDirection
    private readonly Image[] enemyGuardDots = new Image[3];
    private Font font;

    private void Awake()
    {
        if (player == null)
            player = FindAnyObjectByType<PlayerController>();
        if (player != null)
        {
            playerHealth = player.GetComponent<Health>();
            playerStamina = player.GetComponent<StaminaComponent>();
        }
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        Build();
    }

    private void LateUpdate()
    {
        if (player == null)
            return;

        UpdatePlayerBars();

        HitBody target = player.IsLockedOn ? player.LockTarget : NearestEnemy();
        UpdateEnemyPanel(target);
        UpdateReticle();
    }

    // ------------------------------------------------------------ Player

    private void UpdatePlayerBars()
    {
        if (playerHealth != null)
            healthBar.Set(playerHealth.Current, playerHealth.Max, healthColour,
                          $"{playerHealth.DisplayName}  {playerHealth.Current:0}/{playerHealth.Max:0}");

        if (playerStamina != null)
        {
            staminaBar.Set(playerStamina.Current, playerStamina.Max, staminaColour, "");
            staminaBar.Flash(playerStamina.IsEmpty, staminaEmptyColour, Pulse(4f) * 0.7f);
        }
    }

    // ------------------------------------------------------------ Enemy

    private HitBody NearestEnemy()
    {
        HitBody best = null;
        float bestDistance = showEnemyRange;
        foreach (HitBody body in HitBody.All)
        {
            if (body == null || !body.isActiveAndEnabled || body.transform.IsChildOf(player.transform) || body.Health == null)
                continue;
            float d = Vector3.Distance(body.transform.position, player.transform.position);
            if (d <= bestDistance)
            {
                bestDistance = d;
                best = body;
            }
        }
        return best;
    }

    private void UpdateEnemyPanel(HitBody target)
    {
        Health health = target != null ? target.Health : null;
        enemyPanel.SetActive(health != null);
        if (health == null)
            return;

        enemyName.text = health.IsDead ? $"{health.DisplayName}  (down)" : health.DisplayName;
        enemyHealthBar.Set(health.Current, health.Max, healthColour, $"{health.Current:0}/{health.Max:0}");

        PoiseComponent poise = health.GetComponent<PoiseComponent>();
        enemyPoiseBar.Background.gameObject.SetActive(poise != null);
        if (poise != null)
        {
            enemyPoiseBar.Set(poise.Current, poise.Max, poiseColour, "");
            enemyPoiseBar.Flash(poise.IsStaggered, staggerFlashColour, Pulse(6f) * 0.8f);
        }
    }

    // ------------------------------------------------------------ Lock-on

    private void UpdateReticle()
    {
        Camera cam = Camera.main;
        bool show = player.IsLockedOn && cam != null;
        Vector3 screen = show ? cam.WorldToScreenPoint(player.LockPoint) : Vector3.zero;
        show &= screen.z > 0f;   // not behind the camera
        reticle.gameObject.SetActive(show);
        if (!show)
            return;

        RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screen, null, out Vector2 local);
        reticle.anchoredPosition = local;

        // Everything in the player's frame: the enemy's own Left is on the
        // player's right, so enemy directions are mirrored (GuardMath).
        GameObject target = player.LockTarget.gameObject;
        IGuard enemyGuard = target.GetComponentInParent<IGuard>();
        TrainingDummy dummy = target.GetComponentInParent<TrainingDummy>();
        bool incoming = dummy != null && dummy.IsWindingUp;
        GuardDirection incomingSide = incoming ? GuardMath.Mirror(dummy.AttackDirection) : GuardDirection.Top;
        bool enemyBlocking = enemyGuard != null && enemyGuard.IsBlocking;
        GuardDirection blockedSide = enemyBlocking ? GuardMath.Mirror(enemyGuard.Guard) : GuardDirection.Top;

        for (int i = 0; i < 3; i++)
        {
            var side = (GuardDirection)i;
            Color c = side == player.Guard ? guardActiveColour : guardIdleColour;
            if (incoming && side == incomingSide)
                c = Color.Lerp(incomingColour, Color.white, Pulse(10f) * 0.5f);
            guardMarks[i].color = c;
            enemyGuardDots[i].enabled = enemyBlocking && side == blockedSide;
        }
    }

    // ------------------------------------------------------------ Building

    private static readonly Color BarBackground = new Color(0f, 0f, 0f, 0.6f);
    private const float BarInset = 2f;   // canvas units between a bar's edge and its fill

    private void Build()
    {
        var canvasGo = new GameObject("HUD Canvas", typeof(RectTransform));
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        canvasRect = (RectTransform)canvasGo.transform;

        // Player: bottom left.
        healthBar = MakeBar(canvasRect, "Player Health", new Vector2(0f, 0f), new Vector2(40f, 74f), new Vector2(380f, 24f), true);
        staminaBar = MakeBar(canvasRect, "Player Stamina", new Vector2(0f, 0f), new Vector2(40f, 54f), new Vector2(320f, 12f), false);

        // Enemy: top centre.
        var panel = NewRect("Enemy", canvasRect, new Vector2(0.5f, 1f), new Vector2(0f, -40f), new Vector2(520f, 80f));
        panel.pivot = new Vector2(0.5f, 1f);
        enemyPanel = panel.gameObject;
        enemyName = MakeText(panel, "Name", new Vector2(0.5f, 1f), new Vector2(0f, 0f), new Vector2(520f, 26f), 20, TextAnchor.UpperCenter);
        enemyHealthBar = MakeBar(panel, "Enemy Health", new Vector2(0.5f, 1f), new Vector2(-250f, -30f), new Vector2(500f, 20f), true, centred: true);
        enemyPoiseBar = MakeBar(panel, "Enemy Poise", new Vector2(0.5f, 1f), new Vector2(-250f, -56f), new Vector2(500f, 8f), false, centred: true);

        // Reticle and guard marks, moved to the lock point each frame.
        // Anchored at the canvas centre, which is where ScreenPointToLocalPointInRectangle measures from.
        reticle = NewRect("Reticle", canvasRect, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        float s = 9f;
        MakeImage(reticle, "Tick L", new Vector2(-s, 0f), new Vector2(7f, 2f), reticleColour);
        MakeImage(reticle, "Tick R", new Vector2(s, 0f), new Vector2(7f, 2f), reticleColour);
        MakeImage(reticle, "Tick U", new Vector2(0f, s), new Vector2(2f, 7f), reticleColour);
        MakeImage(reticle, "Tick D", new Vector2(0f, -s), new Vector2(2f, 7f), reticleColour);

        float r = guardMarkRadius;
        guardMarks[(int)GuardDirection.Left] = MakeImage(reticle, "Guard Left", new Vector2(-r, 0f), new Vector2(7f, 34f), guardIdleColour);
        guardMarks[(int)GuardDirection.Right] = MakeImage(reticle, "Guard Right", new Vector2(r, 0f), new Vector2(7f, 34f), guardIdleColour);
        guardMarks[(int)GuardDirection.Top] = MakeImage(reticle, "Guard Top", new Vector2(0f, r), new Vector2(34f, 7f), guardIdleColour);
        float dot = r + 16f;
        enemyGuardDots[(int)GuardDirection.Left] = MakeImage(reticle, "Enemy Guard Left", new Vector2(-dot, 0f), new Vector2(10f, 10f), enemyGuardColour);
        enemyGuardDots[(int)GuardDirection.Right] = MakeImage(reticle, "Enemy Guard Right", new Vector2(dot, 0f), new Vector2(10f, 10f), enemyGuardColour);
        enemyGuardDots[(int)GuardDirection.Top] = MakeImage(reticle, "Enemy Guard Top", new Vector2(0f, dot), new Vector2(10f, 10f), enemyGuardColour);
        foreach (Image d in enemyGuardDots)
            d.enabled = false;
        reticle.gameObject.SetActive(false);
    }

    // A bar whose left edge sits at 'position' from the anchor (or whose
    // left edge is given relative to a centred anchor).
    private Bar MakeBar(RectTransform parent, string barName, Vector2 anchor, Vector2 position, Vector2 size,
                        bool withLabel, bool centred = false)
    {
        RectTransform back = NewRect(barName, parent, anchor, position, size);
        back.pivot = new Vector2(0f, centred ? 1f : 0f);
        var background = back.gameObject.AddComponent<Image>();
        background.color = BarBackground;
        background.raycastTarget = false;

        var fill = new GameObject("Fill", typeof(RectTransform)).GetComponent<RectTransform>();
        fill.SetParent(back, false);
        fill.anchorMin = Vector2.zero;
        fill.anchorMax = Vector2.one;
        fill.offsetMin = new Vector2(BarInset, BarInset);
        fill.offsetMax = new Vector2(-BarInset, -BarInset);
        var bar = new Bar { Background = background, Fill = fill, FillImage = fill.gameObject.AddComponent<Image>() };
        bar.FillImage.raycastTarget = false;

        if (withLabel)
        {
            bar.Label = MakeText(back, "Label", Vector2.zero, new Vector2(8f, 0f), Vector2.zero, 15, TextAnchor.MiddleLeft);
            RectTransform lr = bar.Label.rectTransform;
            lr.anchorMin = Vector2.zero;
            lr.anchorMax = Vector2.one;
            lr.offsetMin = new Vector2(8f, 0f);
            lr.offsetMax = Vector2.zero;
        }
        return bar;
    }

    private Text MakeText(RectTransform parent, string textName, Vector2 anchor, Vector2 position, Vector2 size,
                          int fontSize, TextAnchor alignment)
    {
        RectTransform rt = NewRect(textName, parent, anchor, position, size);
        rt.pivot = new Vector2(0.5f, 1f);
        var text = rt.gameObject.AddComponent<Text>();
        text.font = font;
        text.fontSize = fontSize;
        text.alignment = alignment;
        text.color = Color.white;
        text.raycastTarget = false;
        rt.gameObject.AddComponent<Shadow>();
        return text;
    }

    private static Image MakeImage(RectTransform parent, string imageName, Vector2 position, Vector2 size, Color colour)
    {
        RectTransform rt = NewRect(imageName, parent, new Vector2(0.5f, 0.5f), position, size);
        var image = rt.gameObject.AddComponent<Image>();
        image.color = colour;
        image.raycastTarget = false;
        return image;
    }

    private static RectTransform NewRect(string rectName, RectTransform parent, Vector2 anchor, Vector2 position, Vector2 size)
    {
        var rt = new GameObject(rectName, typeof(RectTransform)).GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = anchor;
        rt.anchoredPosition = position;
        rt.sizeDelta = size;
        return rt;
    }

    // 0-1-0 wave at 'speed' (radians per second), for flashing.
    private static float Pulse(float speed)
    {
        return 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * speed);
    }
}
