using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Movement;
using ProvingGrounds.Core.Glue;

namespace ProvingGrounds.Engine;

/// <summary>Port only (2026-11-23): how the port keeps its AI off an NPC (spike S10's hold, under the hold registry, the Teams 1v1 bench and the
/// staging park; docs/versions.md "The order hold"). Meitou's mod API 3 has no flag that keeps the AI away ("an order or a chooser goal holds
/// the character", modding.md "Ordering characters"); a chooser goal needs an AI_TASK record in the NPC's lists, which a code mod cannot add,
/// so orders are the one way: the move order to the spot the NPC stands on (<c>World.GiveOrder</c>), given again at each re-assert while the
/// NPC's AI would take it, or the bed order on the bed an NPC lies in (Core/Glue/OrderHoldPolicy.cs). While the order runs the NPC's chooser is
/// off; a task the mod starts (a walk, a seat, a lift, a bed) holds it by itself, as the engine's AI leaves an engine task alone; a treatment is
/// given as the first aid order (the AI ends a treatment it did not start). Public Meitou API, compiled in (listed in src/Engine/Members.cs part
/// Holds so Holds.ControlAvailable sees it resolve). Comments elsewhere still call a held NPC "Engaged", spike S10's name for the hold (the
/// CharacterCold.Engaged flag of the games before mod API 3). Sim thread, serial steps only.</summary>
static class NpcHold
{
    // ---------- the hold (PgEngine HoldStill / ReassertHold / ReleaseHold / IsEngaged call these) ----------

    /// <summary>The order hold's first hold: the AI's goal and plan dropped (as an order's start drops them), the walk flag off, the NPC stopped,
    /// then the stand order when its AI would take it (<see cref="OrderHoldPolicy"/>). True for a live NPC.</summary>
    internal static bool HoldByOrder(World world, int slot, CharacterCold c)
    {
        if (c.Ai is { } ai) ai.Walking = false;
        Forget(c);
        TaskStart.Stand(world.Characters, slot);
        Keep(world, slot, c);
        return true;
    }

    /// <summary>The order hold's re-assert (every SlowWorld): the stand order again when the NPC's AI would take it now, or the bed order for one
    /// lying in a bed. Whether one was given.</summary>
    internal static bool ReassertByOrder(World world, int slot, CharacterCold c) => Keep(world, slot, c);

    /// <summary>The order hold's release: the AI decides again (as spike S10's release). The bed order is taken away (it runs until replaced, so
    /// it would keep the NPC in bed for good); any other order the NPC runs goes on to its end (the stand order ends at once, it stands on its
    /// point). No new one is given.</summary>
    internal static void ReleaseByOrder(CharacterCold c)
    {
        if (c.OrderQueue.Front is { Row: TaskType.UseBed }) c.OrderQueue.Clear();
        if (c.Ai is { } ai) ai.Replan = true;
    }

    /// <summary>Whether nothing of its AI runs the NPC now: an order holds it, or its task is not one its AI runs.</summary>
    internal static bool HeldNow(World world, int slot, CharacterCold c) =>
        DecisionSystem.Ordered(c) || !AiSystem.Holds(world.Characters.Next[slot], c);

    /// <summary>What <see cref="OrderHoldPolicy.GivesStandOrder"/> reads of the NPC.</summary>
    internal static OrderHoldFacts Facts(World world, int slot, CharacterCold c)
    {
        ref var n = ref world.Characters.Next[slot];
        return new OrderHoldFacts(
            Alive: n.Alive,
            Player: c.IsPlayer,
            Down: c.Medical is { Incapacitated: true },
            Carried: !c.CarriedBy.IsNone,
            Imprisoned: c.IsImprisoned,
            InCombat: c.InCombat,
            Fleeing: c.Fleeing,
            InBed: c.InSomething == Meitou.Simulation.Locks.HeldState.Bed,
            Ordered: DecisionSystem.Ordered(c),
            Idle: n.Task == (byte)CharacterTask.Idle,
            AiRuns: AiSystem.Holds(n, c));
    }

    /// <summary>The stand order (the move order to where the NPC stands), or for one lying in a bed the bed order on that bed (UseBed, which runs
    /// until replaced), when the policy gives it. An order the game's check refuses now (e.g. a move out of a building shut by locked doors) is
    /// taken out of the queue at once, so it never waits there to walk the NPC off later (World.CanOrder answers only between ticks, so the check
    /// is the order's own). Whether one was given and runs.</summary>
    static bool Keep(World world, int slot, CharacterCold c)
    {
        var facts = Facts(world, slot, c);
        var id = world.Characters.IdOf(slot);
        if (OrderHoldPolicy.GivesStandOrder(facts))
        {
            Forget(c);
            if (world.GiveOrder(id, TaskType.MoveCusOrdered, point: world.Characters.Next[slot].Position).CanRun) return true;
        }
        else if (OrderHoldPolicy.GivesBedOrder(facts) && c.InWhat is { Length: > 0 } bed)
        {
            if (world.GiveOrder(id, TaskType.UseBed, site: bed).CanRun) return true;
        }
        else return false;
        c.OrderQueue.Clear();
        return false;
    }

    /// <summary>The AI's current goal, plan and behaviour dropped, as an order's start drops them (OrderStep.Hold) and as LeaveGoal does: a walk
    /// the mod starts next is then not taken for the AI's own (AiSystem.Holds reads the behaviour).</summary>
    static void Forget(CharacterCold c)
    {
        if (c.Ai is not { } ai) return;
        ai.Goal = null;
        ai.ResetPlan();
        ai.Behaviour = AiBehaviour.None;
    }

    // ---------- the treatment as an order (PgEngine StartTreat) ----------

    /// <summary>The treatment as the medic's first aid order (row 25 or the robot's), so its chooser is off while it treats: the engine's AI ends a
    /// treatment it did not start at its next think (AiSystem.ActOverEngineTask). False when the order cannot run now (no kit near, the patient
    /// gone): the order is taken out of the queue again and the caller starts the treatment itself.</summary>
    internal static bool OrderTreat(World world, CharacterId medic, TaskType row, CharacterId patient)
    {
        if (!world.Characters.TryResolveNext(medic, out int slot) || world.Characters.Cold(slot) is not { } c) return false;
        if (world.GiveOrder(medic, row, target: patient).CanRun) return true;
        c.OrderQueue.Clear();
        return false;
    }
}
