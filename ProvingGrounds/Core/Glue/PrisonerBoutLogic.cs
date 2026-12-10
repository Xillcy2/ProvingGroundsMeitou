// Port only (no C++ counterpart; API version 2, asked for by the owner on 2026-12-01 for a mod of his own): a bout another code mod starts
// through ProvingGrounds.ProvingGroundsApi.StartPrisonerBout (src/Api/ProvingGroundsApi.cs, docs/api.md "Version 2").
//
// A bout from another mod runs the arena's own path, the one the Arena window's Start runs (ArenaUILogic.OnStart, ArenaUI.cpp:2341-2464): the
// nearest finished Registry bound, the caged prisoners found around it, one free squad member per prisoner as its handler, PrisonerUtil's
// PrepareMatch, the medical protocol, ArenaIngress.Begin (handlers release the prisoners, everyone walks to the ring, the countdown), SparSession
// and KOWatcher (the fight to a knock-out), the result, and the handlers take the prisoners back to their cages. What this file adds:
//   - the request: checked at once, then queued until the arena is free (the bout before it over and its prisoners back in their cages); a bout
//     still waiting after WaitTicks is refused
//   - the rules (PrisonerBoutRules): a fight to the death, every fighter for itself, no first aid, no ratings or Marks, no Results window
//   - a fight to the death: the protocol is Bloodsport while it runs (nobody treats a fighter); when one side is down (a whole side: the downed
//     percent setting is not read), KOWatcher's stop is held (HoldMatchEnd) while the winners finish every living loser: each executioner walks to
//     its loser and strikes it with the game's own captive execution blow (CombatSystem.Execute, the "chop down static" clip, one blow per clip)
//     until it dies; a loser still alive after FinishTimeoutTicks or MaxBlows is killed outright (the engine's kill, reported as an execution by
//     its executioner). A loser who gets up before the last blow fights on (the hold is not asked again and the finishing stops). Everyone down
//     at once is a draw: nobody is finished. The survivors are given first aid before they go back to their cages (Ringside Aid's rule).
//   - what happened to each fighter (won, alive, knocked out, finished, who killed it and how) from the result's snapshot and the deaths the
//     engine reports (ICharacterDeathObserver), published as one report per change for the API (BoutReport) and its event
// One object per world (sim thread, serial steps); the game is reached only through IPrisonerBoutHost. Tests/Glue/PrisonerBoutLogicTests.cs.
using System.Globalization;
using System.Numerics;

namespace ProvingGrounds.Core.Glue;

/// <summary>The rules a bout from another mod can ask for (add them together). Values never change; new rules get new bits.</summary>
public static class PrisonerBoutRules
{
    /// <summary>The beaten side dies: no first aid in the fight, the winners finish every downed loser, the survivors are patched up after.</summary>
    public const int ToTheDeath = 1;
    /// <summary>Every fighter for itself (Last Standing): all fighters in the first list, the second list empty.</summary>
    public const int FreeForAll = 2;
    /// <summary>No first aid during or after the bout (the arena's Bloodsport protocol): a knocked-out fighter may bleed to death.</summary>
    public const int NoFirstAid = 4;
    /// <summary>The bout leaves the leaderboard alone: no ratings, no Arena Marks.</summary>
    public const int Unrated = 8;
    /// <summary>No Results window after the bout.</summary>
    public const int NoResultsWindow = 16;
    /// <summary>Every rule this version knows; any other bit refuses the bout.</summary>
    public const int Known = ToTheDeath | FreeForAll | NoFirstAid | Unrated | NoResultsWindow;

    /// <summary>The rules as words ("to the death, free for all"), "" for none.</summary>
    public static string Describe(int rules)
    {
        var words = new List<string>(5);
        if ((rules & ToTheDeath) != 0) words.Add("to the death");
        if ((rules & FreeForAll) != 0) words.Add("free for all");
        if ((rules & NoFirstAid) != 0) words.Add("no first aid");
        if ((rules & Unrated) != 0) words.Add("unrated");
        if ((rules & NoResultsWindow) != 0) words.Add("no results window");
        return string.Join(", ", words);
    }
}

/// <summary>Where a bout from another mod is. The API shows it as the lower-case word (<see cref="PrisonerBoutLogic{TId}.StateWord"/>).</summary>
public enum PrisonerBoutPhase
{
    /// <summary>Waiting for the arena to be free.</summary>
    Queued,
    /// <summary>Handlers releasing prisoners, fighters walking to the ring, the countdown.</summary>
    Starting,
    /// <summary>The fight.</summary>
    Fighting,
    /// <summary>A fight to the death is decided: the winners are finishing the losers.</summary>
    Finishing,
    /// <summary>Decided: a side won, the last fighter standing won, or a draw.</summary>
    Over,
    /// <summary>Never started (bad request, fighters not available, the arena stayed busy).</summary>
    Refused,
    /// <summary>Started, but ended without a decision (stopped, a fighter vanished, the game was saved during it, a game loaded).</summary>
    Cancelled,
}

/// <summary>One fighter of a bout as reported (immutable).</summary>
public sealed record BoutFighterReport<TId>(
    TId Id, string Name, int Side, bool Prisoner, bool Won, bool Alive, bool Conscious, bool KnockedOut, bool Finished, TId KilledBy,
    string Death, float DamageDealt, float DamageTaken, int HitsLanded, float RatingDelta, int MarksEarned);

/// <summary>A bout as reported (immutable; a new one at every change).</summary>
public sealed record BoutReport<TId>(
    int Id, string Requester, int Rules, PrisonerBoutPhase Phase, string Reason, string Outcome, int WinningSide, TId LastStanding,
    IReadOnlyList<TId> SideA, IReadOnlyList<TId> SideB, IReadOnlyList<BoutFighterReport<TId>> Fighters,
    long QueuedTick, long StartedTick, long EndedTick);

