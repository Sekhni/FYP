using System;
using NUnit.Framework;

/// <summary>Tests for how an enemy picks its next action in GDD section 5 (ActionScorer).</summary>
public class ActionScorerTests
{
    private const float Tol = 1e-4f;

    private ActionScorer scorer;
    private ActionHistory history;
    private EnemyPersonality personality;
    private float[] scores;

    [SetUp]
    public void SetUp()
    {
        scorer = new ActionScorer();
        history = new ActionHistory();
        personality = new EnemyPersonality();
        scores = new float[ActionScorer.ActionCount];
    }

    /// <summary>Both fighters fresh and within reach, the player standing with a lowered Top guard.</summary>
    private static CombatSituation Fresh(PlayerStance stance = PlayerStance.Neutral)
    {
        return new CombatSituation
        {
            OwnStamina = 1f, OwnPoise = 1f, OwnHealth = 1f,
            PlayerStamina = 1f, PlayerPoise = 1f,
            PlayerStance = stance,
            PlayerGuard = GuardDirection.Top,
            PlayerAttackSide = GuardDirection.Left,
            Distance = 1.2f
        };
    }

    private EnemyDecision Choose(CombatSituation s, float tieRoll = 0f)
        => scorer.Choose(s, history, personality, tieRoll, scores);

    private float Score(EnemyAction action, CombatSituation s)
        => scorer.Score(action, s, history, personality);

    private void Repeat(int times, ActionKind kind, GuardDirection side = GuardDirection.Top)
    {
        for (int i = 0; i < times; i++)
            history.Record(kind, side);
    }

    // ---- Attacking ----

    [Test]
    public void AttacksAPlayerWhoStandsInReach()
    {
        Assert.AreEqual(EnemyAction.AttackLeft, Choose(Fresh()).Action);
    }

    [TestCase(0f, EnemyAction.AttackLeft)]
    [TestCase(0.49f, EnemyAction.AttackLeft)]
    [TestCase(0.5f, EnemyAction.AttackRight)]
    [TestCase(1f, EnemyAction.AttackRight)]
    public void TheRollPicksBetweenEqualSides(float roll, EnemyAction expected)
    {
        // The player's guard is on Top, so Left and Right score the same.
        Assert.AreEqual(expected, Choose(Fresh(), roll).Action);
    }

    // The guard blocks the mirrored side: the player's Left stops the enemy's Right.
    [TestCase(GuardDirection.Left, EnemyAction.AttackRight)]
    [TestCase(GuardDirection.Right, EnemyAction.AttackLeft)]
    [TestCase(GuardDirection.Top, EnemyAction.AttackTop)]
    public void AttackIntoTheRaisedGuardScoresLower(GuardDirection guard, EnemyAction guarded)
    {
        CombatSituation s = Fresh(PlayerStance.Guarding);
        s.PlayerGuard = guard;
        for (var a = EnemyAction.AttackLeft; a <= EnemyAction.AttackTop; a++)
            Assert.AreEqual(a == guarded ? 0.1f : 0.4f, Score(a, s), Tol, a.ToString());
    }

    [Test]
    public void ALoweredGuardCountsOnlyPartly()
    {
        Assert.AreEqual(0.31f, Score(EnemyAction.AttackTop, Fresh()), Tol);   // 0.4 - 0.3 x 0.3
    }

    [TestCase(PlayerStance.Open, 0.8f)]
    [TestCase(PlayerStance.Staggered, 1f)]
    public void AttacksAPlayerWhoCannotDefend(PlayerStance stance, float expected)
    {
        EnemyDecision d = Choose(Fresh(stance));
        Assert.AreEqual(EnemyAction.AttackLeft, d.Action);
        Assert.AreEqual(expected, d.Score, Tol);
        // The guard's side no longer matters.
        Assert.AreEqual(expected, scores[(int)EnemyAction.AttackTop], Tol);
    }

    [Test]
    public void LowPlayerStaminaAndPoiseInviteAttacks()
    {
        CombatSituation s = Fresh();
        s.PlayerStamina = 0f;
        Assert.AreEqual(0.7f, Score(EnemyAction.AttackLeft, s), Tol);
        s.PlayerPoise = 0.5f;
        Assert.AreEqual(0.8f, Score(EnemyAction.AttackLeft, s), Tol);
    }

    [Test]
    public void GuardsInsteadOfAttackingDuringAPause()
    {
        CombatSituation s = Fresh();
        s.PausesAttacks = true;
        personality.waitWeight = 0.5f;   // as the Brawler
        Assert.AreEqual(EnemyAction.Block, Choose(s).Action);
        Assert.AreEqual(0f, Score(EnemyAction.AttackLeft, s), Tol);
        Assert.AreEqual(0f, Score(EnemyAction.Feint, s), Tol);
    }

