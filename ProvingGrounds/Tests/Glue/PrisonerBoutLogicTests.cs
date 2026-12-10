using System.Numerics;
using ProvingGrounds.Core;
using ProvingGrounds.Core.Glue;
using static ProvingGrounds.Core.MatchRules;

namespace ProvingGrounds.Tests.Glue;

/// <summary>API version 2 (port only): the bouts other mods start (Core/Glue/PrisonerBoutLogic.cs) over a fake world: the request checks, the
/// queue, the Arena window's start, the phases, a fight to the death held and its losers finished, the report; and the session / KOWatcher
/// hooks (SparSessionLogic, KOWatcherLogic over SparFakeHost).</summary>
public class PrisonerBoutLogicTests
{
    const int Rules0 = 0, Death = PrisonerBoutRules.ToTheDeath, Ffa = PrisonerBoutRules.FreeForAll;

    sealed class Fake : IPrisonerBoutHost<int>
    {
        public sealed class Ch { public string Name = ""; public bool Dead, Out, Gone, Walking; public Vector3 Pos; }
        public readonly Dictionary<int, Ch> C = [];
        public readonly List<string> Calls = [];
        public readonly List<string> Lines = [];
        public readonly HashSet<int> Roster = [], Squad = [], NoCage = [];
        public bool Spar, Ingress, Busy, Town, Save, Site = true, Prepare = true, Begin = true, IncludesPrisoner;
        public string IngressText = "", SparText = "";
        public List<int> Fighting = [];
        public ArenaBuilding? Registry = new ArenaBuilding(ArenaBuildingSource.Player, "reg", "rec", null, true, Vector3.Zero, 0f);
        public ArenaBuilding? Bound;
        public ArenaMedicalPolicy.Protocol Protocol = ArenaMedicalPolicy.Protocol.RingsideAid;
        public long T = 1000;
        public Func<int, int, bool>? Blow;   // (executioner, victim) -> died

        public Ch Add(int id, string name, float x = 0, bool prisoner = false)
        {
            var c = new Ch { Name = name, Pos = new Vector3(x, 0, 0) };
            C[id] = c;
            (prisoner ? Roster : Squad).Add(id);
            return c;
        }