/// <summary>What the bouts of other mods read of the world and do to it. Sim thread, serial steps.</summary>
public interface IPrisonerBoutHost<TId>
{
    TId None { get; }
    bool IsNone(TId c);
    bool Exists(TId c);
    bool IsDead(TId c);
    bool IsUnconscious(TId c);
    string Name(TId c);
    Vector3? Position(TId c);
    /// <summary>The world's tick (1/30 s).</summary>
    long Tick { get; }

    // ---------- the arena now ----------
    bool SparActive { get; }
    /// <summary>The running match's fighters in its order (empty when none runs).</summary>
    IReadOnlyList<TId> SparFighters { get; }
    string SparStatus { get; }
    bool IngressPending { get; }
    string IngressStatus { get; }
    /// <summary>Prisoners walking or carried back to their cages, or a cage lock pending (PrisonerUtil IsReturning / HasPendingCageLocks).</summary>
    bool PrisonersBusy { get; }
    /// <summary>Scratch's town arena runs an event or its aftercare (TownArena.IsBusy).</summary>
    bool TownBusy { get; }
    /// <summary>A save the save safety prepared is not captured yet.</summary>
    bool SaveInFlight { get; }

    // ---------- the set-up (the Arena window's Start) ----------
    /// <summary>The nearest finished player Registry to <paramref name="at"/> within the site search (25,000), or null.</summary>
    ArenaBuilding? FindRegistryNear(Vector3 at);
    ArenaBuilding? BoundRegistry();
    void BindRegistry(ArenaBuilding registry);
    /// <summary>PrisonerUtil.CollectNearbyCagePrisoners around the Registry (also the roster the Arena window shows).</summary>
    void CollectNearbyCagePrisoners(ArenaBuilding registry, List<TId> into);
    bool HasCage(TId c);
    /// <summary>The player's squads' living members (SquadUtil.CollectPlayerSquad).</summary>
    void CollectPlayerSquad(List<TId> into);
    bool HasLocationSite();
    string MissingLocationMessage();
    ArenaMedicalPolicy.Protocol GetProtocol();
    void SetProtocol(ArenaMedicalPolicy.Protocol protocol);
    bool PrepareMatch(IReadOnlyList<TId> prisoners, IReadOnlyList<TId> handlers, out string status);
    bool MatchIncludesPrisoner();
    IReadOnlyList<TId> MatchHandlers();
    /// <summary>PrisonerUtil.ReturnAllToCages: the status ("" for none).</summary>
    string ReturnAllToCages();
    void ClearMatchState();
    bool IngressBegin(MatchRules.MatchMode mode, TId[] fighters, MatchRules.MatchTeam[] teams, TId[] escorts);
    void IngressCancel();
    void SparStopManual();

    // ---------- finishing the losers of a fight to the death ----------
    /// <summary>A walk to <paramref name="to"/> (the next tick).</summary>
    void MoveTo(TId c, Vector3 to);
    /// <summary>It is walking now.</summary>
    bool IsWalking(TId c);
    /// <summary>Stops where it stands (TaskStart.Stand).</summary>
    void StandStill(TId c);
    void Face(TId c, Vector3 at);
    /// <summary>The captive execution clip on (true) or off.</summary>
    void SetFinishClip(TId c, bool on);
    /// <summary>The length of the execution clip, seconds.</summary>
    float FinishClipSeconds { get; }
    /// <summary>One execution blow (CombatSystem.Execute) of <paramref name="executioner"/> on <paramref name="victim"/>: true when it died of it.</summary>
    bool ExecuteBlow(TId executioner, TId victim, int blow);
    /// <summary>The engine's kill, reported as an execution by <paramref name="executioner"/> (none: nobody).</summary>
    void Kill(TId victim, TId executioner);

    void Log(string line);
}

/// <summary>The bouts other mods start: requests, the queue, the running bout, finishing a fight to the death, the reports.</summary>
public sealed class PrisonerBoutLogic<TId> where TId : IEquatable<TId>
{
    public const int MaxFighters = 16;          // SparPodium.Snapshot holds 16 fighters
    public const int MaxQueued = 8;
    public const int MaxKept = 64;              // reports kept for reading (the oldest finished ones go first)
    public const long WaitTicks = 120 * 30;     // 2 minutes of game time waiting for the arena, then refused
    public const float FinishReach = 45f;       // an executioner within this (x/z) of its loser strikes
    public const float FinishStand = 28f;       // where it walks to: this far from the body, on its own side
    public const float FinishSlack = 200f;      // a walk that stopped this close counts (a body it cannot quite reach)
    public const long MoveRepeatTicks = 60;     // a walk is ordered again every 2 s
    public const long SlackAfterTicks = 90;     // ... and the slack counts once 3 s went by
    public const long FinishTimeoutTicks = 30 * 30;   // 30 s for one loser, then the engine's kill
    public const int MaxBlows = 12;             // or after this many blows
    public const float BlowAt = 0.55f;          // the share of the clip at which its blow lands (CaptiveSettings.BlowAt)
    public const float MaxFighterDistance = ArenaUiTexts.MaxFighterDistanceFromRegistry;   // 2,500 from the Registry (the Arena window's rule)

    sealed class Finish
    {
        public TId Target = default!;
        public TId Executioner = default!;
        public bool HasExecutioner;
        public long Assigned;
        public long NextMove;
        public long WalkStarted;
        public int Blows;
        public float Work;
        public long LastTick = -1;
        public bool ClipOn;
        public bool Done;
    }

