/// <summary>
/// A fighter that can be busy with an action. StaminaComponent reads it on
/// the same GameObject: stamina only regenerates while IsActing is false,
/// i.e. while idle or walking (GDD section 4).
/// </summary>
public interface IActing
{
    /// <summary>True while attacking, blocking, rolling, running, stunned or staggered.</summary>
    bool IsActing { get; }
}
