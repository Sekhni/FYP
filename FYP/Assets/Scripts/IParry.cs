/// <summary>
/// A fighter that can parry (GDD section 4); implemented by
/// CombatStateMachine. Health reads it on the same GameObject when an attack
/// arrives, and tells it when a parry used up the window.
/// </summary>
public interface IParry
{
    /// <summary>A parry window is open now (see ParryWindow).</summary>
    bool IsParryOpen { get; }

    /// <summary>An attack from 'attacker' was parried: close the window, so one press parries one attack.</summary>
    void ConsumeParry(UnityEngine.Transform attacker);
}