    sealed class Bout
    {
        public int Id;
        public string Requester = "";
        public int Rules;
        public TId[] SideA = [], SideB = [];
        public long QueuedTick, StartedTick = -1, EndedTick = -1;
        public PrisonerBoutPhase Phase;
        public string Reason = "";
        public TId[] Fighters = [];
        public MatchRules.MatchTeam[] Teams = [];
        public bool[] Prisoner = [];
        public bool ProtocolSet;
        public ArenaMedicalPolicy.Protocol PreviousProtocol, OwnProtocol;
        public bool Restored = true;
        // the result
        public bool HaveResult;
        public SparPodium.OutcomeKind Outcome = SparPodium.OutcomeKind.Stopped;
        public TId LastStanding = default!;
        public SparPodium.FighterRow?[] Rows = [];
        public bool[] AliveAtEnd = [], ConsciousAtEnd = [];
        // deaths: killer and how ("blow", "finished", "bled-out", "other")
        public readonly Dictionary<TId, (TId Killer, string How)> Deaths = [];
        public readonly HashSet<TId> FinishedBy = [];
        // finishing: the losers and the winners as KOWatcher judged them when it first found the fight decided
        public readonly List<Finish> Finishes = [];
        public readonly List<TId> HoldLosers = [], HoldWinners = [];
        public bool Death => (Rules & PrisonerBoutRules.ToTheDeath) != 0;
        public bool FreeForAll => (Rules & PrisonerBoutRules.FreeForAll) != 0;
        public bool Final => Phase is PrisonerBoutPhase.Over or PrisonerBoutPhase.Refused or PrisonerBoutPhase.Cancelled;
    }

    readonly Dictionary<int, Bout> bouts = [];
    readonly List<int> order = [];             // ids in the order they came, for MaxKept
    readonly Queue<Bout> queue = new();
    readonly List<int> changed = [];
    readonly List<(int Id, string By)> cancels = [];
    Bout? current;                             // the bout the arena runs (Starting .. its end), then until its prisoners are back
    readonly List<TId> roster = [], squad = [], handlers = [], prisoners = [];

    /// <summary>The bout the arena runs now, or none (tests, the F10 row).</summary>
    public int CurrentId => current is { Final: false } b ? b.Id : 0;
    public int QueuedCount => queue.Count;

    /// <summary>The bout's phase as the API's word.</summary>
    public static string StateWord(PrisonerBoutPhase phase) => phase switch
    {
        PrisonerBoutPhase.Queued => "queued",
        PrisonerBoutPhase.Starting => "starting",
        PrisonerBoutPhase.Fighting => "fighting",
        PrisonerBoutPhase.Finishing => "finishing",
        PrisonerBoutPhase.Over => "over",
        PrisonerBoutPhase.Refused => "refused",
        _ => "cancelled",
    };

    /// <summary>The outcome as the API's word: "side-a", "side-b", "last-standing", "draw", "stopped"; "" before a result.</summary>
    public static string OutcomeWord(SparPodium.OutcomeKind outcome) => outcome switch
    {
        SparPodium.OutcomeKind.TeamAWins => "side-a",
        SparPodium.OutcomeKind.TeamBWins => "side-b",
        SparPodium.OutcomeKind.LastStanding => "last-standing",
        SparPodium.OutcomeKind.Draw => "draw",
        _ => "stopped",
    };

    /// <summary>Checks a request's shape (any thread, no world): null when it can be queued, else why not.</summary>
    public static string? CheckRequest(TId[]? sideA, TId[]? sideB, int rules, Func<TId, bool> isNone)
    {
        if ((rules & ~PrisonerBoutRules.Known) != 0)
            return string.Create(CultureInfo.InvariantCulture, $"Unknown rule bits {rules & ~PrisonerBoutRules.Known} (this Proving Grounds knows {PrisonerBoutRules.Known})");
        sideA ??= [];
        sideB ??= [];
        bool ffa = (rules & PrisonerBoutRules.FreeForAll) != 0;
        if (ffa)
        {
            if (sideB.Length != 0) return "A free-for-all takes every fighter in the first list and an empty second list";
            if (sideA.Length < 2) return "A free-for-all needs at least two fighters";
        }
        else if (sideA.Length < 1 || sideB.Length < 1)
            return "Each side needs at least one fighter";
        if (sideA.Length + sideB.Length > MaxFighters)
            return string.Create(CultureInfo.InvariantCulture, $"At most {MaxFighters} fighters");
        var seen = new HashSet<TId>();
        foreach (var c in sideA.Concat(sideB))
        {
            if (isNone(c)) return "A fighter is no character";
            if (!seen.Add(c)) return "A fighter is listed twice";
        }
        return null;
    }

    // ---------- requests (sim thread) ----------

    /// <summary>A request (its shape already checked by the caller, or checked here): queued, or refused at once. The report changes.</summary>
    public void Request(IPrisonerBoutHost<TId> h, int id, TId[] sideA, TId[] sideB, int rules, string requester)
    {
        var b = new Bout
        {
            Id = id, Requester = requester ?? "", Rules = rules, SideA = [.. sideA ?? []], SideB = [.. sideB ?? []], QueuedTick = h.Tick,
            Phase = PrisonerBoutPhase.Queued,
        };
        Keep(b);
        string? bad = CheckRequest(b.SideA, b.SideB, rules, h.IsNone);
        if (bad is null && queue.Count >= MaxQueued)
            bad = string.Create(CultureInfo.InvariantCulture, $"{MaxQueued} bouts are already waiting");
        if (bad is not null) { Refuse(h, b, bad); return; }
        queue.Enqueue(b);
        h.Log(string.Create(CultureInfo.InvariantCulture,
            $"bout {b.Id} from {Who(b)} queued: {Names(h, b.SideA)}{(b.FreeForAll ? "" : " vs " + Names(h, b.SideB))}{RulesText(b)}"));
    }

    /// <summary>Stop a bout: a queued one is refused, a starting one cancelled (the prisoners go back), a running one stopped. False for an
    /// unknown or finished bout.</summary>
    public bool Cancel(int id, string by)
    {
        if (!bouts.TryGetValue(id, out var b) || b.Final) return false;
        cancels.Add((id, string.IsNullOrWhiteSpace(by) ? "another mod" : by));
        return true;
    }

