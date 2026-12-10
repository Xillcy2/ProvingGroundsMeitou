using ProvingGrounds.Core.Glue;

namespace ProvingGrounds.Tests.Glue;

/// <summary>The order hold (Core/Glue/OrderHoldPolicy.cs): when an NPC gets its stand order.</summary>
public class OrderHoldPolicyTests
{
    /// <summary>A standing, awake, free town NPC its AI is about to take: the case the hold is for.</summary>
    static readonly OrderHoldFacts Standing = new(Alive: true, Player: false, Down: false, Carried: false, Imprisoned: false, InCombat: false,
        Fleeing: false, InBed: false, Ordered: false, Idle: true, AiRuns: true);

    [Fact]
    public void StandingNpcGetsTheStandOrder() => Assert.True(OrderHoldPolicy.GivesStandOrder(Standing));

    [Fact]
    public void AnNpcOnItsAisOwnWalkGetsTheStandOrder() =>
        Assert.True(OrderHoldPolicy.GivesStandOrder(Standing with { Idle = false, AiRuns = true }));

    [Fact]
    public void AnIdleNpcTheAiDoesNotRunStillGetsIt() =>   // idle with no task: whatever AiSystem.Holds says, nothing else holds it
        Assert.True(OrderHoldPolicy.GivesStandOrder(Standing with { AiRuns = false }));

    [Fact]
    public void ATaskTheModStartedIsLeftAlone() =>   // a seat, a lift, a bed walk: the AI leaves an engine task alone, an order would replace it
        Assert.False(OrderHoldPolicy.GivesStandOrder(Standing with { Idle = false, AiRuns = false }));

    [Fact]
    public void AnOrderAlreadyHoldingItIsLeftAlone()
    {
        Assert.False(OrderHoldPolicy.GivesStandOrder(Standing with { Ordered = true }));   // the stand order of this tick, or the mod's walk
        Assert.False(OrderHoldPolicy.GivesStandOrder(Standing with { Ordered = true, Idle = false }));
    }

    [Theory]
    [InlineData("dead")]
    [InlineData("player")]
    [InlineData("down")]
    [InlineData("carried")]
    [InlineData("imprisoned")]
    [InlineData("combat")]
    [InlineData("fleeing")]
    [InlineData("bed")]
    public void NeverOrdered(string why)
    {
        var f = why switch
        {
            "dead" => Standing with { Alive = false },
            "player" => Standing with { Player = true },
            "down" => Standing with { Down = true },
            "carried" => Standing with { Carried = true },
            "imprisoned" => Standing with { Imprisoned = true },
            "combat" => Standing with { InCombat = true, Idle = false },
            "fleeing" => Standing with { Fleeing = true, Idle = false },
            _ => Standing with { InBed = true },
        };
        Assert.False(OrderHoldPolicy.GivesStandOrder(f));
    }

    /// <summary>A patient lying in its bed, awake: the bed order keeps it there (a move order would get it up).</summary>
    static readonly OrderHoldFacts InBed = Standing with { InBed = true, Idle = false, AiRuns = true };

    [Fact]
    public void AnAwakeNpcInABedGetsTheBedOrderNotTheStandOrder()
    {
        Assert.True(OrderHoldPolicy.GivesBedOrder(InBed));
        Assert.False(OrderHoldPolicy.GivesStandOrder(InBed));
    }

    [Fact]
    public void TheBedOrderIsGivenOnce() => Assert.False(OrderHoldPolicy.GivesBedOrder(InBed with { Ordered = true }));

    [Theory]
    [InlineData("down")]
    [InlineData("dead")]
    [InlineData("player")]
    [InlineData("combat")]
    [InlineData("notInBed")]
    public void NoBedOrder(string why)
    {
        var f = why switch
        {
            "down" => InBed with { Down = true },   // out cold: no chooser; the bed order comes when it wakes
            "dead" => InBed with { Alive = false },
            "player" => InBed with { Player = true },
            "combat" => InBed with { InCombat = true },
            _ => InBed with { InBed = false },
        };
        Assert.False(OrderHoldPolicy.GivesBedOrder(f));
    }
}
