namespace ProvingGrounds.Core.Glue;

// Port only (2026-11-23; docs/versions.md "The order hold"): Meitou's mod API 3 has no CharacterCold.Engaged, the flag spike S10's hold set so the
// AI left an NPC alone ("an order or a chooser goal holds the character"). The port holds an NPC with an order instead: the move order to the spot it stands on (World.GiveOrder, the player's move command for one character), which turns
// the NPC's chooser off while it runs. A move ends near its point, so the hold gives it again on each re-assert (every SlowWorld) while the NPC's
// AI would run it, and only then: a task the mod (or the engine) started is left alone, because the AI already leaves an engine task alone, and an
// order would replace it. An NPC lying in a bed gets the bed order on that bed instead (UseBed: "runs until replaced, so the order keeps the
// character there"), which a move order would end by getting it up. The engine half is src/Engine/NpcHold.cs. Tests: Tests/Glue/OrderHoldPolicyTests.cs.

/// <summary>What the order hold reads of one NPC at a re-assert (src/Engine/NpcHold.cs fills it from the character table).</summary>
/// <param name="Alive">The character is alive this tick (a corpse is never ordered).</param>
/// <param name="Player">A player character (the AI never runs one: never held, as with Engaged).</param>
/// <param name="Down">Knocked out or dead (no chooser runs; an order waits queued and a get-up order would wipe it).</param>
/// <param name="Carried">Carried by someone.</param>
/// <param name="Imprisoned">In a cage or chained (a move order would wait in the cage and walk it off once let out).</param>
/// <param name="InCombat">In a fight (an order's walk would end the fight; the engine's own fight rules decide it, as before).</param>
/// <param name="Fleeing">Running away (its own flight or a broken squad's run: Self preservation may act, as it did with Engaged).</param>
/// <param name="InBed">Lying in a bed (a move order gets a sleeper up; the bed order keeps it there).</param>
/// <param name="Ordered">An order holds it now (the stand order already, or the mod's own walk, a treatment order, a talk).</param>
/// <param name="Idle">It stands with no task.</param>
/// <param name="AiRuns">Its AI runs its task now (AiSystem.Holds: a walk, a rest or a fight of its own goal).</param>
public readonly record struct OrderHoldFacts(bool Alive, bool Player, bool Down, bool Carried, bool Imprisoned, bool InCombat, bool Fleeing,
    bool InBed, bool Ordered, bool Idle, bool AiRuns);

/// <summary>When the order hold gives an NPC its stand order.</summary>
public static class OrderHoldPolicy
{
    /// <summary>Whether the hold gives the NPC its stand order now: an NPC its AI would take this tick (standing with no task, or on a task its
    /// AI runs), awake, free and out of a fight, that no order holds already. Everything else is left as it is: a task the mod started (a walk,
    /// a seat, a lift, a treatment, a fight) holds the NPC by itself, a cage, a carry or a knock-out keeps the chooser off, and a bed is
    /// <see cref="GivesBedOrder"/>'s.</summary>
    public static bool GivesStandOrder(in OrderHoldFacts f) =>
        f.Alive && !f.Player && !f.Down && !f.Carried && !f.Imprisoned && !f.InCombat && !f.Fleeing && !f.InBed && !f.Ordered
        && (f.Idle || f.AiRuns);

    /// <summary>Whether the hold gives the NPC the bed order on the bed it lies in: awake (one out cold has no chooser running and gets it when it
    /// wakes), in no fight, and no order holds it already (the bed order runs until replaced, so it is given once).</summary>
    public static bool GivesBedOrder(in OrderHoldFacts f) =>
        f.Alive && !f.Player && !f.Down && !f.Carried && !f.Imprisoned && !f.InCombat && f.InBed && !f.Ordered;
}
