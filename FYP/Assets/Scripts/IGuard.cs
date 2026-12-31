/// <summary>
/// Anything that can hold a guard: the player and the enemies
/// (CombatStateMachine) and the training dummy. Health reads it on the same
/// GameObject to decide whether an attack is blocked (see DefenceRules).
/// </summary>
public interface IGuard
{
    /// <summary>True while the guard is up.</summary>
    bool IsBlocking { get; }

    /// <summary>The side the guard covers, from this fighter's point of view.</summary>
    GuardDirection Guard { get; }
}
