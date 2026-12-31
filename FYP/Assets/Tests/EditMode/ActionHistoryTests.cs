using NUnit.Framework;

/// <summary>Tests for the enemy AI's memory of the player's actions in GDD section 5 (ActionHistory).</summary>
public class ActionHistoryTests
{
    private const float Tol = 1e-4f;

    [Test]
    public void StartsEmpty()
    {
        var h = new ActionHistory();
        Assert.AreEqual(0, h.Count);
        Assert.AreEqual(0, h.RepeatedAttacks());
        Assert.IsFalse(h.TryGetLastAttackSide(out _));
        Assert.AreEqual(0f, h.Share(ActionKind.LightAttack), Tol);
    }

    [Test]
    public void RemembersOnlyTheLastFive()
    {
        var h = new ActionHistory();
        h.Record(ActionKind.Roll);
        for (int i = 0; i < 5; i++)
            h.Record(ActionKind.Block);
        Assert.AreEqual(5, h.Count);
        Assert.AreEqual(0f, h.Share(ActionKind.Roll), Tol);
        Assert.AreEqual(1f, h.Share(ActionKind.Block), Tol);
    }

    [Test]
    public void ShareIsOutOfFiveEvenWhenNotFull()
    {
        var h = new ActionHistory();
        h.Record(ActionKind.Feint);
        Assert.AreEqual(0.2f, h.Share(ActionKind.Feint), Tol);
    }

    [Test]
    public void LastAttackSideLooksPastOtherActions()
    {
        var h = new ActionHistory();
        h.Record(ActionKind.LightAttack, GuardDirection.Right);
        h.Record(ActionKind.HeavyAttack, GuardDirection.Left);
        h.Record(ActionKind.Roll);
        Assert.IsTrue(h.TryGetLastAttackSide(out GuardDirection side));
        Assert.AreEqual(GuardDirection.Left, side);
    }

    [Test]
    public void CountsTheSameAttackInARow()
    {
        var h = new ActionHistory();
        h.Record(ActionKind.LightAttack, GuardDirection.Right);
        for (int i = 0; i < 3; i++)
            h.Record(ActionKind.LightAttack, GuardDirection.Left);
        Assert.AreEqual(3, h.RepeatedAttacks());
    }

    [Test]
    public void RepeatsStopCountingAtFive()
    {
        var h = new ActionHistory();
        for (int i = 0; i < 8; i++)
            h.Record(ActionKind.LightAttack, GuardDirection.Left);
        Assert.AreEqual(5, h.RepeatedAttacks());
    }

    [TestCase(ActionKind.LightAttack, GuardDirection.Right, 1)]   // another side
    [TestCase(ActionKind.HeavyAttack, GuardDirection.Left, 1)]    // another attack
    [TestCase(ActionKind.Roll, GuardDirection.Left, 0)]           // not an attack
    public void ADifferentActionEndsTheRun(ActionKind kind, GuardDirection side, int expected)
    {
        var h = new ActionHistory();
        h.Record(ActionKind.LightAttack, GuardDirection.Left);
        h.Record(ActionKind.LightAttack, GuardDirection.Left);
        h.Record(kind, side);
        Assert.AreEqual(expected, h.RepeatedAttacks());
    }

    [Test]
    public void ClearForgetsEverything()
    {
        var h = new ActionHistory();
        h.Record(ActionKind.LightAttack, GuardDirection.Left);
        h.Clear();
        Assert.AreEqual(0, h.Count);
        Assert.AreEqual(0, h.RepeatedAttacks());
        Assert.IsFalse(h.TryGetLastAttackSide(out _));
    }
}
