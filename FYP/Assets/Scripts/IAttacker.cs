/// <summary>
/// Anything that attacks from a side: fighters (CombatStateMachine) and the
/// training dummy. CombatHud reads it to warn which side an attack is coming
/// from.
/// </summary>
public interface IAttacker
{
    /// <summary>An attack has started and its blade is not dangerous yet.</summary>
    bool IsWindingUp { get; }

    /// <summary>The side the current (or last) attack comes from, from the attacker's point of view.</summary>
    GuardDirection AttackDirection { get; }
}
