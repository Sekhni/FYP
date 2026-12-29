using NUnit.Framework;
using UnityEngine;

/// <summary>Tests for the combat rules in GDD section 4: guard directions, stamina, poise and hit resolution.</summary>
public class CombatRulesTests
{
    private const float Tol = 1e-4f;

    // ------------------------------------------------------------ GuardMath

    [TestCase(GuardDirection.Right, GuardDirection.Left)]
    [TestCase(GuardDirection.Left, GuardDirection.Right)]
    [TestCase(GuardDirection.Top, GuardDirection.Top)]
    public void Guard_BlocksTheMirroredSide(GuardDirection guard, GuardDirection attack)
    {
        Assert.IsTrue(GuardMath.Blocks(guard, attack));
    }

    [TestCase(GuardDirection.Left, GuardDirection.Left)]
    [TestCase(GuardDirection.Right, GuardDirection.Right)]
    [TestCase(GuardDirection.Top, GuardDirection.Left)]
    [TestCase(GuardDirection.Left, GuardDirection.Top)]
    public void Guard_DoesNotBlockOtherSides(GuardDirection guard, GuardDirection attack)
    {
        Assert.IsFalse(GuardMath.Blocks(guard, attack));
    }

    [Test]
    public void Mirror_TwiceIsTheSame()
    {
        foreach (GuardDirection d in new[] { GuardDirection.Left, GuardDirection.Right, GuardDirection.Top })
            Assert.AreEqual(d, GuardMath.Mirror(GuardMath.Mirror(d)));
    }

    [TestCase(-10f, 0f, GuardDirection.Left)]
    [TestCase(10f, 0f, GuardDirection.Right)]
    [TestCase(0f, 10f, GuardDirection.Top)]
    [TestCase(-4f, 9f, GuardDirection.Top)]
    [TestCase(9f, 4f, GuardDirection.Right)]
    [TestCase(-6f, 6f, GuardDirection.Left)]    // exact diagonal counts as the side
    [TestCase(7f, -5f, GuardDirection.Right)]   // down-right is still mostly right
    public void ReadDirection_PicksTheMainAxis(float x, float y, GuardDirection expected)
    {
        Assert.IsTrue(GuardMath.TryReadDirection(new Vector2(x, y), 5f, out GuardDirection d));
        Assert.AreEqual(expected, d);
    }

    [Test]
    public void ReadDirection_ExactlyAtThresholdCounts()
    {
        Assert.IsTrue(GuardMath.TryReadDirection(new Vector2(0f, 5f), 5f, out GuardDirection d));
        Assert.AreEqual(GuardDirection.Top, d);
    }

    [Test]
    public void ReadDirection_DownLeftIsLeft()
    {
        Assert.IsTrue(GuardMath.TryReadDirection(new Vector2(-7f, -5f), 5f, out GuardDirection d));
        Assert.AreEqual(GuardDirection.Left, d);
    }

    [Test]
    public void ReadDirection_IgnoresSmallMovement()
    {
        Assert.IsFalse(GuardMath.TryReadDirection(new Vector2(3f, 3f), 5f, out _));
    }

    [Test]
    public void ReadDirection_IgnoresDownward()
    {
        Assert.IsFalse(GuardMath.TryReadDirection(new Vector2(1f, -10f), 5f, out _));
    }

    [Test]
    public void ReadDirection_ZeroThresholdIgnoresNoMovement()
    {
        Assert.IsFalse(GuardMath.TryReadDirection(Vector2.zero, 0f, out _));
    }

    // ------------------------------------------------------------ StaminaPool

    [Test]
    public void Stamina_StartsFull()
    {
        var s = new StaminaPool(100f, 25f, 0.8f);
        Assert.AreEqual(100f, s.Current, Tol);
        Assert.IsFalse(s.IsEmpty);
    }