    [Test]
    public void DoesNotSwingAtARollingPlayer()
    {
        CombatSituation s = Fresh(PlayerStance.Dodging);
        s.PlayerStamina = s.PlayerPoise = 0.1f;   // however tempting
        Assert.AreEqual(0f, Score(EnemyAction.AttackLeft, s), Tol);
    }

    [Test]
    public void AGuardWithNoStaminaBehindItProtectsNoSide()
    {
        CombatSituation s = Fresh(PlayerStance.Guarding);
        s.PlayerStamina = 0f;
        Assert.AreEqual(Score(EnemyAction.AttackLeft, s), Score(EnemyAction.AttackTop, s), Tol);
    }

    // ---- When an action can't work ----

    [Test]
    public void WaitsWhenThePlayerIsFarAway()
    {
        CombatSituation s = Fresh();
        s.Distance = 8f;
        Assert.AreEqual(EnemyAction.Wait, Choose(s).Action);
        for (var a = EnemyAction.AttackLeft; a <= EnemyAction.Retreat; a++)
            Assert.AreEqual(0f, scores[(int)a], Tol, a.ToString());
    }

    [TestCase(90f)]
    [TestCase(-90f)]
    public void CannotFightAPlayerItIsNotFacing(float angle)
    {
        CombatSituation s = Fresh(PlayerStance.WindingUp);
        s.Angle = angle;
        Choose(s);
        for (var a = EnemyAction.AttackLeft; a <= EnemyAction.Feint; a++)
            Assert.AreEqual(0f, scores[(int)a], Tol, a.ToString());
    }

    [Test]
    public void WithoutStaminaItCannotAttackFeintOrBlockButCanParry()
    {
        CombatSituation s = Fresh();
        s.OwnStamina = 0f;
        Assert.AreEqual(0f, Score(EnemyAction.AttackLeft, s), Tol);
        Assert.AreEqual(0f, Score(EnemyAction.Feint, s), Tol);
        s.PlayerStance = PlayerStance.WindingUp;
        Assert.AreEqual(0f, Score(EnemyAction.Block, s), Tol);
        Assert.AreEqual(EnemyAction.Parry, Choose(s).Action);
    }

    [TestCase(1.5f, true)]
    [TestCase(1.6f, false)]
    public void AttacksOnlyWithinAttackRange(float distance, bool canAttack)
    {
        CombatSituation s = Fresh();
        s.Distance = distance;
        Assert.AreEqual(canAttack, Score(EnemyAction.AttackLeft, s) > 0f);
        Assert.AreEqual(canAttack, Score(EnemyAction.Feint, s) > 0f);
    }

    [TestCase(2.5f, true)]
    [TestCase(2.6f, false)]
    public void DefendsWithinThreatRange(float distance, bool threatened)
    {
        CombatSituation s = Fresh(PlayerStance.WindingUp);
        s.Distance = distance;
        Assert.AreEqual(threatened, Score(EnemyAction.Block, s) > 0f);
        Assert.AreEqual(threatened, Score(EnemyAction.Parry, s) > 0f);
    }

    [TestCase(5f, true)]
    [TestCase(5.1f, false)]
    public void RetreatsOnlyWithinSafeRange(float distance, bool canRetreat)
    {
        CombatSituation s = Fresh();
        s.Distance = distance;
        Assert.AreEqual(canRetreat, Score(EnemyAction.Retreat, s) > 0f);
    }

    [TestCase(PlayerStance.Neutral)]
    [TestCase(PlayerStance.Guarding)]
    [TestCase(PlayerStance.Open)]
    public void ClosesInInsteadOfGuardingAgainstNothing(PlayerStance stance)
    {
        // Out of its own reach, hurt, defensive, and after a run of attacks.
        personality.blockWeight = 3f;
        Repeat(3, ActionKind.LightAttack, GuardDirection.Left);
        CombatSituation s = Fresh(stance);
        s.Distance = 2f;
        s.OwnHealth = 0.4f;
        Assert.AreEqual(EnemyAction.Wait, Choose(s).Action);
    }

    [Test]
    public void WaitsWhenEverythingScoresZero()
    {
        personality.attackWeight = personality.blockWeight = personality.parryWeight = 0f;
        personality.feintWeight = personality.retreatWeight = personality.waitWeight = 0f;
        Assert.AreEqual(EnemyAction.Wait, Choose(Fresh()).Action);
    }

    // ---- Defending ----