    /// <summary>The ids whose report changed since the last call (in order), then forgotten.</summary>
    public int[] TakeChanged()
    {
        if (changed.Count == 0) return [];
        var ids = changed.Distinct().ToArray();
        changed.Clear();
        return ids;
    }

    /// <summary>The bout's report now, or null for an unknown id.</summary>
    public BoutReport<TId>? Report(IPrisonerBoutHost<TId> h, int id) => bouts.TryGetValue(id, out var b) ? Build(h, b) : null;

    // ---------- the queries of the other subsystems (sim thread) ----------

    /// <summary>The running match is a bout of ours that leaves the leaderboard alone.</summary>
    public bool CurrentMatchUnrated => Running is { } b && (b.Rules & PrisonerBoutRules.Unrated) != 0;

    /// <summary>The running match is a bout of ours without a Results window.</summary>
    public bool CurrentMatchQuiet => Running is { } b && (b.Rules & PrisonerBoutRules.NoResultsWindow) != 0;

    /// <summary>The running match is a fight to the death of ours (KOWatcher ends it only on a whole side down).</summary>
    public bool CurrentMatchToTheDeath => Running is { Death: true };

    /// <summary>The prisoner's death needs no "could not secure" warning: it died in a bout of ours (the report says how).</summary>
    public bool DeathExpected(IPrisonerBoutHost<TId> h, TId c) =>
        current is { } b && b.Phase >= PrisonerBoutPhase.Fighting && Array.IndexOf(b.Fighters, c) >= 0 && h.IsDead(c);

    /// <summary>The survivors of our fight to the death get first aid on the way back (asked once the match stopped; not with No first aid).</summary>
    public bool SurvivorsGetAid => current is { Death: true } b && (b.Rules & PrisonerBoutRules.NoFirstAid) == 0 && b.Phase >= PrisonerBoutPhase.Fighting;

    Bout? Running => current is { Phase: PrisonerBoutPhase.Fighting or PrisonerBoutPhase.Finishing } b ? b : null;

    /// <summary>A death the engine reported (ICharacterDeathObserver): kept when the victim fights in the running bout. <paramref name="how"/>
    /// is "blow", "finished", "bled-out" or "other".</summary>
    public void OnDeath(TId victim, TId killer, string how)
    {
        if (current is not { } b || b.Phase < PrisonerBoutPhase.Fighting || b.Final) return;
        if (Array.IndexOf(b.Fighters, victim) < 0 || b.Deaths.ContainsKey(victim)) return;
        b.Deaths[victim] = (killer, how);
        if (how == "finished" && b.Phase == PrisonerBoutPhase.Finishing) b.FinishedBy.Add(victim);
    }

    /// <summary>The match result (SparSession's result block, the session still listing its fighters): kept for our running bout.
    /// <paramref name="participant"/> turns a row's participant index into the character.</summary>
    public void OnMatchResult(IPrisonerBoutHost<TId> h, SparPodium.Snapshot snapshot, Func<int, TId> participant)
    {
        if (Running is not { } b) return;
        b.HaveResult = true;
        b.Outcome = snapshot.Outcome;
        b.LastStanding = snapshot.Outcome == SparPodium.OutcomeKind.LastStanding ? participant(snapshot.LastStandingId) : h.None;
        b.Rows = new SparPodium.FighterRow?[b.Fighters.Length];
        for (int r = 0; r < snapshot.FighterCount; r++)
        {
            TId c = participant(snapshot.Fighters[r].Id);
            int i = Array.IndexOf(b.Fighters, c);
            if (i >= 0) b.Rows[i] = snapshot.Fighters[r];
        }
        b.AliveAtEnd = new bool[b.Fighters.Length];
        b.ConsciousAtEnd = new bool[b.Fighters.Length];
        for (int i = 0; i < b.Fighters.Length; i++)
        {
            TId c = b.Fighters[i];
            bool alive = h.Exists(c) && !h.IsDead(c);
            b.AliveAtEnd[i] = alive;
            b.ConsciousAtEnd[i] = alive && !h.IsUnconscious(c);
        }
        ClearClips(h, b);
    }

    /// <summary>KOWatcher found the match decided (port only, before its stop; <paramref name="snapshot"/> as it judged it, an eliminated
    /// fighter not conscious): true holds the stop while the winners of our fight to the death finish the losers; false lets it stop now (not
    /// ours, not to the death, a draw, or every loser dead).</summary>
    public bool HoldMatchEnd(IPrisonerBoutHost<TId> h, MatchRules.MatchEndKind end, TId[] fighters, MatchRules.MatchParticipant[] snapshot, int count)
    {
        if (Running is not { Death: true } b || end is MatchRules.MatchEndKind.None or MatchRules.MatchEndKind.Draw) return false;
        if (b.Phase != PrisonerBoutPhase.Finishing)
        {
            b.HoldLosers.Clear();
            b.HoldWinners.Clear();
            for (int i = 0; i < count && i < fighters.Length && i < snapshot.Length; i++)
            {
                bool winner = end switch
                {
                    MatchRules.MatchEndKind.TeamWipeA => snapshot[i].Team == MatchRules.MatchTeam.TeamB,
                    MatchRules.MatchEndKind.TeamWipeB => snapshot[i].Team == MatchRules.MatchTeam.TeamA,
                    _ => snapshot[i].Conscious,   // the last one standing
                };
                (winner ? b.HoldWinners : b.HoldLosers).Add(fighters[i]);
            }
        }
        bool anyAlive = false;
        foreach (var c in b.HoldLosers)
            if (h.Exists(c) && !h.IsDead(c)) { anyAlive = true; break; }
        if (!anyAlive)
        {
            ClearClips(h, b);
            b.Finishes.Clear();
            return false;
        }
        if (b.Phase != PrisonerBoutPhase.Finishing)
        {
            b.Phase = PrisonerBoutPhase.Finishing;
            b.Finishes.Clear();
            foreach (var c in b.HoldLosers)
                if (h.Exists(c) && !h.IsDead(c)) b.Finishes.Add(new Finish { Target = c, Executioner = h.None, Assigned = h.Tick });
            h.Log(string.Create(CultureInfo.InvariantCulture,
                $"bout {b.Id}: decided ({EndWord(end)}); finishing {b.Finishes.Count}: {Names(h, b.Finishes.Select(f => f.Target))}"));
            changed.Add(b.Id);
        }
        return true;
    }