    [Test]
    public void Stamina_SpendingMoreThanIsLeftStopsAtZero()
    {
        var s = new StaminaPool(100f, 25f, 0.8f);
        Assert.IsTrue(s.TrySpend(90f));
        Assert.IsTrue(s.TrySpend(30f));   // 10 left: still allowed
        Assert.AreEqual(0f, s.Current, Tol);
        Assert.IsTrue(s.IsEmpty);
    }

    [Test]
    public void Stamina_CannotActWhenEmpty()
    {
        var s = new StaminaPool(100f, 25f, 0.8f);
        s.Spend(100f);
        Assert.IsFalse(s.TrySpend(15f));
        Assert.AreEqual(0f, s.Current, Tol);
    }

    [Test]
    public void Stamina_WaitsForTheDelayBeforeRegenerating()
    {
        var s = new StaminaPool(100f, 25f, 0.8f);
        s.Spend(50f);
        s.Tick(0.79f);
        Assert.AreEqual(50f, s.Current, Tol);
        s.Tick(0.21f);   // 0.2 s past the delay
        Assert.AreEqual(55f, s.Current, Tol);
    }

    [Test]
    public void Stamina_RegenDoesNotDependOnFrameRate()
    {
        var big = new StaminaPool(100f, 25f, 0.8f);
        var small = new StaminaPool(100f, 25f, 0.8f);
        big.Spend(80f);
        small.Spend(80f);
        big.Tick(1.5f);
        for (int i = 0; i < 150; i++)
            small.Tick(0.01f);
        Assert.AreEqual(big.Current, small.Current, 1e-3f);
        Assert.AreEqual(20f + 25f * 0.7f, big.Current, Tol);
    }

    [Test]
    public void Stamina_SpendingRestartsTheDelay()
    {
        var s = new StaminaPool(100f, 25f, 0.8f);
        s.Spend(50f);
        s.Tick(0.7f);
        s.Spend(10f);
        s.Tick(0.7f);
        Assert.AreEqual(40f, s.Current, Tol);
    }

    [Test]
    public void Stamina_DoesNotRegenerateWhileActing()
    {
        var s = new StaminaPool(100f, 15f, 0.8f);
        s.Spend(50f);
        s.Tick(3f, canRegenerate: false);   // a long attack or block
        Assert.AreEqual(50f, s.Current, Tol);
    }

    [Test]
    public void Stamina_DelayStartsAgainAfterActing()
    {
        var s = new StaminaPool(100f, 15f, 0.8f);
        s.Spend(50f);
        s.Tick(2f);                         // waited out the delay and regained 18
        s.Tick(0.5f, canRegenerate: false); // then acted (blocked) without spending
        s.Tick(0.79f);                      // the delay runs again from the end of the action
        Assert.AreEqual(50f + 15f * 1.2f, s.Current, Tol);
        s.Tick(0.21f);
        Assert.AreEqual(50f + 15f * 1.4f, s.Current, Tol);
    }

    [Test]
    public void Stamina_StopsAtMax()
    {
        var s = new StaminaPool(100f, 25f, 0.8f);
        s.Spend(10f);
        s.Tick(10f);
        Assert.AreEqual(100f, s.Current, Tol);
    }

    [Test]
    public void Stamina_RefillIsImmediate()
    {
        var s = new StaminaPool(100f, 25f, 0.8f);
        s.Spend(100f);
        s.Refill();
        Assert.AreEqual(100f, s.Current, Tol);
    }

    [Test]
    public void Stamina_GiveBackReturnsPartOfACost()
    {
        var s = new StaminaPool(100f, 15f, 0.8f);
        s.Spend(30f);
        s.GiveBack(15f);
        Assert.AreEqual(85f, s.Current, Tol);
    }

    [Test]
    public void Stamina_GiveBackStopsAtMaxAndIgnoresNegativeAmounts()
    {
        var s = new StaminaPool(100f, 15f, 0.8f);
        s.Spend(5f);
        s.GiveBack(-10f);
        Assert.AreEqual(95f, s.Current, Tol);
        s.GiveBack(50f);
        Assert.AreEqual(100f, s.Current, Tol);
    }