        public int None => -1;
        public bool IsNone(int c) => c < 0;
        public bool Exists(int c) => C.TryGetValue(c, out var x) && !x.Gone;
        public bool IsDead(int c) => C.TryGetValue(c, out var x) && x.Dead;
        public bool IsUnconscious(int c) => C.TryGetValue(c, out var x) && x.Out;
        public string Name(int c) => C.TryGetValue(c, out var x) ? x.Name : "?";
        public Vector3? Position(int c) => C.TryGetValue(c, out var x) ? x.Pos : null;
        public long Tick => T;
        public bool SparActive => Spar;
        public IReadOnlyList<int> SparFighters => Spar ? Fighting : [];
        public string SparStatus => SparText;
        public bool IngressPending => Ingress;
        public string IngressStatus => IngressText;
        public bool PrisonersBusy => Busy;
        public bool TownBusy => Town;
        public bool SaveInFlight => Save;
        public ArenaBuilding? FindRegistryNear(Vector3 at) => Registry;
        public ArenaBuilding? BoundRegistry() => Bound;
        public void BindRegistry(ArenaBuilding registry) { Bound = registry; Calls.Add("bind"); }
        public void CollectNearbyCagePrisoners(ArenaBuilding registry, List<int> into) => into.AddRange(Roster.Order());
        public bool HasCage(int c) => !NoCage.Contains(c);
        public void CollectPlayerSquad(List<int> into) => into.AddRange(Squad.Order());
        public bool HasLocationSite() => Site;
        public string MissingLocationMessage() => "Build an arena first";
        public ArenaMedicalPolicy.Protocol GetProtocol() => Protocol;
        public void SetProtocol(ArenaMedicalPolicy.Protocol protocol) { Protocol = protocol; Calls.Add("protocol:" + protocol); }
        public bool PrepareMatch(IReadOnlyList<int> prisoners, IReadOnlyList<int> handlers, out string status)
        {
            Calls.Add($"prepare:{string.Join(",", prisoners)}|{string.Join(",", handlers)}");
            status = Prepare ? "" : "A cage is locked";
            IncludesPrisoner = prisoners.Count > 0;
            Handlers = [.. handlers];
            return Prepare;
        }
        public bool MatchIncludesPrisoner() => IncludesPrisoner;
        public List<int> Handlers = [];
        public IReadOnlyList<int> MatchHandlers() => Handlers;
        public string ReturnAllToCages() { Calls.Add("returnall"); return ""; }
        public void ClearMatchState() => Calls.Add("clearmatch");
        public bool IngressBegin(MatchMode mode, int[] fighters, MatchTeam[] teams, int[] escorts)
        {
            Calls.Add($"begin:{mode}:{string.Join(",", fighters)}:{string.Join(",", teams.Select(t => (int)t))}:{string.Join(",", escorts)}");
            if (!Begin) { IngressText = "No ring site"; return false; }
            Ingress = true;
            return true;
        }
        public void IngressCancel() { Ingress = false; Calls.Add("ingresscancel"); }
        public void SparStopManual() { Calls.Add("stopmanual"); }
        public void MoveTo(int c, Vector3 to) { Calls.Add($"move:{c}"); C[c].Walking = true; }
        public bool IsWalking(int c) => C[c].Walking;
        public void StandStill(int c) => Calls.Add($"stand:{c}");
        public void Face(int c, Vector3 at) { }
        public void SetFinishClip(int c, bool on) => Calls.Add($"clip:{c}:{(on ? "on" : "off")}");
        public float FinishClipSeconds => 1.0f;
        public bool ExecuteBlow(int executioner, int victim, int blow)
        {
            Calls.Add($"blow:{executioner}>{victim}#{blow}");
            bool died = Blow?.Invoke(executioner, victim) == true;
            if (died) C[victim].Dead = true;
            return died;
        }
        public void Kill(int victim, int executioner) { Calls.Add($"kill:{victim}<{executioner}"); C[victim].Dead = true; }
        public void Log(string line) => Lines.Add(line);
    }

    sealed class Rig
    {
        public readonly Fake H = new();
        public readonly PrisonerBoutLogic<int> L = new();
        public void Step(long ticks = 1) { H.T += ticks; L.Tick(H); }
        public BoutReport<int> R(int id) => L.Report(H, id)!;

        /// <summary>Prisoners 1 and 2 (caged), squad 10 and 11 (handlers), 12 a squad fighter; all at the Registry.</summary>
        public Rig()
        {
            H.Add(1, "Bandit", 100, prisoner: true);
            H.Add(2, "Dust King", 120, prisoner: true);
            H.Add(10, "Beep", 200);
            H.Add(11, "Ruka", 220);
            H.Add(12, "Hamut", 240);
        }

        /// <summary>The bout requested, started, walked in and fighting (the match lists the fighters).</summary>
        public int Fighting(int[] a, int[] b, int rules)
        {
            L.Request(H, 1, a, b, rules, "test");
            Step();
            Assert.Equal(PrisonerBoutPhase.Starting, R(1).Phase);
            H.Ingress = false;
            H.Spar = true;
            H.Fighting = [.. a, .. b];
            Step();
            Assert.Equal(PrisonerBoutPhase.Fighting, R(1).Phase);
            return 1;
        }