    // ---------- the tick (sim thread, serial: the frame loop, after KOWatcher) ----------

    public void Tick(IPrisonerBoutHost<TId> h)
    {
        TakeCancels(h);
        if (current is { } b)
        {
            if (!b.Final) Track(h, b);
            if (b.Final && !b.Restored && ArenaFree(h, out _)) Restore(h, b);
            if (b.Final && b.Restored) current = null;
        }
        if (current is null) StartNext(h);
        else ExpireQueued(h);
    }

    /// <summary>The world is gone (a load, back to the menu; called after its match was abandoned): a bout waiting is refused, one started is
    /// cancelled, and a medical protocol a bout set is put back. Nothing else is touched in the old world.</summary>
    public void AbandonWorld(IPrisonerBoutHost<TId> h)
    {
        if (current is { Restored: false } c) Restore(h, c);
        foreach (var b in bouts.Values)
        {
            if (b.Final) continue;
            b.Reason = b.Phase == PrisonerBoutPhase.Queued ? "The game was loaded or left before the bout started" : "The game was loaded or left during the bout";
            b.Phase = b.Phase == PrisonerBoutPhase.Queued ? PrisonerBoutPhase.Refused : PrisonerBoutPhase.Cancelled;
            b.EndedTick = h.Tick;
            ClearClips(h, b);
            changed.Add(b.Id);
        }
        queue.Clear();
        current = null;
        cancels.Clear();
    }

    void TakeCancels(IPrisonerBoutHost<TId> h)
    {
        if (cancels.Count == 0) return;
        foreach (var (id, by) in cancels)
        {
            if (!bouts.TryGetValue(id, out var b) || b.Final) continue;
            string why = "Cancelled by " + by;
            switch (b.Phase)
            {
                case PrisonerBoutPhase.Queued:
                    Refuse(h, b, why);
                    break;
                case PrisonerBoutPhase.Starting:
                    if (h.IngressPending) h.IngressCancel();
                    End(h, b, PrisonerBoutPhase.Cancelled, why);
                    break;
                default:
                    b.Reason = why;   // the stop's result comes through OnMatchResult (Stopped), then Track ends it Cancelled
                    if (h.SparActive) h.SparStopManual();
                    break;
            }
        }
        cancels.Clear();
    }

    void Track(IPrisonerBoutHost<TId> h, Bout b)
    {
        switch (b.Phase)
        {
            case PrisonerBoutPhase.Starting:
                if (h.SparActive && SameFighters(h.SparFighters, b.Fighters))
                {
                    b.Phase = PrisonerBoutPhase.Fighting;
                    b.StartedTick = h.Tick;
                    changed.Add(b.Id);
                    h.Log(string.Create(CultureInfo.InvariantCulture, $"bout {b.Id}: fighting"));
                }
                else if (h.SparActive || !h.IngressPending)
                {
                    string why = FirstLine(h.SparActive ? "Another match started first" : h.IngressStatus);
                    End(h, b, PrisonerBoutPhase.Cancelled, why.Length == 0 ? "The walk to the ring ended without a fight" : why);
                }
                break;
            case PrisonerBoutPhase.Fighting:
            case PrisonerBoutPhase.Finishing:
                if (h.SparActive && SameFighters(h.SparFighters, b.Fighters))
                {
                    if (b.Phase == PrisonerBoutPhase.Finishing) FinishStep(h, b);
                    break;
                }
                ClearClips(h, b);
                if (!b.HaveResult)
                {
                    string status = FirstLine(h.SparStatus);
                    End(h, b, PrisonerBoutPhase.Cancelled, b.Reason.Length != 0 ? b.Reason : status.Length != 0 ? status : "The match ended without a result");
                }
                else if (b.Outcome == SparPodium.OutcomeKind.Stopped)
                    End(h, b, PrisonerBoutPhase.Cancelled, b.Reason.Length != 0 ? b.Reason : "Stopped");
                else
                    End(h, b, PrisonerBoutPhase.Over, FirstLine(h.SparStatus));
                break;
        }
    }

    // A loser who got up stops the finishing (the fight goes on: KOWatcher no longer finds the match decided, so it is not held).
    void FinishStep(IPrisonerBoutHost<TId> h, Bout b)
    {
        foreach (var f in b.Finishes)
        {
            if (f.Done) continue;
            if (!h.Exists(f.Target) || h.IsDead(f.Target)) { DoneWith(h, f); continue; }
            // in a free-for-all a knocked-out fighter stays out of the match (KO elimination), so getting up changes nothing
            if (!b.FreeForAll && !h.IsUnconscious(f.Target))
            {
                ClearClips(h, b);
                b.Finishes.Clear();
                b.Phase = PrisonerBoutPhase.Fighting;
                changed.Add(b.Id);
                h.Log(string.Create(CultureInfo.InvariantCulture, $"bout {b.Id}: {h.Name(f.Target)} got up before the last blow; the fight goes on"));
                return;
            }
        }
        long now = h.Tick;
        foreach (var f in b.Finishes)
        {
            if (f.Done) continue;
            if (f.HasExecutioner && !Standing(h, f.Executioner)) { ClipOff(h, f); f.HasExecutioner = false; }
            if (!f.HasExecutioner && TryPickExecutioner(h, b, f, out TId ex))
            {
                f.Executioner = ex;
                f.HasExecutioner = true;
                f.NextMove = now;
                f.WalkStarted = now;
                f.LastTick = -1;
            }
            if (now - f.Assigned >= FinishTimeoutTicks || f.Blows >= MaxBlows)
            {
                TId by = f.HasExecutioner ? f.Executioner : h.None;
                h.Log(string.Create(CultureInfo.InvariantCulture,
                    $"bout {b.Id}: {h.Name(f.Target)} still alive after {f.Blows} blows / {(now - f.Assigned) / 30} s: killed outright"));
                h.Kill(f.Target, by);
                b.FinishedBy.Add(f.Target);
                if (!b.Deaths.ContainsKey(f.Target)) b.Deaths[f.Target] = (by, "finished");
                DoneWith(h, f);
                continue;
            }
            if (!f.HasExecutioner) continue;
            Strike(h, b, f, now);
        }
    }