    [Test]
    public void Stamina_GiveBackDoesNotRestartTheDelay()
    {
        var s = new StaminaPool(100f, 15f, 0.8f);
        s.Spend(50f);
        s.Tick(0.8f);
        s.GiveBack(10f);
        s.Tick(1f);
        Assert.AreEqual(75f, s.Current, Tol);
    }

    // ------------------------------------------------------------ PoisePool

    [Test]
    public void Poise_BreaksAtZeroAndStaggers()
    {
        var p = new PoisePool(100f, 10f, 3f, 1.5f);
        Assert.IsFalse(p.Damage(60f));
        Assert.IsTrue(p.Damage(60f));
        Assert.IsTrue(p.IsStaggered);
        Assert.AreEqual(0f, p.Current, Tol);
    }

    [Test]
    public void Poise_IgnoresDamageWhileStaggered()
    {
        var p = new PoisePool(100f, 10f, 3f, 1.5f);
        p.Damage(100f);
        Assert.IsFalse(p.Damage(50f));
        Assert.AreEqual(1.5f, p.StaggerTimeLeft, Tol);
    }

    [Test]
    public void Poise_ResetsWhenTheStaggerEnds()
    {
        var p = new PoisePool(100f, 10f, 3f, 1.5f);
        p.Damage(100f);
        Assert.IsFalse(p.Tick(1.4f));
        Assert.IsTrue(p.IsStaggered);
        Assert.IsTrue(p.Tick(0.2f));
        Assert.IsFalse(p.IsStaggered);
        Assert.AreEqual(100f, p.Current, Tol);
    }

    [Test]
    public void Poise_DoesNotRegenerateDuringAStaggerOrItsLastStep()
    {
        var p = new PoisePool(100f, 10f, 0f, 1.5f);
        p.Damage(100f);
        p.Tick(1f);
        Assert.AreEqual(0f, p.Current, Tol);
        Assert.IsTrue(p.Tick(2f));   // the stagger ends 0.5 s into this step
        Assert.AreEqual(100f, p.Current, Tol);
        Assert.IsFalse(p.IsStaggered);
    }

    [Test]
    public void Poise_ZeroStaggerDurationStillStaggers()
    {
        var p = new PoisePool(100f, 10f, 3f, 0f);
        Assert.IsTrue(p.Damage(100f));
        Assert.IsTrue(p.IsStaggered);
    }

    [Test]
    public void Poise_RegeneratesAfterTheDelay()
    {
        var p = new PoisePool(100f, 10f, 3f, 1.5f);
        p.Damage(40f);
        p.Tick(3f);
        Assert.AreEqual(60f, p.Current, Tol);
        p.Tick(1f);
        Assert.AreEqual(70f, p.Current, Tol);
    }

    [Test]
    public void Poise_ZeroRegenOnlyResetsThroughStagger()
    {
        var p = new PoisePool(100f, 0f, 3f, 1.5f);
        p.Damage(40f);
        p.Tick(100f);
        Assert.AreEqual(60f, p.Current, Tol);
    }

    [Test]
    public void Poise_RefillClearsTheStagger()
    {
        var p = new PoisePool(100f, 10f, 3f, 1.5f);
        p.Damage(100f);
        p.Refill();
        Assert.IsFalse(p.IsStaggered);
        Assert.AreEqual(100f, p.Current, Tol);
    }

    // ------------------------------------------------------------ DefenceRules

    // Default rules; tests must not change its fields.
    private static readonly DefenceRules Rules = new DefenceRules();

    private static DefenderState Guarding(GuardDirection guard, bool staminaEmpty = false)
    {
        return new DefenderState
        {
            IsBlocking = true,
            AttackerInFront = true,
            Guard = guard,
            StaminaEmpty = staminaEmpty,
        };
    }

    private static AttackInfo Light(GuardDirection dir) => new AttackInfo(20f, 15f, dir, false);
    private static AttackInfo Heavy(GuardDirection dir) => new AttackInfo(35f, 40f, dir, true);

