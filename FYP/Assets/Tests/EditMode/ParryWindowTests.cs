using NUnit.Framework;

/// <summary>Tests for the parry timing in GDD section 4 (ParryWindow).</summary>
public class ParryWindowTests
{
    private const float Tol = 1e-4f;

    private static ParryWindow NewWindow() => new ParryWindow(0.18f, 0.4f);

    [Test]
    public void StartsClosed()
    {
        ParryWindow p = NewWindow();
        Assert.IsFalse(p.IsOpen);
        Assert.IsFalse(p.InMissRecovery);
        Assert.IsFalse(p.TryParry());
    }

    [Test]
    public void PressOpensTheWindow()
    {
        ParryWindow p = NewWindow();
        Assert.IsTrue(p.Press());
        Assert.IsTrue(p.IsOpen);
    }

    [Test]
    public void AttackInsideTheWindowIsParried()
    {
        ParryWindow p = NewWindow();
        p.Press();
        p.Tick(0.17f);
        Assert.IsTrue(p.TryParry());
        Assert.IsFalse(p.IsOpen);   // one press parries one attack
        Assert.IsFalse(p.TryParry());
    }

    [Test]
    public void AttackAfterTheWindowIsNotParried()
    {
        ParryWindow p = NewWindow();
        p.Press();
        p.Tick(0.19f);
        Assert.IsFalse(p.IsOpen);
        Assert.IsFalse(p.TryParry());
    }

    [Test]
    public void WindowClosesExactlyAtItsLength()
    {
        ParryWindow p = NewWindow();
        p.Press();
        p.Tick(0.18f);
        Assert.IsFalse(p.IsOpen);
    }

    [Test]
    public void TapIsEnough()
    {
        ParryWindow p = NewWindow();
        p.Press();
        p.Tick(0.05f);
        p.Release();
        p.Tick(0.05f);
        Assert.IsTrue(p.TryParry());
    }

    [Test]
    public void SuccessfulParryIsNotAMiss()
    {
        ParryWindow p = NewWindow();
        p.Press();
        p.Release();
        p.Tick(0.1f);
        Assert.IsTrue(p.TryParry());
        Assert.IsFalse(p.Tick(0.2f));
        Assert.IsFalse(p.InMissRecovery);
        Assert.IsTrue(p.Press());   // can parry again straight away
    }

    [Test]
    public void HeldThroughTheWindowBecomesANormalBlock()
    {
        ParryWindow p = NewWindow();
        p.Press();
        Assert.IsFalse(p.Tick(0.3f));
        Assert.IsFalse(p.IsOpen);
        Assert.IsFalse(p.InMissRecovery);
        p.Release();
        Assert.IsFalse(p.Tick(0.1f));   // letting go later costs nothing
        Assert.IsFalse(p.InMissRecovery);
    }

    [Test]
    public void ReleasedWithNothingParriedIsAMiss()
    {
        ParryWindow p = NewWindow();
        p.Press();
        p.Release();
        Assert.IsFalse(p.Tick(0.1f));
        Assert.IsTrue(p.Tick(0.1f));    // the window runs out here
        Assert.IsTrue(p.InMissRecovery);
    }

    [Test]
    public void MissIsReportedOnlyOnce()
    {
        ParryWindow p = NewWindow();
        p.Press();
        p.Release();
        Assert.IsTrue(p.Tick(0.2f));
        Assert.IsFalse(p.Tick(0.1f));
        Assert.IsFalse(p.Tick(1f));
    }

    [Test]
    public void MissRecoveryBlocksANewWindowUntilItEnds()
    {
        ParryWindow p = NewWindow();
        p.Press();
        p.Release();
        Assert.IsTrue(p.Tick(0.18f));   // miss: 0.4 s of recovery
        Assert.IsFalse(p.Press());
        Assert.IsFalse(p.IsOpen);
        p.Release();
        p.Tick(0.39f);
        Assert.IsTrue(p.InMissRecovery);
        Assert.IsFalse(p.Press());
        p.Release();
        p.Tick(0.02f);
        Assert.IsFalse(p.InMissRecovery);
        Assert.IsTrue(p.Press());
    }

    [Test]
    public void LongStepCountsRecoveryFromWhenTheWindowClosed()
    {
        ParryWindow p = NewWindow();
        p.Press();
        p.Release();
        Assert.IsTrue(p.Tick(0.28f));   // window closed 0.1 s into this step
        Assert.AreEqual(0.3f, p.MissRecoveryTimeLeft, Tol);
    }

    [Test]
    public void StepLongerThanWindowAndRecoveryEndsBoth()
    {
        ParryWindow p = NewWindow();
        p.Press();
        p.Release();
        Assert.IsTrue(p.Tick(1f));      // still reported as a miss
        Assert.IsFalse(p.InMissRecovery);
    }

    [Test]
    public void PressingAgainDoesNotExtendAnOpenWindow()
    {
        ParryWindow p = NewWindow();
        p.Press();
        p.Release();
        p.Tick(0.15f);
        Assert.IsFalse(p.Press());
        p.Tick(0.05f);
        Assert.IsFalse(p.IsOpen);
    }

    [Test]
    public void NonPositiveTickDoesNothing()
    {
        ParryWindow p = NewWindow();
        p.Press();
        p.Release();
        Assert.IsFalse(p.Tick(0f));
        Assert.IsFalse(p.Tick(-1f));
        Assert.IsTrue(p.IsOpen);
    }