    void Strike(IPrisonerBoutHost<TId> h, Bout b, Finish f, long now)
    {
        if (h.Position(f.Executioner) is not { } ep || h.Position(f.Target) is not { } tp) return;
        float dist = Horizontal(ep, tp);
        // at the body; or close and already striking; or close where a walk of 3 s or more stopped (a body it cannot quite reach)
        bool striking = f.LastTick >= 0;
        bool atReach = dist <= FinishReach ||
            dist <= FinishSlack && (striking || !h.IsWalking(f.Executioner) && now - f.WalkStarted >= SlackAfterTicks);
        if (!atReach)
        {
            ClipOff(h, f);
            f.Work = 0f;
            f.LastTick = -1;
            if (now >= f.NextMove)
            {
                h.MoveTo(f.Executioner, StandPoint(ep, tp));
                f.NextMove = now + MoveRepeatTicks;
            }
            return;
        }
        if (f.LastTick < 0) { h.StandStill(f.Executioner); f.LastTick = now; }
        h.Face(f.Executioner, tp);
        if (!f.ClipOn) { h.SetFinishClip(f.Executioner, true); f.ClipOn = true; }
        f.Work += Math.Clamp(now - f.LastTick, 0, 30) / 30f;
        f.LastTick = now;
        float clip = MathF.Max(h.FinishClipSeconds, 0.1f);
        if (f.Work < f.Blows * clip) f.Work = f.Blows * clip;   // back after a walk: the clip starts again at the next blow
        if (f.Work < (f.Blows + BlowAt) * clip) return;
        f.Blows++;
        bool died = h.ExecuteBlow(f.Executioner, f.Target, f.Blows);
        if (died || h.IsDead(f.Target))
        {
            if (!b.Deaths.ContainsKey(f.Target)) b.Deaths[f.Target] = (f.Executioner, "finished");
            b.FinishedBy.Add(f.Target);
            DoneWith(h, f);
        }
    }

    static void ClipOff(IPrisonerBoutHost<TId> h, Finish f)
    {
        if (!f.ClipOn) return;
        f.ClipOn = false;
        h.SetFinishClip(f.Executioner, false);
    }

    void DoneWith(IPrisonerBoutHost<TId> h, Finish f)
    {
        f.Done = true;
        if (f.HasExecutioner) ClipOff(h, f);
        f.HasExecutioner = false;
    }

    bool TryPickExecutioner(IPrisonerBoutHost<TId> h, Bout b, Finish f, out TId best)
    {
        best = h.None;
        if (h.Position(f.Target) is not { } tp) return false;
        bool found = false;
        float bestDist = float.MaxValue;
        foreach (var w in b.HoldWinners)
        {
            if (!Standing(h, w) || Busy(b, w, f) || h.Position(w) is not { } wp) continue;
            float d = Horizontal(wp, tp);
            if (d < bestDist) { bestDist = d; best = w; found = true; }
        }
        return found;
    }

    static bool Busy(Bout b, TId w, Finish except)
    {
        foreach (var f in b.Finishes)
            if (!ReferenceEquals(f, except) && !f.Done && f.HasExecutioner && f.Executioner.Equals(w)) return true;
        return false;
    }

    bool Standing(IPrisonerBoutHost<TId> h, TId c) => !h.IsNone(c) && h.Exists(c) && !h.IsDead(c) && !h.IsUnconscious(c);

    // ---------- starting ----------

    bool ArenaFree(IPrisonerBoutHost<TId> h, out string busy)
    {
        busy = h.SaveInFlight ? "a save is being written"
            : h.SparActive ? "a match is running"
            : h.IngressPending ? "fighters are walking to a fight"
            : h.PrisonersBusy ? "prisoners are being taken back to their cages"
            : h.TownBusy ? "Scratch's arena is busy"
            : "";
        return busy.Length == 0;
    }

    void ExpireQueued(IPrisonerBoutHost<TId> h)
    {
        while (queue.TryPeek(out var q) && q.Final) queue.Dequeue();
        if (!queue.TryPeek(out var first) || h.Tick - first.QueuedTick < WaitTicks) return;
        queue.Dequeue();
        ArenaFree(h, out string busy);
        Refuse(h, first, "The arena stayed busy for 2 minutes" + (busy.Length != 0 ? " (" + busy + ")" : ""));
    }

    void StartNext(IPrisonerBoutHost<TId> h)
    {
        while (queue.TryPeek(out var q) && q.Final) queue.Dequeue();
        if (queue.Count == 0) return;
        if (!ArenaFree(h, out _)) { ExpireQueued(h); return; }
        var b = queue.Dequeue();
        string? why = TryStart(h, b);
        if (why is not null) { Refuse(h, b, why); return; }
        current = b;
    }