    [Test]
    public void Resolve_NoGuardIsAFullHit()
    {
        HitOutcome o = Rules.Resolve(Light(GuardDirection.Left), new DefenderState());
        Assert.AreEqual(HitResult.Hit, o.Result);
        Assert.AreEqual(20f, o.Damage, Tol);
        Assert.AreEqual(15f, o.PoiseDamage, Tol);
        Assert.AreEqual(0f, o.StaminaCost, Tol);
    }

    [Test]
    public void Resolve_DeadIsIgnored()
    {
        HitOutcome o = Rules.Resolve(Light(GuardDirection.Left), new DefenderState { IsDead = true, IsDodging = true });
        Assert.AreEqual(HitResult.Ignored, o.Result);
        Assert.AreEqual(0f, o.Damage, Tol);
    }

    [Test]
    public void Resolve_DodgeBeatsEverything()
    {
        DefenderState d = Guarding(GuardDirection.Right);
        d.IsDodging = true;
        HitOutcome o = Rules.Resolve(Heavy(GuardDirection.Left), d);
        Assert.AreEqual(HitResult.Dodged, o.Result);
        Assert.AreEqual(0f, o.Damage, Tol);
        Assert.AreEqual(0f, o.StaminaCost, Tol);
        Assert.AreEqual(0f, o.PoiseDamage, Tol);
    }

    [Test]
    public void Resolve_RightGuardBlocksAndCostsStamina()
    {
        // The attacker's Left arrives on the defender's Right.
        HitOutcome o = Rules.Resolve(Light(GuardDirection.Left), Guarding(GuardDirection.Right));
        Assert.AreEqual(HitResult.Blocked, o.Result);
        Assert.AreEqual(0f, o.Damage, Tol);
        Assert.AreEqual(10f + 0.5f * 20f, o.StaminaCost, Tol);
        Assert.AreEqual(0f, o.PoiseDamage, Tol);   // blocked light attacks cost no poise
    }

    [Test]
    public void Resolve_BlockedHeavyStillDealsSomePoise()
    {
        HitOutcome o = Rules.Resolve(Heavy(GuardDirection.Top), Guarding(GuardDirection.Top));
        Assert.AreEqual(HitResult.Blocked, o.Result);
        Assert.AreEqual(40f * 0.5f, o.PoiseDamage, Tol);
        Assert.AreEqual(10f + 0.5f * 35f, o.StaminaCost, Tol);
    }

    [Test]
    public void Resolve_WrongGuardLandsReducedAndCostsMore()
    {
        HitOutcome o = Rules.Resolve(Light(GuardDirection.Left), Guarding(GuardDirection.Left));
        Assert.AreEqual(HitResult.Hit, o.Result);
        Assert.IsTrue(o.WrongGuard);
        Assert.AreEqual(20f * 0.75f, o.Damage, Tol);
        Assert.AreEqual((10f + 0.5f * 20f) * 1.5f, o.StaminaCost, Tol);
        Assert.AreEqual(15f, o.PoiseDamage, Tol);
    }

    [Test]
    public void Resolve_BlockCostCanBeMoreThanIsLeft()
    {
        // Any stamina left holds the block; the pool then stops at zero.
        HitOutcome o = Rules.Resolve(Heavy(GuardDirection.Top), Guarding(GuardDirection.Top));
        Assert.AreEqual(HitResult.Blocked, o.Result);
        Assert.AreEqual(27.5f, o.StaminaCost, Tol);
    }

    [Test]
    public void Resolve_EmptyStaminaBreaksTheGuard()
    {
        HitOutcome o = Rules.Resolve(Light(GuardDirection.Top), Guarding(GuardDirection.Top, staminaEmpty: true));
        Assert.AreEqual(HitResult.Hit, o.Result);
        Assert.IsTrue(o.GuardBroken);
        Assert.AreEqual(20f, o.Damage, Tol);
        Assert.AreEqual(15f, o.PoiseDamage, Tol);
    }