    // The guard goes up on the mirrored side.
    [TestCase(GuardDirection.Left, GuardDirection.Right)]
    [TestCase(GuardDirection.Right, GuardDirection.Left)]
    [TestCase(GuardDirection.Top, GuardDirection.Top)]
    public void BlocksTheAttackItSeesComing(GuardDirection attack, GuardDirection expected)
    {
        CombatSituation s = Fresh(PlayerStance.WindingUp);
        s.PlayerAttackSide = attack;
        Repeat(1, ActionKind.LightAttack, GuardDirection.Left);   // what came before doesn't matter
        EnemyDecision d = Choose(s);
        Assert.AreEqual(EnemyAction.Block, d.Action);
        Assert.AreEqual(expected, d.Side);
    }

    [Test]
    public void TooLateToParryOnceTheBladeIsDangerous()
    {
        Assert.AreEqual(EnemyAction.Block, Choose(Fresh(PlayerStance.Striking)).Action);
        Assert.AreEqual(0f, scores[(int)EnemyAction.Parry], Tol);
    }

    [Test]
    public void ParriesThePlayerWhoRepeatsOneAttack()
    {
        CombatSituation s = Fresh(PlayerStance.WindingUp);
        Repeat(2, ActionKind.LightAttack, GuardDirection.Left);
        Assert.AreEqual(EnemyAction.Block, Choose(s).Action);
        Repeat(1, ActionKind.LightAttack, GuardDirection.Left);
        EnemyDecision d = Choose(s);
        Assert.AreEqual(EnemyAction.Parry, d.Action);
        Assert.AreEqual(GuardDirection.Right, d.Side);
    }

    [TestCase(false, EnemyAction.Block)]
    [TestCase(true, EnemyAction.Parry)]   // fooled: it parries on the old side
    public void ChangingSidesAfterRepeatsIsNotSpam(bool guardsLastUsedSide, EnemyAction expected)
    {
        personality.guardsLastUsedSide = guardsLastUsedSide;
        Repeat(3, ActionKind.LightAttack, GuardDirection.Left);
        CombatSituation s = Fresh(PlayerStance.WindingUp);
        s.PlayerAttackSide = GuardDirection.Top;
        EnemyDecision d = Choose(s);
        Assert.AreEqual(expected, d.Action);
        Assert.AreEqual(!guardsLastUsedSide, GuardMath.Blocks(d.Side, s.PlayerAttackSide));
    }

    [Test]
    public void SpamResponseZeroIgnoresRepeats()
    {
        personality.spamResponse = 0f;
        Repeat(5, ActionKind.LightAttack, GuardDirection.Left);
        Assert.AreEqual(EnemyAction.Block, Choose(Fresh(PlayerStance.WindingUp)).Action);
    }

    [Test]
    public void AFeintingPlayerIsParriedLess()
    {
        CombatSituation s = Fresh(PlayerStance.WindingUp);
        Assert.AreEqual(0.5f, Score(EnemyAction.Parry, s), Tol);
        Repeat(2, ActionKind.Feint);
        Assert.AreEqual(0.3f, Score(EnemyAction.Parry, s), Tol);   // 0.5 - 0.5 x 2/5
    }

    [TestCase(PlayerStance.WindingUp)]
    [TestCase(PlayerStance.Striking)]
    public void GuardingTheLastUsedSideIsBeatenByChangingSides(PlayerStance stance)
    {
        personality.guardsLastUsedSide = true;
        CombatSituation s = Fresh(stance);
        s.PlayerAttackSide = GuardDirection.Top;

        // Nothing to go on yet, so it reads the attack.
        Assert.AreEqual(GuardDirection.Top, Choose(s).Side);

        Repeat(1, ActionKind.LightAttack, GuardDirection.Left);
        EnemyDecision d = Choose(s);
        Assert.AreEqual(EnemyAction.Block, d.Action);
        Assert.AreEqual(GuardDirection.Right, d.Side);
        Assert.IsFalse(GuardMath.Blocks(d.Side, s.PlayerAttackSide));
    }

    [Test]
    public void WithNoAttackComingItGuardsTheLikelySide()
    {
        personality.blockWeight = 10f;
        CombatSituation s = Fresh();
        s.PlayerGuard = GuardDirection.Left;
        Assert.AreEqual(GuardDirection.Right, Choose(s).Side);   // the side the player holds
        Repeat(1, ActionKind.LightAttack, GuardDirection.Right);
        Assert.AreEqual(GuardDirection.Left, Choose(s).Side);    // the side the player used last
    }

    // ---- Feinting ----

    [Test]
    public void FeintsAgainstAPlayerWhoKeepsDefending()
    {
        CombatSituation s = Fresh(PlayerStance.Guarding);
        s.PlayerGuard = GuardDirection.Right;   // stops the enemy's Left
        Assert.AreNotEqual(EnemyAction.Feint, Choose(s).Action);

        Repeat(2, ActionKind.Block);
        Repeat(2, ActionKind.Parry);
        EnemyDecision d = Choose(s);
        Assert.AreEqual(EnemyAction.Feint, d.Action);
        Assert.AreEqual(GuardDirection.Right, d.Side);   // a side a real attack would use
    }