    [Test]
    public void ResetClosesTheWindowAndEndsRecovery()
    {
        ParryWindow p = NewWindow();
        p.Press();
        p.Reset();
        Assert.IsFalse(p.IsOpen);
        Assert.IsTrue(p.IsHeld);        // the button may still be down

        p.Release();
        p.Press();
        p.Release();
        p.Tick(0.2f);
        p.Reset();
        Assert.IsFalse(p.InMissRecovery);
        Assert.IsTrue(p.Press());
    }

    [Test]
    public void RepressedAndHeldInsideTheWindowIsNotAMiss()
    {
        ParryWindow p = NewWindow();
        p.Press();
        p.Release();
        p.Tick(0.1f);
        Assert.IsFalse(p.Press());      // opens no new window, but block is held again
        Assert.IsFalse(p.Tick(0.1f));   // window closes while held: a normal block
        Assert.IsFalse(p.InMissRecovery);
    }

    [Test]
    public void PressDuringRecoveryOpensNothingEvenWhenHeldPastIt()
    {
        ParryWindow p = NewWindow();
        p.Press();
        p.Release();
        p.Tick(0.18f);                  // miss
        Assert.IsFalse(p.Press());
        p.Tick(0.5f);                   // recovery over, still held
        Assert.IsFalse(p.InMissRecovery);
        Assert.IsFalse(p.IsOpen);       // a new window needs a new press
        p.Release();
        Assert.IsTrue(p.Press());
    }

    [TestCase(0.02f, 9)]
    [TestCase(0.06f, 3)]
    [TestCase(0.03f, 6)]
    [TestCase(0.036f, 5)]
    public void FrameStepsCloseTheWindowOnTime(float step, int steps)
    {
        ParryWindow p = NewWindow();
        p.Press();
        p.Release();
        for (int i = 0; i < steps - 1; i++)
            Assert.IsFalse(p.Tick(step));
        Assert.IsTrue(p.IsOpen);
        Assert.IsTrue(p.Tick(step));    // closes on the step that reaches 0.18 s
        Assert.IsFalse(p.IsOpen);
        Assert.AreEqual(0.4f, p.MissRecoveryTimeLeft, Tol);
    }

    [Test]
    public void FrameStepsEndRecoveryOnTime()
    {
        ParryWindow p = NewWindow();
        p.Press();
        p.Release();
        p.Tick(0.18f);
        for (int i = 0; i < 19; i++)
            p.Tick(0.02f);
        Assert.IsTrue(p.InMissRecovery);
        p.Tick(0.02f);                  // the 20th step reaches 0.4 s
        Assert.IsFalse(p.InMissRecovery);
    }

    [Test]
    public void ZeroLengthSettingsAreClamped()
    {
        ParryWindow p = new ParryWindow(0f, -1f);
        Assert.Greater(p.WindowLength, 0f);
        Assert.AreEqual(0f, p.MissRecovery, Tol);
        p.Press();
        Assert.IsTrue(p.IsOpen);
    }

    [Test]
    public void CloseWindowEndsItWithoutAMiss()
    {
        ParryWindow p = NewWindow();
        p.Press();
        p.Release();
        p.CloseWindow();
        Assert.IsFalse(p.IsOpen);
        Assert.IsFalse(p.TryParry());
        Assert.IsFalse(p.Tick(0.5f));   // no miss is reported later either
        Assert.IsFalse(p.InMissRecovery);
        Assert.IsTrue(p.Press());       // and a new press opens a window at once
    }

    [Test]
    public void CloseWindowKeepsMissRecovery()
    {
        ParryWindow p = NewWindow();
        p.Press();
        p.Release();
        p.Tick(0.18f);                  // missed
        p.CloseWindow();
        Assert.IsTrue(p.InMissRecovery);
        Assert.IsFalse(p.Press());
    }

    [Test]
    public void AbandonAfterATapIsAMiss()
    {
        ParryWindow p = NewWindow();
        p.Press();
        p.Release();
        p.Tick(0.05f);
        Assert.IsTrue(p.Abandon());
        Assert.IsFalse(p.IsOpen);
        Assert.IsFalse(p.TryParry());
        Assert.AreEqual(0.4f, p.MissRecoveryTimeLeft, Tol);   // full recovery, from now
        Assert.IsFalse(p.Press());
    }

    [Test]
    public void AbandonIsReportedOnlyOnce()
    {
        ParryWindow p = NewWindow();
        p.Press();
        p.Release();
        Assert.IsTrue(p.Abandon());
        Assert.IsFalse(p.Abandon());    // called every frame of the roll or attack
        Assert.IsFalse(p.Tick(0.2f));   // and the closed window can't run out as well
        Assert.AreEqual(0.2f, p.MissRecoveryTimeLeft, Tol);
        Assert.IsFalse(p.Abandon());    // doesn't restart the recovery
        Assert.AreEqual(0.2f, p.MissRecoveryTimeLeft, Tol);
    }

    [Test]
    public void AbandonWhileHeldIsNotAMiss()
    {
        ParryWindow p = NewWindow();
        p.Press();
        Assert.IsFalse(p.Abandon());
        Assert.IsFalse(p.IsOpen);
        p.Release();
        Assert.IsFalse(p.Tick(0.5f));   // letting go later costs nothing
        Assert.IsFalse(p.InMissRecovery);
    }

    [Test]
    public void AbandonWithNoWindowDoesNothing()
    {
        ParryWindow p = NewWindow();
        Assert.IsFalse(p.Abandon());
        Assert.IsFalse(p.InMissRecovery);
    }

    [Test]
    public void AbandonAfterAParryIsNotAMiss()
    {
        ParryWindow p = NewWindow();
        p.Press();
        p.Release();
        Assert.IsTrue(p.TryParry());
        Assert.IsFalse(p.Abandon());    // attacking straight after a parry is free
        Assert.IsFalse(p.InMissRecovery);
    }
}