    [Test]
    public void Resolve_GuardFacingAwayDoesNotBlock()
    {
        DefenderState d = Guarding(GuardDirection.Top);
        d.AttackerInFront = false;
        HitOutcome o = Rules.Resolve(Light(GuardDirection.Top), d);
        Assert.AreEqual(HitResult.Hit, o.Result);
        Assert.IsFalse(o.WrongGuard);
        Assert.AreEqual(20f, o.Damage, Tol);
        Assert.AreEqual(0f, o.StaminaCost, Tol);
    }

    [Test]
    public void Resolve_StaggeredTakesBonusDamageAndCannotBlock()
    {
        DefenderState d = Guarding(GuardDirection.Top);
        d.IsStaggered = true;
        HitOutcome o = Rules.Resolve(Light(GuardDirection.Top), d);
        Assert.AreEqual(HitResult.Hit, o.Result);
        Assert.AreEqual(20f * 1.5f, o.Damage, Tol);
    }

    [Test]
    public void Resolve_EmptyWrongGuardIsNoBetterThanEmptyRightGuard()
    {
        HitOutcome o = Rules.Resolve(Light(GuardDirection.Left), Guarding(GuardDirection.Left, staminaEmpty: true));
        Assert.AreEqual(HitResult.Hit, o.Result);
        Assert.IsTrue(o.GuardBroken);
        Assert.IsFalse(o.WrongGuard);
        Assert.AreEqual(20f, o.Damage, Tol);
        Assert.AreEqual(0f, o.StaminaCost, Tol);
    }

    [Test]
    public void Resolve_StaggeredWithWrongGuardTakesFullBonusDamage()
    {
        DefenderState d = Guarding(GuardDirection.Left);
        d.IsStaggered = true;
        HitOutcome o = Rules.Resolve(Light(GuardDirection.Left), d);
        Assert.IsFalse(o.WrongGuard);
        Assert.AreEqual(30f, o.Damage, Tol);
    }

    [Test]
    public void Resolve_BlockedDamageShareLetsChipThrough()
    {
        var rules = new DefenceRules { blockedDamageShare = 0.25f };
        HitOutcome o = rules.Resolve(Light(GuardDirection.Top), Guarding(GuardDirection.Top));
        Assert.AreEqual(HitResult.Blocked, o.Result);
        Assert.AreEqual(5f, o.Damage, Tol);
    }

    // ------------------------------------------------------------ Parry

    // A parry window is open; block may or may not still be held.
    private static DefenderState Parrying(GuardDirection guard, bool stillHeld)
    {
        DefenderState d = Guarding(guard);
        d.IsBlocking = stillHeld;
        d.ParryOpen = true;
        return d;
    }

    [Test]
    public void Resolve_ParryInTheRightDirectionCostsNothingAndHurtsTheAttacker()
    {
        // The attacker's Left arrives on the defender's Right.
        HitOutcome o = Rules.Resolve(Light(GuardDirection.Left), Parrying(GuardDirection.Right, stillHeld: true));
        Assert.AreEqual(HitResult.Parried, o.Result);
        Assert.AreEqual(0f, o.Damage, Tol);
        Assert.AreEqual(0f, o.StaminaCost, Tol);
        Assert.AreEqual(0f, o.PoiseDamage, Tol);
        Assert.AreEqual(40f, o.AttackerPoiseDamage, Tol);
    }

    [Test]
    public void Resolve_TappedParryWorksWithBlockAlreadyLetGo()
    {
        HitOutcome o = Rules.Resolve(Light(GuardDirection.Top), Parrying(GuardDirection.Top, stillHeld: false));
        Assert.AreEqual(HitResult.Parried, o.Result);
    }

    [Test]
    public void Resolve_HeavyAttacksCanBeParried()
    {
        HitOutcome o = Rules.Resolve(Heavy(GuardDirection.Top), Parrying(GuardDirection.Top, stillHeld: true));
        Assert.AreEqual(HitResult.Parried, o.Result);
        Assert.AreEqual(0f, o.PoiseDamage, Tol);
    }

