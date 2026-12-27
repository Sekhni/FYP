using NUnit.Framework;

/// <summary>Tests for the riposte timing in GDD section 4 (RiposteWindow).</summary>
public class RiposteWindowTests
{
    private const float Tol = 1e-4f;

    private static RiposteWindow NewWindow() => new RiposteWindow(1.2f);

    [Test]
    public void StartsClosed()
    {
        RiposteWindow r = NewWindow();
        Assert.IsFalse(r.IsOpen);
        Assert.IsFalse(r.TryUse());
    }

    [Test]
    public void AttackInsideTheWindowIsARiposte()
    {
        RiposteWindow r = NewWindow();
        r.Open();
        Assert.IsFalse(r.Tick(1.19f));
        Assert.IsTrue(r.TryUse());
    }

    [Test]
    public void OneParryGivesOneRiposte()
    {
        RiposteWindow r = NewWindow();
        r.Open();
        Assert.IsTrue(r.TryUse());
        Assert.IsFalse(r.IsOpen);
        Assert.IsFalse(r.TryUse());
    }

    [Test]
    public void AttackAfterTheWindowIsNotARiposte()
    {
        RiposteWindow r = NewWindow();
        r.Open();
        Assert.IsTrue(r.Tick(1.21f));
        Assert.IsFalse(r.TryUse());
    }

    [Test]
    public void FrameStepsCloseTheWindowExactlyAtItsLength()
    {
        RiposteWindow r = NewWindow();
        r.Open();
        for (int i = 0; i < 59; i++)
            Assert.IsFalse(r.Tick(0.02f));
        Assert.IsTrue(r.Tick(0.02f));   // 60 x 0.02 = 1.2
        Assert.IsFalse(r.IsOpen);
    }

    [Test]
    public void RunningOutIsReportedOnlyOnce()
    {
        RiposteWindow r = NewWindow();
        r.Open();
        Assert.IsTrue(r.Tick(2f));
        Assert.IsFalse(r.Tick(2f));
    }

    [Test]
    public void AnotherParryRestartsTheWindow()
    {
        RiposteWindow r = NewWindow();
        r.Open();
        r.Tick(1f);
        r.Open();
        Assert.AreEqual(1.2f, r.TimeLeft, Tol);   // restarted, not added up
    }

    [Test]
    public void CloseEndsTheWindowWithNoRiposte()
    {
        RiposteWindow r = NewWindow();
        r.Open();
        r.Close();
        Assert.IsFalse(r.TryUse());
        Assert.IsFalse(r.Tick(2f));   // closed, so it can't also run out
    }

    [Test]
    public void ZeroOrNegativeTimeStepChangesNothing()
    {
        RiposteWindow r = NewWindow();
        r.Open();
        Assert.IsFalse(r.Tick(0f));
        Assert.IsFalse(r.Tick(-1f));
        Assert.AreEqual(1.2f, r.TimeLeft, Tol);
    }

    [TestCase(0f)]
    [TestCase(-1f)]
    public void ZeroOrNegativeLengthTurnsRipostesOff(float length)
    {
        var r = new RiposteWindow(length);
        r.Open();
        Assert.IsFalse(r.IsOpen);
        Assert.IsFalse(r.TryUse());
    }
}