        /// <summary>The match result as SparSession hands it over, then the match stops.</summary>
        public void Result(SparPodium.OutcomeKind outcome, int[] order, int lastStanding = -1)
        {
            var snap = new SparPodium.Snapshot { Outcome = outcome, FighterCount = order.Length, LastStandingId = Math.Max(0, Array.IndexOf(order, lastStanding)) };
            for (int i = 0; i < order.Length; i++)
                snap.Fighters[i] = new SparPodium.FighterRow { Id = i, Name = H.Name(order[i]), DamageDealt = 10 * (i + 1), EliminationIndex = H.C[order[i]].Out || H.C[order[i]].Dead ? 0 : -1 };
            L.OnMatchResult(H, snap, i => order[i]);
            H.Spar = false;
            H.SparText = "Over: Team B wiped";
        }

        public MatchParticipant[] Snapshot(int[] order, MatchTeam[] teams) => [.. order.Select((c, i) =>
            new MatchParticipant { Id = i, Team = teams[i], Dead = H.C[c].Dead, Conscious = !H.C[c].Dead && !H.C[c].Out })];
    }

    // ---------- the request ----------

    [Theory]
    [InlineData(new[] { 1 }, new int[0], Rules0, "Each side needs at least one fighter")]
    [InlineData(new[] { 1, 2 }, new[] { 3 }, Ffa, "A free-for-all takes every fighter in the first list and an empty second list")]
    [InlineData(new[] { 1 }, new int[0], Ffa, "A free-for-all needs at least two fighters")]
    [InlineData(new[] { 1, 2 }, new[] { 2 }, Rules0, "A fighter is listed twice")]
    [InlineData(new[] { -1 }, new[] { 2 }, Rules0, "A fighter is no character")]
    [InlineData(new[] { 1 }, new[] { 2 }, 64, "Unknown rule bits 64 (this Proving Grounds knows 31)")]
    public void ABadRequestIsRefusedAtOnce(int[] a, int[] b, int rules, string why)
    {
        Assert.Equal(why, PrisonerBoutLogic<int>.CheckRequest(a, b, rules, c => c < 0));
        var r = new Rig();
        r.L.Request(r.H, 7, a, b, rules, "test");
        Assert.Equal(PrisonerBoutPhase.Refused, r.R(7).Phase);
        Assert.Equal(why, r.R(7).Reason);
        Assert.Equal([7], r.L.TakeChanged());
    }

    [Fact]
    public void SeventeenFightersAreTooMany() =>
        Assert.Equal("At most 16 fighters", PrisonerBoutLogic<int>.CheckRequest([.. Enumerable.Range(1, 9)], [.. Enumerable.Range(20, 8)], 0, c => c < 0));

    // ---------- the start ----------

    [Fact]
    public void APrisonerAgainstASquadFighterStartsAsTheArenaWindowStartsOne()
    {
        var r = new Rig();
        r.L.Request(r.H, 1, [1], [12], Rules0, "test");
        Assert.Equal(PrisonerBoutPhase.Queued, r.R(1).Phase);
        r.Step();
        Assert.Equal(["bind", "protocol:RingsideAid", "prepare:1|10", "begin:TeamAvB:1,12:1,2:10"], r.H.Calls);
        var rep = r.R(1);
        Assert.Equal(PrisonerBoutPhase.Starting, rep.Phase);
        Assert.True(rep.Fighters[0].Prisoner);
        Assert.False(rep.Fighters[1].Prisoner);
        Assert.Equal(1, rep.Fighters[0].Side);
        Assert.Equal(2, rep.Fighters[1].Side);
        Assert.Equal(1, r.L.CurrentId);
    }

    [Fact]
    public void TwoPrisonersNeedTwoHandlers_AndAFreeForAllHasNoSides()
    {
        var r = new Rig();
        r.L.Request(r.H, 1, [1, 2, 12], [], Ffa | Death, "test");
        r.Step();
        Assert.Contains("prepare:1,2|10,11", r.H.Calls);
        Assert.Contains("protocol:Bloodsport", r.H.Calls);
        Assert.Contains("begin:LastStanding:1,2,12:0,0,0:10,11", r.H.Calls);
        Assert.All(r.R(1).Fighters, f => Assert.Equal(0, f.Side));
    }

