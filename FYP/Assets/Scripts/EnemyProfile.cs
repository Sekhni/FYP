using UnityEngine;

/// <summary>
/// What makes one enemy type different from another (GDD section 5), as an
/// asset, so an enemy can be tuned without changing code. EnemyBrain reads it.
/// Make one with Assets > Create > Blade and Reflex > Enemy Profile.
/// </summary>
[CreateAssetMenu(menuName = "Blade and Reflex/Enemy Profile", fileName = "Enemy Profile")]
public class EnemyProfile : ScriptableObject
{
    [Tooltip("What this enemy likes to do.")]
    public EnemyPersonality personality = new EnemyPersonality();

    [Header("Reactions")]
    [Tooltip("Average seconds before it notices what the player does (GDD section 5: 0.2 to 0.4). The main difficulty setting: lower is harder.")]
    [Min(0f)] public float reactionDelay = 0.3f;
    [Tooltip("Each reaction is up to this many seconds faster or slower than the average.")]
    [Min(0f)] public float reactionVariation = 0.1f;
    [Tooltip("Its parries are up to this many seconds too early or too late. A parry window is 0.18 s long, so above about 0.09 some of them miss.")]
    [Min(0f)] public float parryTimingError = 0.12f;

    [Header("Pauses")]
    [Tooltip("Chance that it takes a pause after an attack. During one it doesn't attack, so it mostly holds its guard.")]
    [Range(0f, 1f)] public float pauseChance = 0.4f;
    [Tooltip("Seconds a pause lasts.")]
    [Min(0f)] public float pauseTime = 1f;

    [Header("Stamina")]
    [Tooltip("Once its stamina runs out it is winded: it can't attack, block or feint (it can still back away or parry) until this share of its stamina is back. This is the player's chance to punish it.")]
    [Range(0f, 1f)] public float windedUntilStamina = 0.4f;
    [Tooltip("After this many hits while winded it gets that stamina back at once and guards for the pause time, so it can't be hit until it dies without a chance to defend itself.")]
    [Min(1)] public int windedHits = 2;

    /// <summary>A reaction delay for one change in what the player does.</summary>
    public float RollReactionDelay()
    {
        return Mathf.Max(0f, reactionDelay + Random.Range(-reactionVariation, reactionVariation));
    }
}
