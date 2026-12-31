using System.Collections;
using UnityEngine;

/// <summary>
/// A fixed routine to try out the enemy's body (EnemyController) before the
/// enemy AI exists: walk up, attack from a random side, block for a while,
/// back away, rest, repeat. It doesn't react to the player at all. EnemyBrain
/// will replace it (GDD section 5).
/// </summary>
[RequireComponent(typeof(EnemyController))]
public class EnemyDrill : MonoBehaviour
{
    [Tooltip("Only fights while the player is closer than this, in metres.")]
    [SerializeField] private float noticeRange = 10f;
    [Tooltip("Seconds it blocks after each attack.")]
    [SerializeField] private float guardTime = 1.5f;
    [Tooltip("Seconds it backs away after blocking.")]
    [SerializeField] private float retreatTime = 1f;
    [Tooltip("Seconds it stands still before the next round. Its stamina comes back while it backs away and rests.")]
    [SerializeField] private float restTime = 1.5f;

    private EnemyController enemy;
    private CombatStateMachine combat;

    private bool CanFight => !enemy.IsDead && enemy.HasTarget && enemy.DistanceToTarget <= noticeRange;

    private void Awake()
    {
        enemy = GetComponent<EnemyController>();
        combat = GetComponent<CombatStateMachine>();
    }

    private void OnEnable()
    {
        StartCoroutine(Drill());
    }

    private void OnDisable()
    {
        StopAllCoroutines();
        enemy.Stop();
        enemy.LowerGuard();
    }

    private IEnumerator Drill()
    {
        while (true)
        {
            // Also gives EnemyController time to find its target in Start.
            yield return null;

            if (CanFight)
                enemy.Approach();
            while (CanFight && !enemy.IsClose)
                yield return null;
            enemy.Stop();
            if (!CanFight)
                continue;

            if (enemy.Attack(RandomSide()))
            {
                // Until the swing is over, or whatever interrupted it.
                while (combat.State != CombatState.Idle)
                    yield return null;
                enemy.RaiseGuard(RandomSide());
                yield return new WaitForSeconds(guardTime);
                enemy.LowerGuard();
            }

            // Refused (out of stamina, or just been hit): back away and rest too.
            enemy.Retreat();
            yield return new WaitForSeconds(retreatTime);
            enemy.Stop();
            yield return new WaitForSeconds(restTime);
        }
    }

    private static GuardDirection RandomSide()
    {
        return (GuardDirection)Random.Range(0, 3);
    }
}