    [Fact]
    public void TooFewHandlersRefusesBeforeAnythingIsTouched()
    {
        var r = new Rig();
        r.H.Squad.Remove(11);
        r.H.Squad.Remove(12);
        r.L.Request(r.H, 1, [1], [2], Rules0, "test");   // two prisoners, one free squad member (10)
        r.Step();
        Assert.Equal(PrisonerBoutPhase.Refused, r.R(1).Phase);
        Assert.StartsWith("Not enough handlers: 2 prisoners", r.R(1).Reason);
        Assert.DoesNotContain(r.H.Calls, c => c.StartsWith("protocol", StringComparison.Ordinal) || c.StartsWith("prepare", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("stranger")]
    [InlineData("far")]
    [InlineData("nocage")]
    [InlineData("out")]
    [InlineData("nosite")]
    public void AFighterTheArenaCannotUseRefusesTheBout(string why)
    {
        var r = new Rig();
        int b = 12;
        switch (why)
        {
            case "stranger": r.H.C[30] = new Fake.Ch { Name = "Hiver" }; b = 30; break;
            case "far": r.H.C[12].Pos = new Vector3(5000, 0, 0); break;
            case "nocage": r.H.NoCage.Add(1); break;
            case "out": r.H.C[12].Out = true; break;
            case "nosite": r.H.Site = false; break;
        }
        r.L.Request(r.H, 1, [1], [b], Rules0, "test");
        r.Step();
        var rep = r.R(1);
        Assert.Equal(PrisonerBoutPhase.Refused, rep.Phase);
        Assert.Equal(why switch
        {
            "stranger" => "Hiver is neither a prisoner in a cage near the Registry nor in your squad",
            "far" => "Hamut is too far from the Registry",
            "nocage" => "Bandit has no cage",
            "out" => "Hamut is unconscious",
            _ => "Build an arena first",
        }, rep.Reason);
        Assert.Equal(ArenaMedicalPolicy.Protocol.RingsideAid, r.H.Protocol);
    }

    [Fact]
    public void AFailedWalkInPutsThePrisonersBackAndTheProtocolTooAndRefuses()
    {
        var r = new Rig();
        r.H.Begin = false;
        r.L.Request(r.H, 1, [1], [12], Death, "test");
        r.Step();
        Assert.Equal(PrisonerBoutPhase.Refused, r.R(1).Phase);
        Assert.Equal("No ring site", r.R(1).Reason);
        Assert.Contains("returnall", r.H.Calls);
        Assert.Equal(ArenaMedicalPolicy.Protocol.RingsideAid, r.H.Protocol);
        Assert.Equal(0, r.L.CurrentId);
    }

    [Fact]
    public void ABusyArenaKeepsTheBoutWaiting_TwoMinutesThenRefused()
    {
        var r = new Rig();
        r.H.Busy = true;
        r.L.Request(r.H, 1, [1], [12], Rules0, "test");
        r.Step(PrisonerBoutLogic<int>.WaitTicks - 1);
        Assert.Equal(PrisonerBoutPhase.Queued, r.R(1).Phase);
        r.Step(1);
        Assert.Equal(PrisonerBoutPhase.Refused, r.R(1).Phase);
        Assert.Equal("The arena stayed busy for 2 minutes (prisoners are being taken back to their cages)", r.R(1).Reason);
    }

    [Fact]
    public void BoutsRunOneAfterAnother()
    {
        var r = new Rig();
        r.Fighting([1], [12], Rules0);
        r.L.Request(r.H, 2, [2], [11], Rules0, "test");
        r.Step();
        Assert.Equal(PrisonerBoutPhase.Queued, r.R(2).Phase);   // the arena runs bout 1
        r.H.C[1].Out = true;
        r.Result(SparPodium.OutcomeKind.TeamBWins, [1, 12]);
        r.H.Busy = true;   // the handler walks the prisoner back
        r.Step();
        Assert.Equal(PrisonerBoutPhase.Over, r.R(1).Phase);
        Assert.Equal(PrisonerBoutPhase.Queued, r.R(2).Phase);
        r.H.Busy = false;
        r.Step();
        Assert.Equal(PrisonerBoutPhase.Starting, r.R(2).Phase);
    }

    // ---------- a plain bout's report ----------

    [Fact]
    public void AKnockOutBoutReportsTheWinnersAndThatEveryoneLived()
    {
        var r = new Rig();
        r.Fighting([1], [12], Rules0);
        r.H.C[1].Out = true;
        r.Result(SparPodium.OutcomeKind.TeamBWins, [1, 12]);
        r.Step();
        var rep = r.R(1);
        Assert.Equal(PrisonerBoutPhase.Over, rep.Phase);
        Assert.Equal("side-b", rep.Outcome);
        Assert.Equal(2, rep.WinningSide);
        Assert.Equal("Over: Team B wiped", rep.Reason);
        var bandit = rep.Fighters[0];
        Assert.False(bandit.Won);
        Assert.True(bandit.Alive);
        Assert.False(bandit.Conscious);
        Assert.True(bandit.KnockedOut);
        Assert.Equal("", bandit.Death);
        Assert.Equal(10f, bandit.DamageDealt);
        Assert.True(rep.Fighters[1].Won);
        Assert.Equal(20f, rep.Fighters[1].DamageDealt);
    }

    [Fact]
    public void ADeathInTheFightIsReportedWithItsKiller_AndExpectedByTheReturn()
    {
        var r = new Rig();
        r.Fighting([1], [12], PrisonerBoutRules.NoFirstAid);
        r.H.C[1].Dead = true;
        r.L.OnDeath(1, 12, "blow");
        Assert.True(r.L.DeathExpected(r.H, 1));
        Assert.False(r.L.DeathExpected(r.H, 12));   // alive
        r.Result(SparPodium.OutcomeKind.TeamBWins, [1, 12]);
        r.Step();
        var bandit = r.R(1).Fighters[0];
        Assert.False(bandit.Alive);
        Assert.Equal(12, bandit.KilledBy);
        Assert.Equal("blow", bandit.Death);
        Assert.False(bandit.Finished);
    }

    [Fact]
    public void AStoppedMatchIsCancelled_WithTheCancellersName()
    {
        var r = new Rig();
        r.Fighting([1], [12], Rules0);
        Assert.True(r.L.Cancel(1, "Sparring Mod"));
        r.Step();
        Assert.Contains("stopmanual", r.H.Calls);
        r.Result(SparPodium.OutcomeKind.Stopped, [1, 12]);
        r.Step();
        Assert.Equal(PrisonerBoutPhase.Cancelled, r.R(1).Phase);
        Assert.Equal("Cancelled by Sparring Mod", r.R(1).Reason);
        Assert.Equal(0, r.R(1).WinningSide);
        Assert.False(r.L.Cancel(1, "again"));
    }

    [Fact]
    public void CancellingAWaitingBoutRefusesIt_AndAWalkingOneCallsTheWalkOff()
    {
        var r = new Rig();
        r.H.Busy = true;
        r.L.Request(r.H, 1, [1], [12], Rules0, "test");
        r.L.Cancel(1, "me");
        r.Step();
        Assert.Equal(PrisonerBoutPhase.Refused, r.R(1).Phase);
        r.H.Busy = false;
        r.L.Request(r.H, 2, [1], [12], Rules0, "test");
        r.Step();
        Assert.Equal(PrisonerBoutPhase.Starting, r.R(2).Phase);
        r.L.Cancel(2, "me");
        r.Step();
        Assert.Equal(PrisonerBoutPhase.Cancelled, r.R(2).Phase);
        Assert.Contains("ingresscancel", r.H.Calls);
    }

    [Fact]
    public void TheWalkInEndingWithoutAFightCancels()
    {
        var r = new Rig();
        r.L.Request(r.H, 1, [1], [12], Rules0, "test");
        r.Step();
        r.H.Ingress = false;
        r.H.IngressText = "Cancelled: a fighter left";
        r.Step();
        Assert.Equal(PrisonerBoutPhase.Cancelled, r.R(1).Phase);
        Assert.Equal("Cancelled: a fighter left", r.R(1).Reason);
    }

    [Fact]
    public void UnratedAndQuietAreAskedOnlyWhileTheirBoutFights()
    {
        var r = new Rig();
        Assert.False(r.L.CurrentMatchUnrated);
        r.Fighting([1], [12], PrisonerBoutRules.Unrated | PrisonerBoutRules.NoResultsWindow);
        Assert.True(r.L.CurrentMatchUnrated);
        Assert.True(r.L.CurrentMatchQuiet);
        Assert.False(r.L.CurrentMatchToTheDeath);
    }

    [Fact]
    public void TheProtocolABoutSetIsPutBackOnceItsPrisonersAreBack_UnlessThePlayerChangedIt()
    {
        var r = new Rig();
        r.Fighting([1], [12], PrisonerBoutRules.NoFirstAid);
        Assert.Equal(ArenaMedicalPolicy.Protocol.Bloodsport, r.H.Protocol);
        r.H.C[1].Out = true;
        r.Result(SparPodium.OutcomeKind.TeamBWins, [1, 12]);
        r.H.Busy = true;
        r.Step();
        Assert.Equal(ArenaMedicalPolicy.Protocol.Bloodsport, r.H.Protocol);   // the prisoner is still walked back
        r.H.Busy = false;
        r.Step();
        Assert.Equal(ArenaMedicalPolicy.Protocol.RingsideAid, r.H.Protocol);
    }

    [Fact]
    public void ALoadedGameRefusesTheWaitingAndCancelsTheStartedAndPutsTheProtocolBack()
    {
        var r = new Rig();
        r.Fighting([1], [12], Death);
        r.L.Request(r.H, 2, [2], [11], Rules0, "test");
        r.L.AbandonWorld(r.H);
        Assert.Equal(PrisonerBoutPhase.Cancelled, r.R(1).Phase);
        Assert.Equal(PrisonerBoutPhase.Refused, r.R(2).Phase);
        Assert.Equal(ArenaMedicalPolicy.Protocol.RingsideAid, r.H.Protocol);
        Assert.Equal(0, r.L.CurrentId);
    }

    // ---------- a fight to the death ----------

    static readonly MatchTeam[] AvB2 = [MatchTeam.TeamA, MatchTeam.TeamB];

    [Fact]
    public void ADecidedFightToTheDeathIsHeldWhileTheWinnerFinishesTheLoser()
    {
        var r = new Rig();
        r.Fighting([1], [12], Death);
        Assert.True(r.L.CurrentMatchToTheDeath);
        r.H.C[1].Out = true;
        Assert.True(r.L.HoldMatchEnd(r.H, MatchEndKind.TeamWipeA, [1, 12], r.Snapshot([1, 12], AvB2), 2));
        Assert.Equal(PrisonerBoutPhase.Finishing, r.R(1).Phase);
        // Hamut (12) stands 140 away: walks first
        r.H.C[12].Pos = new Vector3(240, 0, 0);
        r.Step();
        Assert.Contains("move:12", r.H.Calls);
        // arrives at the body, then one clip (1 s = 30 ticks): the blow lands at 0.55 of it
        r.H.C[12].Pos = new Vector3(120, 0, 0);
        r.H.C[12].Walking = false;
        r.H.Blow = (e, v) => false;
        r.Step();
        Assert.Contains("stand:12", r.H.Calls);
        Assert.Contains("clip:12:on", r.H.Calls);
        Assert.DoesNotContain("clip:12:off", r.H.Calls);
        for (int i = 0; i < 16; i++) r.Step();
        Assert.DoesNotContain("blow:12>1#1", r.H.Calls);   // 16/30 of the clip: not yet
        r.Step();
        Assert.Contains("blow:12>1#1", r.H.Calls);
        Assert.False(r.H.C[1].Dead);
        r.H.Blow = (e, v) => true;
        for (int i = 0; i < 31; i++) r.Step();
        Assert.Contains("blow:12>1#2", r.H.Calls);
        Assert.True(r.H.C[1].Dead);
        r.L.OnDeath(1, 12, "finished");
        Assert.Contains("clip:12:off", r.H.Calls);
        // KOWatcher asks again: every loser dead, so the match may stop
        Assert.False(r.L.HoldMatchEnd(r.H, MatchEndKind.TeamWipeA, [1, 12], r.Snapshot([1, 12], AvB2), 2));
        r.Result(SparPodium.OutcomeKind.TeamBWins, [1, 12]);
        Assert.True(r.L.SurvivorsGetAid);
        r.Step();
        var rep = r.R(1);
        Assert.Equal(PrisonerBoutPhase.Over, rep.Phase);
        var bandit = rep.Fighters[0];
        Assert.False(bandit.Alive);
        Assert.True(bandit.Finished);
        Assert.Equal("finished", bandit.Death);
        Assert.Equal(12, bandit.KilledBy);
        Assert.True(rep.Fighters[1].Alive);
        Assert.True(rep.Fighters[1].Won);
    }

    [Fact]
    public void ALoserWhoGetsUpBeforeTheLastBlowFightsOn()
    {
        var r = new Rig();
        r.Fighting([1], [12], Death);
        r.H.C[1].Out = true;
        r.L.HoldMatchEnd(r.H, MatchEndKind.TeamWipeA, [1, 12], r.Snapshot([1, 12], AvB2), 2);
        r.Step();
        r.H.C[1].Out = false;
        r.Step();
        Assert.Equal(PrisonerBoutPhase.Fighting, r.R(1).Phase);
        Assert.Contains(r.H.Lines, l => l.Contains("got up before the last blow"));
    }

    [Fact]
    public void ALoserStillAliveAfterThirtySecondsIsKilledOutright()
    {
        var r = new Rig();
        r.Fighting([1], [12], Death);
        r.H.C[1].Out = true;
        r.L.HoldMatchEnd(r.H, MatchEndKind.TeamWipeA, [1, 12], r.Snapshot([1, 12], AvB2), 2);
        r.H.C[12].Pos = new Vector3(5000, 0, 0);   // never gets there
        r.H.C[12].Walking = true;
        r.Step(PrisonerBoutLogic<int>.FinishTimeoutTicks);
        Assert.Contains("kill:1<12", r.H.Calls);
        r.Result(SparPodium.OutcomeKind.TeamBWins, [1, 12]);
        r.Step();
        Assert.Equal("finished", r.R(1).Fighters[0].Death);
        Assert.True(r.R(1).Fighters[0].Finished);
    }

    [Fact]
    public void ADrawIsNeverHeld_AndAPlainBoutNeither()
    {
        var r = new Rig();
        r.Fighting([1], [12], Death);
        Assert.False(r.L.HoldMatchEnd(r.H, MatchEndKind.Draw, [1, 12], r.Snapshot([1, 12], AvB2), 2));
        var plain = new Rig();
        plain.Fighting([1], [12], Rules0);
        plain.H.C[1].Out = true;
        Assert.False(plain.L.HoldMatchEnd(plain.H, MatchEndKind.TeamWipeA, [1, 12], plain.Snapshot([1, 12], AvB2), 2));
    }

    [Fact]
    public void InAFreeForAllTheLastStandingFinishesTheRest_AnEliminatedLoserWhoGotUpIncluded()
    {
        var r = new Rig();
        r.Fighting([1, 2, 12], [], Ffa | Death);
        r.H.C[1].Out = true;
        r.H.C[2].Out = true;
        var snap = r.Snapshot([1, 2, 12], [MatchTeam.None, MatchTeam.None, MatchTeam.None]);
        Assert.True(r.L.HoldMatchEnd(r.H, MatchEndKind.LastStanding, [1, 2, 12], snap, 3));
        r.H.C[2].Out = false;   // got up, but stays out of the match (KO elimination)
        r.H.C[12].Pos = new Vector3(110, 0, 0);
        r.H.Blow = (e, v) => true;
        for (int i = 0; i < 40; i++) r.Step();
        Assert.Equal(PrisonerBoutPhase.Finishing, r.R(1).Phase);
        Assert.True(r.H.C[1].Dead);   // the nearest first
        for (int i = 0; i < 60; i++) r.Step();
        Assert.True(r.H.C[2].Dead);
    }

    // ---------- the session and KOWatcher hooks ----------

    sealed class SessionRig
    {
        public readonly SparFakeHost H = new();
        public readonly SparSessionLogic<int> S = new(-1);
        public readonly KOWatcherLogic<int> W = new();
        public SessionRig()
        {
            H.Add(0, "Ann");
            H.Add(1, "Bob", x: 100);
            S.StartMatch(H, MatchMode.TeamAvB, [0, 1], [MatchTeam.TeamA, MatchTeam.TeamB], 2);
            Scan();
            H.Calls.Clear();
        }
        public void Scan() { H.Now += 100; W.Tick(H, S, H.Now); }
    }

    [Fact]
    public void KOWatcherHoldsTheStopWhileAsked_ThenStopsAsAlways()
    {
        var r = new SessionRig();
        bool hold = true;
        r.H.Hold = _ => hold;
        r.H.C[1].Unconscious = true;
        r.Scan();
        Assert.True(r.S.IsActive);
        Assert.Contains("holdend:team_wipe_b", r.H.Calls);
        hold = false;
        r.Scan();
        Assert.False(r.S.IsActive);
        Assert.Equal("Over: Team B wiped", r.S.GetStatus());
    }

    [Fact]
    public void AFightToTheDeathEndsOnlyOnAWholeSideDown_WhateverTheDownedSetting()
    {
        using var tuning = BalanceTuning.UseForTest(new BalanceTuning.Values { DownedPercent = 50 });
        var r = new SessionRig();
        r.H.MatchToTheDeath = true;
        r.H.Add(2, "Cat", x: 200);
        r.H.Add(3, "Dan", x: 300);
        r.S.Stop(r.H, SparStopReason.Manual, -1);
        r.S.StartMatch(r.H, MatchMode.TeamAvB, [0, 1, 2, 3], [MatchTeam.TeamA, MatchTeam.TeamA, MatchTeam.TeamB, MatchTeam.TeamB], 4);
        r.Scan();
        r.H.C[2].Unconscious = true;   // half of B down: 50 % would end it
        r.Scan();
        Assert.True(r.S.IsActive);
        r.H.C[3].Unconscious = true;
        r.Scan();
        Assert.False(r.S.IsActive);
    }

    [Fact]
    public void AnUnratedQuietMatchSkipsTheLeaderboardAndTheResultsWindow()
    {
        var r = new SessionRig();
        r.H.MatchUnrated = true;
        r.H.MatchQuiet = true;
        r.H.C[1].Unconscious = true;
        r.Scan();
        Assert.False(r.S.IsActive);
        Assert.DoesNotContain(r.H.Calls, c => c.StartsWith("apply:", StringComparison.Ordinal) || c.StartsWith("resultsshow", StringComparison.Ordinal));
        Assert.Contains("townresult", r.H.Calls);
    }
}