    /// <summary>The Arena window's Start for this bout (ArenaUILogic.OnStart's order): null when the walk to the ring began, else why not
    /// (everything it did undone).</summary>
    string? TryStart(IPrisonerBoutHost<TId> h, Bout b)
    {
        var all = b.SideA.Concat(b.SideB).ToArray();
        foreach (var c in all)
        {
            if (!h.Exists(c)) return "A fighter is gone";
            if (h.IsDead(c)) return h.Name(c) + " is dead";
            if (h.IsUnconscious(c)) return h.Name(c) + " is unconscious";
        }

        // the Registry: the bound one if every fighter is near it, else the nearest finished one to the first fighter
        var registry = h.BoundRegistry();
        if (registry is not { } bound || !all.All(c => Near(h, c, bound)))
        {
            if (h.Position(all[0]) is not { } at || h.FindRegistryNear(at) is not { } found)
                return "No finished Arena Registry near the fighters";
            registry = found;
        }
        var reg = registry.Value;
        h.BindRegistry(reg);
        roster.Clear();
        h.CollectNearbyCagePrisoners(reg, roster);
        squad.Clear();
        h.CollectPlayerSquad(squad);

        prisoners.Clear();
        var isPrisoner = new bool[all.Length];
        for (int i = 0; i < all.Length; i++)
        {
            TId c = all[i];
            if (roster.Contains(c))
            {
                if (!h.HasCage(c)) return h.Name(c) + " has no cage";
                isPrisoner[i] = true;
                prisoners.Add(c);
            }
            else if (squad.Contains(c))
            {
                if (!Near(h, c, reg)) return h.Name(c) + " is too far from the Registry";
            }
            else return h.Name(c) + " is neither a prisoner in a cage near the Registry nor in your squad";
        }

        handlers.Clear();
        foreach (var c in squad)
        {
            if (handlers.Count >= prisoners.Count) break;
            if (Array.IndexOf(all, c) >= 0 || roster.Contains(c) || !Standing(h, c) || !Near(h, c, reg)) continue;
            handlers.Add(c);
        }
        if (handlers.Count < prisoners.Count)
            return string.Create(CultureInfo.InvariantCulture,
                $"Not enough handlers: {prisoners.Count} prisoner{(prisoners.Count == 1 ? "" : "s")} need as many free squad members near the Registry, {handlers.Count} found");

        if (!h.HasLocationSite()) return FirstLine(h.MissingLocationMessage());

        b.Fighters = all;
        b.Prisoner = isPrisoner;
        b.Teams = new MatchRules.MatchTeam[all.Length];
        for (int i = 0; i < all.Length; i++)
            b.Teams[i] = b.FreeForAll ? MatchRules.MatchTeam.None : i < b.SideA.Length ? MatchRules.MatchTeam.TeamA : MatchRules.MatchTeam.TeamB;

        b.PreviousProtocol = h.GetProtocol();
        b.OwnProtocol = (b.Rules & (PrisonerBoutRules.ToTheDeath | PrisonerBoutRules.NoFirstAid)) != 0
            ? ArenaMedicalPolicy.Protocol.Bloodsport : ArenaMedicalPolicy.Protocol.RingsideAid;
        h.SetProtocol(b.OwnProtocol);
        b.ProtocolSet = true;
        b.Restored = false;

        if (prisoners.Count != 0)
        {
            if (!h.PrepareMatch(prisoners, handlers, out string prep))
            {
                if (h.MatchIncludesPrisoner())
                {
                    string back = h.ReturnAllToCages();
                    if (back.Length != 0) prep = back;
                }
                Restore(h, b);
                return FirstLine(prep).Length != 0 ? FirstLine(prep) : "The prisoners could not be prepared";
            }
        }
        else h.ClearMatchState();

        var escorts = h.MatchHandlers().ToArray();
        var mode = b.FreeForAll ? MatchRules.MatchMode.LastStanding : MatchRules.MatchMode.TeamAvB;
        if (!h.IngressBegin(mode, all, b.Teams, escorts))
        {
            string status = FirstLine(h.IngressStatus);
            if (h.MatchIncludesPrisoner())
            {
                string back = FirstLine(h.ReturnAllToCages());
                if (back.Length != 0) status = back;
            }
            Restore(h, b);
            return status.Length != 0 ? status : "The walk to the ring could not start";
        }

        b.Phase = PrisonerBoutPhase.Starting;
        changed.Add(b.Id);
        h.Log(string.Create(CultureInfo.InvariantCulture,
            $"bout {b.Id}: starting ({prisoners.Count} prisoner{(prisoners.Count == 1 ? "" : "s")}, handlers {Names(h, handlers)}){RulesText(b)}"));
        return null;
    }

    void Restore(IPrisonerBoutHost<TId> h, Bout b)
    {
        b.Restored = true;
        if (!b.ProtocolSet) return;
        b.ProtocolSet = false;
        if (h.GetProtocol() == b.OwnProtocol && b.OwnProtocol != b.PreviousProtocol) h.SetProtocol(b.PreviousProtocol);
    }

    // ---------- ends and reports ----------

    void Refuse(IPrisonerBoutHost<TId> h, Bout b, string why)
    {
        b.Phase = PrisonerBoutPhase.Refused;
        b.Reason = why;
        b.EndedTick = h.Tick;
        changed.Add(b.Id);
        h.Log(string.Create(CultureInfo.InvariantCulture, $"bout {b.Id} from {Who(b)} refused: {why}"));
    }

    void End(IPrisonerBoutHost<TId> h, Bout b, PrisonerBoutPhase phase, string reason)
    {
        b.Phase = phase;
        b.Reason = reason;
        b.EndedTick = h.Tick;
        changed.Add(b.Id);
        var r = Build(h, b);
        var alive = r.Fighters.Where(f => f.Alive).Select(f => f.Name);
        var dead = r.Fighters.Where(f => !f.Alive).Select(f => f.Name + (f.Death.Length != 0 ? " (" + f.Death + ")" : ""));
        h.Log(string.Create(CultureInfo.InvariantCulture,
            $"bout {b.Id}: {StateWord(phase)}{(r.Outcome.Length != 0 ? ", " + r.Outcome : "")}: {reason}; alive: {Join(alive)}; dead: {Join(dead)}"));
    }

