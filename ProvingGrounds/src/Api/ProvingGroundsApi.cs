// Proving Grounds for Meitou's public surface for other Meitou code mods (port only, task 10.1; docs/api.md says how to call it). Read it by
// reflection, so your mod never depends on ours:
//
//   static readonly Type? Pg = AppDomain.CurrentDomain.GetAssemblies()
//       .FirstOrDefault(a => a.GetName().Name == "ProvingGroundsMeitou")?.GetType("ProvingGrounds.ProvingGroundsApi");
//   static readonly Func<CharacterId, bool>? inBout =
//       Pg?.GetMethod("InBout", [typeof(CharacterId)])?.CreateDelegate<Func<CharacterId, bool>>();
//   bool sport = inBout?.Invoke(striker) == true && inBout(victim);
//
// Look it up on first use in a tick, not in Initialize (mods load in any order). Every version 1 member answers from one immutable view the
// arena publishes at the end of its tick, so it is safe from any thread, allocates nothing and never throws; before a game is loaded (or with
// the original Proving Grounds data missing, which switches this mod off) every answer is false. Version goes up when something is added;
// nothing is removed and nothing changes meaning: check Version >= n for what you need.
//
// Version 2 (2026-12-01) lets a mod start a bout between caged prisoners (and squad members) at the player's arena and read how it went:
// StartPrisonerBout, GetPrisonerBout, CancelPrisonerBout, the PrisonerBoutChanged event and ArenaPrisoners (docs/api.md "Version 2").
// A mod that declares Proving Grounds as an optional dependency in its meitou.json uses these types directly; one that does not uses
// reflection as above. Callable from any thread; never throws.
using Meitou.Simulation;
using ProvingGrounds.Core.Glue;

namespace ProvingGrounds;

/// <summary>What other mods can ask Proving Grounds for Meitou (reflection; members only added, never changed).</summary>
public static class ProvingGroundsApi
{
    /// <summary>1: Build, Ready, InBout, IsTownFighter, IsTownFighterId. 2: StartPrisonerBout and the rest of the bouts other mods start.</summary>
    public const int Version = 2;

    /// <summary>The mod's version, e.g. "0.2.0".</summary>
    public static string Build => ProvingGroundsMod.Version;

    /// <summary>A game is loaded and the arena runs in it.</summary>
    public static bool Ready => View.Ready;

    /// <summary>
    /// The character is in one of the arena's bouts, or being walked to or from one: walking to the ring, fighting, benched between Teams 1v1
    /// bouts, knocked out in it, carried and treated by Scratch's medics in the aftercare, a match prisoner from its cage back into it. In the
    /// squad's own arena and in Scratch's town arena alike. Stays true for 30 s of game time after the arena lets the character go, so a
    /// bout's last blow (the knock-out) counted a moment later is still sport. A blow between two characters that are both InBout is part of
    /// the bout. False for <see cref="CharacterId.None"/>, a stale id (the slot reused by someone else), or before a game is loaded.
    /// </summary>
    public static bool InBout(CharacterId id) => !id.IsNone && View.InBout(id);

    /// <summary>One of Scratch's town fighters by name, as the game shows it (letter case and spaces around it ignored): the Bloodstamp
    /// characters of the arena's fighter templates and its unique fighters (Senn, Torka, Skarn, Ressa Vane, Bum-Per, Veyr). The arena's
    /// leaderboard shows them by name, so don't rename them. The roster is read every few seconds.</summary>
    public static bool IsTownFighter(string name) => View.IsTownFighter(name);

    /// <summary>The same test by character (exact: a reused slot is someone else).</summary>
    public static bool IsTownFighterId(CharacterId id) => !id.IsNone && View.IsTownFighterId(id);

    // ---------- version 2: bouts other mods start ----------

    /// <summary>Rule: the beaten side dies. Nobody treats a fighter during the bout; once a side is down (the whole side: the arena's "downed"
    /// setting is not used), the winners walk to each living loser and finish it with execution blows (the game's own captive execution: a
    /// loser still alive after 30 s or 12 blows is killed outright, the death still counted to its executioner). A loser who gets up before
    /// the last blow fights on (not in a free-for-all, where a knocked-out fighter stays out). Everyone down at once is a draw: nobody is
    /// finished. The survivors are patched up on the way back to their cages, unless <see cref="BoutNoFirstAid"/> is set too.</summary>
    public const int BoutToTheDeath = PrisonerBoutRules.ToTheDeath;
    /// <summary>Rule: every fighter for itself (the arena's Last Standing): every fighter in the first list, the second list empty.</summary>
    public const int BoutFreeForAll = PrisonerBoutRules.FreeForAll;
    /// <summary>Rule: no first aid during or after the bout (the arena's Bloodsport protocol): a knocked-out fighter may bleed to death.</summary>
    public const int BoutNoFirstAid = PrisonerBoutRules.NoFirstAid;
    /// <summary>Rule: the leaderboard is left alone: no ratings, no Arena Marks.</summary>
    public const int BoutUnrated = PrisonerBoutRules.Unrated;
    /// <summary>Rule: no Results window after the bout.</summary>
    public const int BoutNoResultsWindow = PrisonerBoutRules.NoResultsWindow;

