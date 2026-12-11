using UnityEngine;

/// <summary>
/// The three attack and guard directions (GDD section 4). Each fighter's
/// direction is from their own point of view: a Right attack starts on the
/// attacker's right. The numbers are the Animator's AttackIndex for the
/// matching light swing, so don't reorder them.
/// </summary>
public enum GuardDirection
{
    Left = 0,
    Right = 1,
    Top = 2
}

/// <summary>
/// Pure rules for guard directions: which guard stops which attack, and how
/// a mouse flick or a stick push picks a direction.
/// </summary>
public static class GuardMath
{
    /// <summary>
    /// True if a guard in 'guard' stops an attack from 'attack'. The fighters
    /// face each other, so an attack from the attacker's right arrives on the
    /// defender's left: Left and Right are mirrored, Top matches Top. (This
    /// is also the side the defender sees the attack come from on screen.)
    /// </summary>
    public static bool Blocks(GuardDirection guard, GuardDirection attack)
    {
        return guard == Mirror(attack);
    }

    /// <summary>The same direction seen from the other fighter: Left and Right swap.</summary>
    public static GuardDirection Mirror(GuardDirection direction)
    {
        switch (direction)
        {
            case GuardDirection.Left:  return GuardDirection.Right;
            case GuardDirection.Right: return GuardDirection.Left;
            default:                   return direction;
        }
    }

    /// <summary>
    /// Reads a direction from a flick or stick push in screen terms (x right,
    /// y up). Returns false if 'input' is shorter than 'threshold' or points
    /// mostly downward (there is no bottom guard). Mostly up = Top, otherwise
    /// the side it points to; an exact diagonal counts as the side.
    /// 'direction' only means something when this returns true.
    /// </summary>
    public static bool TryReadDirection(Vector2 input, float threshold, out GuardDirection direction)
    {
        direction = GuardDirection.Top;
        float lengthSq = input.sqrMagnitude;
        // The second check stops a zero threshold reading "no movement" as a direction.
        if (lengthSq < threshold * threshold || lengthSq <= 0f)
            return false;

        if (Mathf.Abs(input.x) >= Mathf.Abs(input.y))
        {
            direction = input.x < 0f ? GuardDirection.Left : GuardDirection.Right;
            return true;
        }
        if (input.y > 0f)
        {
            direction = GuardDirection.Top;
            return true;
        }
        return false;   // mostly downward
    }
}