    void Keep(Bout b)
    {
        bouts[b.Id] = b;
        order.Add(b.Id);
        changed.Add(b.Id);
        for (int i = 0; order.Count > MaxKept && i < order.Count; )
        {
            if (bouts.TryGetValue(order[i], out var old) && old.Final && !ReferenceEquals(old, current)) { bouts.Remove(order[i]); order.RemoveAt(i); }
            else i++;
        }
    }

    BoutReport<TId> Build(IPrisonerBoutHost<TId> h, Bout b)
    {
        var fighters = new List<BoutFighterReport<TId>>();
        var all = b.Fighters.Length != 0 ? b.Fighters : b.SideA.Concat(b.SideB).ToArray();
        int winningSide = 0;
        string outcome = "";
        if (b.HaveResult && b.Phase is PrisonerBoutPhase.Over or PrisonerBoutPhase.Cancelled)
        {
            outcome = OutcomeWord(b.Outcome);
            winningSide = b.Outcome == SparPodium.OutcomeKind.TeamAWins ? 1 : b.Outcome == SparPodium.OutcomeKind.TeamBWins ? 2 : 0;
        }
        for (int i = 0; i < all.Length; i++)
        {
            TId c = all[i];
            int side = b.FreeForAll ? 0 : i < b.SideA.Length ? 1 : 2;
            bool final = b.Final && b.HaveResult && b.AliveAtEnd.Length == all.Length;
            bool exists = h.Exists(c);
            bool alive = final ? b.AliveAtEnd[i] && !(b.Deaths.ContainsKey(c)) : exists && !h.IsDead(c);
            bool conscious = final ? b.ConsciousAtEnd[i] && alive : alive && !h.IsUnconscious(c);
            bool won = winningSide != 0 ? side == winningSide
                : b.HaveResult && b.Outcome == SparPodium.OutcomeKind.LastStanding && !h.IsNone(b.LastStanding) && c.Equals(b.LastStanding);
            var row = i < b.Rows.Length ? b.Rows[i] : null;
            var (killer, how) = b.Deaths.TryGetValue(c, out var d) ? d : (h.None, alive ? "" : (exists && h.IsDead(c) ? "other" : ""));
            fighters.Add(new BoutFighterReport<TId>(
                c, exists ? h.Name(c) : (row?.Name ?? ""), side, i < b.Prisoner.Length && b.Prisoner[i], won, alive, conscious,
                row is { EliminationIndex: >= 0 } || (!conscious && b.Phase >= PrisonerBoutPhase.Fighting),
                b.FinishedBy.Contains(c), killer, how,
                row?.DamageDealt ?? 0f, row?.DamageTaken ?? 0f, row?.HitsLanded ?? 0,
                row is { RatingUpdated: true } rr ? rr.RatingDelta : 0f, row is { MarksUpdated: true } mr ? mr.MarksEarned : 0));
        }
        return new BoutReport<TId>(b.Id, b.Requester, b.Rules, b.Phase, b.Reason, outcome, winningSide,
            b.HaveResult ? b.LastStanding : h.None, b.SideA, b.SideB, fighters, b.QueuedTick, b.StartedTick, b.EndedTick);
    }

    // ---------- small helpers ----------

    void ClearClips(IPrisonerBoutHost<TId> h, Bout b)
    {
        foreach (var f in b.Finishes)
            if (f.HasExecutioner) { ClipOff(h, f); f.HasExecutioner = false; }
    }

    bool Near(IPrisonerBoutHost<TId> h, TId c, ArenaBuilding registry) =>
        h.Position(c) is { } p && Horizontal(p, registry.Position) <= MaxFighterDistance;

    static bool SameFighters(IReadOnlyList<TId> running, TId[] ours)
    {
        if (running.Count != ours.Length) return false;
        for (int i = 0; i < ours.Length; i++)
            if (!running.Contains(ours[i])) return false;
        return true;
    }

    static float Horizontal(Vector3 a, Vector3 b)
    {
        float dx = a.X - b.X, dz = a.Z - b.Z;
        return MathF.Sqrt(dx * dx + dz * dz);
    }

    // FinishStand from the body, on the executioner's side (straight at the body when they stand on it)
    static Vector3 StandPoint(Vector3 from, Vector3 body)
    {
        float dx = from.X - body.X, dz = from.Z - body.Z;
        float len = MathF.Sqrt(dx * dx + dz * dz);
        if (len < 1f) return body;
        return new Vector3(body.X + dx / len * FinishStand, body.Y, body.Z + dz / len * FinishStand);
    }

    static string EndWord(MatchRules.MatchEndKind end) => end switch
    {
        MatchRules.MatchEndKind.TeamWipeA => "side A down",
        MatchRules.MatchEndKind.TeamWipeB => "side B down",
        MatchRules.MatchEndKind.LastStanding => "last standing",
        _ => MatchRules.EndKindName(end),
    };

    static string FirstLine(string? s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        int n = s.IndexOf('\n');
        return (n < 0 ? s : s[..n]).Trim();
    }

    static string Who(Bout b) => b.Requester.Length != 0 ? b.Requester : "another mod";
    static string RulesText(Bout b) => b.Rules == 0 ? "" : " (" + PrisonerBoutRules.Describe(b.Rules) + ")";
    static string Join(IEnumerable<string> names) { var s = string.Join(", ", names); return s.Length == 0 ? "nobody" : s; }
    string Names(IPrisonerBoutHost<TId> h, IEnumerable<TId> ids) => Join(ids.Select(c => h.Exists(c) ? h.Name(c) : "?"));
}