    /// <summary>
    /// Asks the player's arena for a bout: <paramref name="sideA"/> against <paramref name="sideB"/> (or, with <see cref="BoutFreeForAll"/>,
    /// every fighter of <paramref name="sideA"/> for itself), under <paramref name="rules"/> (the Bout constants added together, 0 for a plain
    /// bout to a knock-out with first aid). <paramref name="requester"/> names your mod in the log and the report. Returns the bout's number
    /// (above 0, always): read its report with <see cref="GetPrisonerBout"/> and hear of each change through <see cref="PrisonerBoutChanged"/>.
    /// A bad request (an empty side, a fighter twice, more than 16, an unknown rule) is refused at once; otherwise the bout waits until the
    /// arena is free (the bout before it over and its prisoners back in their cages; refused after 2 minutes of game time), then runs exactly
    /// as the Arena window's Start runs one: the finished Arena Registry nearest the fighters is used, each fighter is a prisoner caged near it
    /// or a member of the player's squad within 25 m of it, every prisoner needs one free squad member there as its handler (who lets it out,
    /// walks it to the ring and takes it back to its cage afterwards), and the arena's place (arena, small arena or banner) must be built. The
    /// player sees the walk to the ring, the countdown and the fight. A game save made during a bout stops it (cancelled), as for any bout.
    /// </summary>
    public static int StartPrisonerBout(CharacterId[] sideA, CharacterId[] sideB, int rules, string requester)
    {
        try
        {
            sideA ??= [];
            sideB ??= [];
            requester ??= "";
            int id = PrisonerBoutBoard.NextId();
            if (PrisonerBoutLogic<CharacterId>.CheckRequest(sideA, sideB, rules, static c => c.IsNone) is { } bad)
            {
                PrisonerBoutBoard.Publish(PrisonerBout.Taken(id, sideA, sideB, rules, requester, "refused", bad), tell: false);
                return id;
            }
            if (Engine.ProvingGroundsSystem.Current is not { } system || !View.Ready)
            {
                PrisonerBoutBoard.Publish(PrisonerBout.Taken(id, sideA, sideB, rules, requester, "refused", "No game is running"), tell: false);
                return id;
            }
            PrisonerBoutBoard.Publish(PrisonerBout.Taken(id, sideA, sideB, rules, requester, "queued", ""), tell: false);
            system.Bouts.Enqueue(id, [.. sideA], [.. sideB], rules, requester);
            return id;
        }
        catch (Exception e)
        {
            ProvingGroundsMod.Ctx?.Log($"StartPrisonerBout failed ({e.GetType().Name}: {e.Message})");
            return 0;
        }
    }

    /// <summary>The newest report of a bout (an immutable snapshot: ask again for a later one), or null for an unknown number. The last 64
    /// finished bouts are kept, and reports outlive a game load (a bout running then ends "cancelled").</summary>
    public static PrisonerBout? GetPrisonerBout(int id) => PrisonerBoutBoard.Get(id);

    /// <summary>Stops a bout: a waiting one is refused, one walking to the ring is called off, a running one is stopped (cancelled, no
    /// winner). The prisoners go back to their cages. False for an unknown or finished bout. Takes effect on the arena's next tick.</summary>
    public static bool CancelPrisonerBout(int id)
    {
        if (PrisonerBoutBoard.Get(id) is not { Finished: false } || Engine.ProvingGroundsSystem.Current is not { } system) return false;
        system.Bouts.EnqueueCancel(id, "another mod");
        return true;
    }

    /// <summary>Raised with the bout's number every time its report changes (queued, starting, fighting, finishing, finished), on the game's
    /// simulation thread during its tick: read the report, keep the handler short, and change the world only the way your own system may.
    /// A request refused at once (or before any game runs) raises nothing: <see cref="StartPrisonerBout"/>'s report already says so. A
    /// handler that throws is logged and the others still run.</summary>
    public static event Action<int>? PrisonerBoutChanged
    {
        add => PrisonerBoutBoard.Changed += value;
        remove => PrisonerBoutBoard.Changed -= value;
    }

    /// <summary>The prisoners in cages near the player's Arena Registry (the bound one, else the one nearest the player's squad), as the Arena
    /// window lists them. Read again every 5 s of game time while you keep asking (the first call may answer an empty list). Empty before a
    /// game is loaded.</summary>
    public static CharacterId[] ArenaPrisoners() => Engine.ProvingGroundsSystem.Current?.Bouts.Prisoners() ?? [];

    static ArenaApiView<CharacterId> View => Engine.ProvingGroundsSystem.Current?.ApiView ?? ArenaApiView<CharacterId>.NotReady;
}
