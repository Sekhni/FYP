using NUnit.Framework;

/// <summary>Tests for the enemy's reaction delay in GDD section 5 (ReactionDelay).</summary>
public class ReactionDelayTests
{
    private ReactionDelay reaction;

    [SetUp]
    public void SetUp()
    {
        reaction = new ReactionDelay();
        reaction.Reset(View(PlayerStance.Neutral), 0f);
    }

    private static OpponentView View(PlayerStance stance, GuardDirection attackSide = GuardDirection.Left)
        => new OpponentView { Stance = stance, Guard = GuardDirection.Top, AttackSide = attackSide };

    [Test]
    public void ResetIsNoticedAtOnce()
    {
        reaction.Reset(View(PlayerStance.Guarding), 5f);
        Assert.AreEqual(PlayerStance.Guarding, reaction.Noticed.Stance);
        Assert.AreEqual(5f, reaction.NoticedStart);
        Assert.IsFalse(reaction.Tick(5f));
    }

    [Test]
    public void AChangeIsNoticedOnlyAfterTheDelay()
    {
        reaction.Observe(View(PlayerStance.WindingUp), 1f, 0.3f);
        Assert.IsFalse(reaction.Tick(1.29f));
        Assert.AreEqual(PlayerStance.Neutral, reaction.Noticed.Stance);
        Assert.IsTrue(reaction.Tick(1.31f));
        Assert.AreEqual(PlayerStance.WindingUp, reaction.Noticed.Stance);
        Assert.IsFalse(reaction.Tick(1.32f), "noticed only once");
    }

    [Test]
    public void ItKnowsWhenTheChangeReallyHappened()
    {
        reaction.Observe(View(PlayerStance.WindingUp), 1f, 0.3f);
        reaction.Tick(1.5f);
        Assert.AreEqual(1f, reaction.NoticedStart);
    }

    [Test]
    public void SeeingTheSameThingAgainDoesNotRestartTheDelay()
    {
        reaction.Observe(View(PlayerStance.WindingUp), 1f, 0.3f);
        reaction.Observe(View(PlayerStance.WindingUp), 1.2f, 0.3f);
        Assert.IsTrue(reaction.Tick(1.31f));
        Assert.IsFalse(reaction.Tick(2f));
    }

    [Test]
    public void AFeintIsStillSeenAsAWindUpFirst()
    {
        reaction.Observe(View(PlayerStance.WindingUp), 1f, 0.3f);
        reaction.Observe(View(PlayerStance.Neutral), 1.1f, 0.3f);
        reaction.Tick(1.35f);
        Assert.AreEqual(PlayerStance.WindingUp, reaction.Noticed.Stance);
        reaction.Tick(1.41f);
        Assert.AreEqual(PlayerStance.Neutral, reaction.Noticed.Stance);
    }

    [Test]
    public void AShorterDelayNeverOvertakesAnEarlierChange()
    {
        reaction.Observe(View(PlayerStance.WindingUp), 1f, 0.4f);
        reaction.Observe(View(PlayerStance.Striking), 1.05f, 0.1f);
        Assert.IsFalse(reaction.Tick(1.2f));
        Assert.IsTrue(reaction.Tick(1.41f));
        Assert.AreEqual(PlayerStance.WindingUp, reaction.Noticed.Stance, "one change per Tick, oldest first");
        Assert.IsTrue(reaction.Tick(1.42f));
        Assert.AreEqual(PlayerStance.Striking, reaction.Noticed.Stance);
    }

    [Test]
    public void MovingTheGuardDuringAWindUpKeepsItsStartTime()
    {
        OpponentView windUp = View(PlayerStance.WindingUp);
        reaction.Observe(windUp, 1f, 0.3f);
        windUp.Guard = GuardDirection.Right;
        reaction.Observe(windUp, 1.2f, 0.3f);
        reaction.Tick(1.31f);
        Assert.IsTrue(reaction.Tick(1.51f), "the new guard is noticed");
        Assert.AreEqual(GuardDirection.Right, reaction.Noticed.Guard);
        Assert.AreEqual(1f, reaction.NoticedStart);
    }

    [Test]
    public void AHeavyAttackAfterALightOneIsAChange()
    {
        OpponentView windUp = View(PlayerStance.WindingUp);
        reaction.Reset(windUp, 0f);
        windUp.IsHeavy = true;
        reaction.Observe(windUp, 1f, 0.2f);
        Assert.IsTrue(reaction.Tick(1.21f));
        Assert.IsTrue(reaction.Noticed.IsHeavy);
        Assert.AreEqual(1f, reaction.NoticedStart);
    }

    [Test]
    public void AnotherAttackSideIsAChange()
    {
        reaction.Reset(View(PlayerStance.WindingUp), 0f);
        reaction.Observe(View(PlayerStance.WindingUp, GuardDirection.Right), 1f, 0.2f);
        Assert.IsTrue(reaction.Tick(1.21f));
        Assert.AreEqual(GuardDirection.Right, reaction.Noticed.AttackSide);
    }

    [Test]
    public void ResetForgetsChangesStillOnTheWay()
    {
        reaction.Observe(View(PlayerStance.WindingUp), 1f, 0.3f);
        reaction.Reset(View(PlayerStance.Neutral), 1.1f);
        Assert.IsFalse(reaction.Tick(2f));
        Assert.AreEqual(PlayerStance.Neutral, reaction.Noticed.Stance);
    }

    [Test]
    public void ANegativeDelayCountsAsNone()
    {
        reaction.Observe(View(PlayerStance.Dodging), 1f, -1f);
        Assert.IsTrue(reaction.Tick(1f));
    }
}