    [TestCase(PlayerStance.WindingUp)]
    [TestCase(PlayerStance.Open)]
    [TestCase(PlayerStance.Staggered)]
    public void DoesNotFeintAtAPlayerWhoCannotFallForIt(PlayerStance stance)
    {
        Assert.AreEqual(0f, Score(EnemyAction.Feint, Fresh(stance)), Tol);
    }

    // ---- Its own condition ----

    [Test]
    public void RestsWhenLowOnStamina()
    {
        CombatSituation s = Fresh();
        s.OwnStamina = 0.1f;
        Assert.AreEqual(EnemyAction.Wait, Choose(s).Action);
    }

    [TestCase(PlayerStance.WindingUp, 0.25f, EnemyAction.Parry)]
    [TestCase(PlayerStance.WindingUp, 0.05f, EnemyAction.Parry)]
    [TestCase(PlayerStance.Striking, 0.25f, EnemyAction.Block)]
    [TestCase(PlayerStance.Striking, 0.05f, EnemyAction.Block)]
    [TestCase(PlayerStance.Striking, 0f, EnemyAction.Retreat)]   // all that is left
    public void DefendsHoweverTiredWhenAnAttackIsComing(PlayerStance stance, float stamina, EnemyAction expected)
    {
        CombatSituation s = Fresh(stance);
        s.OwnStamina = stamina;
        Assert.AreEqual(expected, Choose(s).Action);
    }

    [Test]
    public void WithoutCautionItAttacksUntilStaminaIsGone()
    {
        personality.staminaCaution = 0f;
        CombatSituation s = Fresh();
        s.OwnStamina = 0.01f;
        Assert.AreEqual(EnemyAction.AttackLeft, Choose(s).Action);
        s.OwnStamina = 0f;
        Assert.AreEqual(EnemyAction.Wait, Choose(s).Action);
    }

    [Test]
    public void RetreatsWhenItsPoiseIsNearlyBroken()
    {
        CombatSituation s = Fresh();
        s.OwnPoise = 0.1f;
        Assert.AreEqual(EnemyAction.Retreat, Choose(s).Action);
        s.PlayerStance = PlayerStance.Staggered;   // no danger, so it takes the chance
        Assert.AreEqual(EnemyAction.AttackLeft, Choose(s).Action);
    }

    [Test]
    public void LowHealthMakesItDefendMore()
    {
        CombatSituation healthy = Fresh(PlayerStance.WindingUp);
        CombatSituation hurt = healthy;
        hurt.OwnHealth = 0.2f;
        Assert.Greater(Score(EnemyAction.Block, hurt), Score(EnemyAction.Block, healthy));
        Assert.Greater(Score(EnemyAction.Retreat, hurt), Score(EnemyAction.Retreat, healthy));
    }

    // ---- Personality ----

    [TestCase(EnemyAction.Block)]
    [TestCase(EnemyAction.Feint)]
    [TestCase(EnemyAction.Retreat)]
    [TestCase(EnemyAction.Wait)]
    public void AHighWeightMakesAnActionTheFavourite(EnemyAction action)
    {
        switch (action)
        {
            case EnemyAction.Block:   personality.blockWeight = 5f; break;
            case EnemyAction.Feint:   personality.feintWeight = 5f; break;
            case EnemyAction.Retreat: personality.retreatWeight = 5f; break;
            case EnemyAction.Wait:    personality.waitWeight = 5f; break;
        }
        Assert.AreEqual(action, Choose(Fresh()).Action);
    }

    [Test]
    public void AttackAndParryWeightsChangeTheirOwnScores()
    {
        personality.attackWeight = 2f;
        personality.parryWeight = 3f;
        Assert.AreEqual(0.8f, Score(EnemyAction.AttackLeft, Fresh()), Tol);
        Assert.AreEqual(1.5f, Score(EnemyAction.Parry, Fresh(PlayerStance.WindingUp)), Tol);
    }

    [Test]
    public void EveryActionIsScored()
    {
        Assert.AreEqual(Enum.GetValues(typeof(EnemyAction)).Length, ActionScorer.ActionCount);
    }

    [Test]
    public void TheDecisionReportsTheWinningScore()
    {
        EnemyDecision d = Choose(Fresh());
        Assert.AreEqual(0.4f, d.Score, Tol);
        Assert.AreEqual(d.Score, scores[(int)d.Action], Tol);
    }
}