    [Test]
    public void Resolve_ParryWorksWithEmptyStamina()
    {
        DefenderState d = Parrying(GuardDirection.Top, stillHeld: true);
        d.StaminaEmpty = true;
        HitOutcome o = Rules.Resolve(Light(GuardDirection.Top), d);
        Assert.AreEqual(HitResult.Parried, o.Result);
        Assert.AreEqual(0f, o.Damage, Tol);
    }

    [Test]
    public void Resolve_WrongDirectionParryWhileHeldIsAWrongGuard()
    {
        HitOutcome o = Rules.Resolve(Light(GuardDirection.Left), Parrying(GuardDirection.Left, stillHeld: true));
        Assert.AreEqual(HitResult.Hit, o.Result);
        Assert.IsTrue(o.WrongGuard);
        Assert.AreEqual(0f, o.AttackerPoiseDamage, Tol);
    }

    [Test]
    public void Resolve_WrongDirectionTapIsAFullHit()
    {
        HitOutcome o = Rules.Resolve(Light(GuardDirection.Left), Parrying(GuardDirection.Left, stillHeld: false));
        Assert.AreEqual(HitResult.Hit, o.Result);
        Assert.IsFalse(o.WrongGuard);
        Assert.AreEqual(20f, o.Damage, Tol);
        Assert.AreEqual(0f, o.AttackerPoiseDamage, Tol);
    }

    [Test]
    public void Resolve_ParryFacingAwayFails()
    {
        DefenderState d = Parrying(GuardDirection.Top, stillHeld: false);
        d.AttackerInFront = false;
        HitOutcome o = Rules.Resolve(Light(GuardDirection.Top), d);
        Assert.AreEqual(HitResult.Hit, o.Result);
        Assert.AreEqual(20f, o.Damage, Tol);
    }

    [Test]
    public void Resolve_StaggeredCannotParry()
    {
        DefenderState d = Parrying(GuardDirection.Top, stillHeld: false);
        d.IsStaggered = true;
        HitOutcome o = Rules.Resolve(Light(GuardDirection.Top), d);
        Assert.AreEqual(HitResult.Hit, o.Result);
        Assert.AreEqual(30f, o.Damage, Tol);
    }

    [Test]
    public void Resolve_DodgeComesBeforeParry()
    {
        DefenderState d = Parrying(GuardDirection.Top, stillHeld: true);
        d.IsDodging = true;
        HitOutcome o = Rules.Resolve(Light(GuardDirection.Top), d);
        Assert.AreEqual(HitResult.Dodged, o.Result);
        Assert.AreEqual(0f, o.AttackerPoiseDamage, Tol);
    }

    [Test]
    public void Resolve_DeadCannotParry()
    {
        DefenderState d = Parrying(GuardDirection.Top, stillHeld: true);
        d.IsDead = true;
        HitOutcome o = Rules.Resolve(Light(GuardDirection.Top), d);
        Assert.AreEqual(HitResult.Ignored, o.Result);
        Assert.AreEqual(0f, o.AttackerPoiseDamage, Tol);
    }

    [Test]
    public void Resolve_WrongDirectionParryWithEmptyStaminaBreaksTheGuard()
    {
        DefenderState d = Parrying(GuardDirection.Left, stillHeld: true);
        d.StaminaEmpty = true;
        HitOutcome o = Rules.Resolve(Light(GuardDirection.Left), d);
        Assert.AreEqual(HitResult.Hit, o.Result);
        Assert.IsTrue(o.GuardBroken);
        Assert.AreEqual(20f, o.Damage, Tol);
    }

    [Test]
    public void Resolve_ParryPoiseDamageCanBeTuned()
    {
        var rules = new DefenceRules { parryPoiseDamage = 25f };
        HitOutcome o = rules.Resolve(Light(GuardDirection.Top), Parrying(GuardDirection.Top, stillHeld: true));
        Assert.AreEqual(25f, o.AttackerPoiseDamage, Tol);
    }
}
