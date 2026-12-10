// Port only (API version 2, 2026-12-01): the bouts other code mods start through ProvingGroundsApi.StartPrisonerBout. The rules are
// Core/Glue/PrisonerBoutLogic.cs; this file binds them to one world (sim thread, serial steps) and publishes each change for the API
// (src/Api/PrisonerBout.cs: PrisonerBoutBoard), whose readers may be on any thread.
//
// What each IPrisonerBoutHost member is:
//   the arena now ............ SparSession.IsActive / participants / GetStatus, ArenaIngress.IsPending / GetStatus, PrisonerUtil.IsReturning /
//                              HasPendingCageLocks, TownArena.IsBusy, the save safety's SaveInFlight
//   the set-up ............... the Arena window host's own calls (src/Game/PgArenaUIHost.cs): the Registry search of pg ingress
//                              (ArenaIdentity.Near + ArenaIdentityLogic.FindNearestMatching, IsRegistryFinished), PrisonerUtil, ArenaIngress,
//                              ArenaMedical, SquadUtil's squad walk
//   finishing the losers ..... a MoveOrder after SetMoveStance (PgEngine.MoveTo; FightStarter puts the pre-match orders back at the
//                              disengage), PgEngine.MoveDestination (walking), TaskStart.Stand, PgEngine.Face, CharacterCold.ActionClip =
//                              CaptiveSystem.ChopClip (the captive execution's clip; it plays while the task is idle), CaptiveSystem.ChopSeconds,
//                              CombatSystem.Execute (one execution blow: no reach, block or dodge test, through armour; its death is reported
//                              as DeathSite.Execution), and as the last resort MedicalState.Kill as Meitou's DebugKill does it, then
//                              Deaths.Report(victim, executioner, DeathSite.Execution)
using System.Collections.Concurrent;
using System.Numerics;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Kidnap;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using ProvingGrounds.Core;
using ProvingGrounds.Core.Glue;
using ProvingGrounds.Engine;

namespace ProvingGrounds.Game;

/// <summary>The bouts other mods start, in one world. Owned by ProvingGroundsSystem; its frame loop runs <see cref="Tick"/> right after
/// KOWatcher's.</summary>
sealed class PrisonerBouts
{
    internal sealed record Services(
        Func<SparSession> Spar,
        ArenaIngress Ingress,
        PrisonerUtil Prisoners,
        Town.TownArena Town,
        Func<ArenaMedical> Medical,
        PopulationData Data,
        Func<bool> SaveInFlight,
        Action<string>? OwnLog);

    readonly Services s;
    readonly PrisonerBoutLogic<CharacterId> logic = new();
    readonly Host host;
    readonly ConcurrentQueue<(int Id, CharacterId[] A, CharacterId[] B, int Rules, string Requester)> requests = new();
    readonly ConcurrentQueue<(int Id, string By)> cancels = new();
    World? world;
    // ArenaPrisoners: refreshed every 5 s of game time while asked within the last minute (real time)
    volatile CharacterId[] prisoners = [];
    long wantedUntilMs;
    long prisonersTick = -1;   // -1: never read
    readonly List<CharacterId> scratch = [];
    public const long PrisonersEveryTicks = 150;

    internal PrisonerBouts(Services services)
    {
        s = services;
        host = new Host(this);
    }

    /// <summary>The F10 / pg bout line: the running bout and the queue (sim thread).</summary>
    internal string Phase => logic.CurrentId == 0 && logic.QueuedCount == 0 ? "idle"
        : $"bout {(logic.CurrentId == 0 ? "-" : logic.CurrentId.ToString(System.Globalization.CultureInfo.InvariantCulture))}, {logic.QueuedCount} queued";

    // ---------- from the API (any thread) ----------

    /// <summary>A request the API checked and numbered; the next tick takes it.</summary>
    internal void Enqueue(int id, CharacterId[] sideA, CharacterId[] sideB, int rules, string requester) =>
        requests.Enqueue((id, sideA, sideB, rules, requester));

    /// <summary>A cancel the API passed on; the next tick takes it.</summary>
    internal void EnqueueCancel(int id, string by) => cancels.Enqueue((id, by));

    /// <summary>ArenaPrisoners: the last list read (any thread); asking keeps it read for another minute.</summary>
    internal CharacterId[] Prisoners()
    {
        Interlocked.Exchange(ref wantedUntilMs, Environment.TickCount64 + 60_000);
        return prisoners;
    }

    // ---------- the frame loop (sim thread, serial) ----------

    internal void Tick(World w)
    {
        var h = host.Bind(w);
        while (requests.TryDequeue(out var r)) logic.Request(h, r.Id, r.A, r.B, r.Rules, r.Requester);
        while (cancels.TryDequeue(out var c)) logic.Cancel(c.Id, c.By);
        logic.Tick(h);
        Publish(h);
        if (Environment.TickCount64 < Interlocked.Read(ref wantedUntilMs)
            && (prisonersTick < 0 || w.Tick < prisonersTick || w.Tick - prisonersTick >= PrisonersEveryTicks))
            ReadPrisoners(h, w);
    }

    void ReadPrisoners(Host h, World w)
    {
        prisonersTick = w.Tick;
        ArenaBuilding? registry = h.BoundRegistry();
        if (registry is null)
        {
            scratch.Clear();
            h.CollectPlayerSquad(scratch);
            foreach (var c in scratch)
                if (h.Position(c) is { } at && h.FindRegistryNear(at) is { } found) { registry = found; break; }
        }
        scratch.Clear();
        if (registry is { } reg) h.CollectNearbyCagePrisoners(reg, scratch);
        prisoners = [.. scratch];
    }

    /// <summary>The world was replaced or left: every bout not over ends (a waiting one refused, a started one cancelled; published and told at
    /// once) and an own medical protocol put back. Called after the old match was abandoned (ArenaMedical refuses a change while a match runs).</summary>
    internal void AbandonWorld(World old)
    {
        var h = host.Bind(old);
        while (requests.TryDequeue(out var r)) logic.Request(h, r.Id, r.A, r.B, r.Rules, r.Requester);   // numbered: each gets its report
        logic.AbandonWorld(h);
        Publish(h);
    }

    void Publish(Host h)
    {
        foreach (int id in logic.TakeChanged())
            if (logic.Report(h, id) is { } report) PrisonerBoutBoard.Publish(PrisonerBout.From(report));
    }

    // ---------- from the system ----------

    /// <summary>A death the engine reported (ICharacterDeathObserver; must never throw, changes nothing in the world).</summary>
    internal void OnDeath(in CharacterDeath death)
    {
        string how = death.Site == DeathSite.Execution ? "finished"
            : death.Site is DeathSite.Melee or DeathSite.Bolt ? "blow"
            : death.Cause == DeathCause.BloodLoss ? "bled-out"
            : "other";
        logic.OnDeath(death.Victim, death.Killer, how);
    }

    /// <summary>The match result (SparSession's result block, the session still listing its fighters).</summary>
    internal void OnMatchResult(World w, SparPodium.Snapshot snapshot) =>
        logic.OnMatchResult(host.Bind(w), snapshot, i => s.Spar().GetParticipant(i) ?? CharacterId.None);

    internal bool MatchToTheDeath => logic.CurrentMatchToTheDeath;
    internal bool MatchUnrated => logic.CurrentMatchUnrated;
    internal bool MatchQuiet => logic.CurrentMatchQuiet;

    internal bool HoldMatchEnd(World w, MatchRules.MatchEndKind end, CharacterId[] fighters, MatchRules.MatchParticipant[] snapshot, int count) =>
        logic.HoldMatchEnd(host.Bind(w), end, fighters, snapshot, count);

    internal bool DeathExpected(World w, CharacterId c) => logic.DeathExpected(host.Bind(w), c);

    /// <summary>Death-bout survivors are patched up on the way back: asked by PrisonerUtil once the match stopped.</summary>
    internal bool SurvivorsGetAid(World w) => !s.Spar().IsActive(w) && logic.SurvivorsGetAid;

    // ---------- the host ----------

    sealed class Host(PrisonerBouts owner) : IPrisonerBoutHost<CharacterId>
    {
        World? w;
        long fightersTick = -1;
        readonly List<CharacterId> fighters = [];
        CaptiveSystem? captive;
        World? captiveWorld;
        readonly List<MedicalEvent> deaths = [];

        internal Host Bind(World world) { w = world; owner.world = world; return this; }
        World W => w ?? throw new InvalidOperationException("PrisonerBouts host used before Bind");
        Services S => owner.s;

        public CharacterId None => CharacterId.None;
        public bool IsNone(CharacterId c) => c.IsNone;
        public bool Exists(CharacterId c) => !c.IsNone && PgEngine.Exists(W, c);
        public bool IsDead(CharacterId c) => PgEngine.IsDead(W, c);
        public bool IsUnconscious(CharacterId c) => PgEngine.IsUnconscious(W, c);
        public string Name(CharacterId c) => PgEngine.Name(W, c) ?? "";
        public Vector3? Position(CharacterId c) => PgEngine.Position(W, c);
        public long Tick => W.Tick;

        public bool SparActive => S.Spar().IsActive(W);
        public IReadOnlyList<CharacterId> SparFighters
        {
            get
            {
                if (fightersTick == W.Tick) return fighters;
                fightersTick = W.Tick;
                fighters.Clear();
                var spar = S.Spar();
                if (!spar.IsActive(W)) return fighters;
                int n = spar.GetParticipantCount();
                for (int i = 0; i < n; i++)
                    if (spar.GetParticipant(i) is { } c) fighters.Add(c);
                return fighters;
            }
        }
        public string SparStatus => S.Spar().GetStatus();
        public bool IngressPending => S.Ingress.IsPending(W);
        public string IngressStatus => S.Ingress.GetStatus();
        public bool PrisonersBusy => S.Prisoners.IsReturning(W) || S.Prisoners.HasPendingCageLocks(W);
        public bool TownBusy => S.Town.IsBusy(W);
        public bool SaveInFlight => S.SaveInFlight();

        public ArenaBuilding? FindRegistryNear(Vector3 at)
        {
            var hits = ArenaIdentityLogic.SphereHits(ArenaIdentity.Near(W, S.Data, at, ArenaIdentityLogic.SiteSearchRadius), at);
            return ArenaIdentityLogic.FindNearestMatching(at, hits, ArenaIdentityLogic.IsRegistryFinished, out _);
        }
        public ArenaBuilding? BoundRegistry() => S.Ingress.GetBoundRegistry(W);
        public void BindRegistry(ArenaBuilding registry) => S.Ingress.BindRegistry(registry);
        public void CollectNearbyCagePrisoners(ArenaBuilding registry, List<CharacterId> into) => S.Prisoners.CollectNearbyCagePrisoners(W, registry, into);
        public bool HasCage(CharacterId c) => S.Prisoners.HasCageFor(W, c);
        public void CollectPlayerSquad(List<CharacterId> into)
        {
            foreach (var squad in PgEngine.PlayerSquads(W))
                foreach (var m in squad.Members)
                    if (PgEngine.Exists(W, m) && !PgEngine.IsDead(W, m)) into.Add(m);
        }
        public bool HasLocationSite() => S.Ingress.HasLocationSite(W);
        public string MissingLocationMessage() => S.Ingress.GetMissingLocationMessage();
        public ArenaMedicalPolicy.Protocol GetProtocol() => ArenaMedical.GetProtocol();
        public void SetProtocol(ArenaMedicalPolicy.Protocol protocol) => S.Medical().SetProtocol(W, protocol);
        public bool PrepareMatch(IReadOnlyList<CharacterId> prisoners, IReadOnlyList<CharacterId> handlers, out string status) =>
            S.Prisoners.PrepareMatch(W, prisoners, handlers, out status);
        public bool MatchIncludesPrisoner() => S.Prisoners.MatchIncludesPrisoner(W);
        public IReadOnlyList<CharacterId> MatchHandlers() => S.Prisoners.GetMatchHandlers(W);
        public string ReturnAllToCages() { S.Prisoners.ReturnAllToCages(W, out string status); return status; }
        public void ClearMatchState() => S.Prisoners.ClearMatchState(W);
        public bool IngressBegin(MatchRules.MatchMode mode, CharacterId[] all, MatchRules.MatchTeam[] teams, CharacterId[] escorts) =>
            S.Ingress.Begin(W, mode, all, teams, all.Length, escorts.Length == 0 ? null : escorts, escorts.Length);
        public void IngressCancel() => S.Ingress.Cancel(W);
        public void SparStopManual() => S.Spar().Stop(W, SparStopReason.Manual);

        public void MoveTo(CharacterId c, Vector3 to)
        {
            PgEngine.SetMoveStance(W, c);   // Hold / Passive ignore a walk (ArenaIngress's IssueMove); the disengage puts the match's orders back
            PgEngine.MoveTo(W, c, to);
        }
        public bool IsWalking(CharacterId c) => PgEngine.MoveDestination(W, c) is not null;
        public void StandStill(CharacterId c)
        {
            if (W.Characters.TryResolveNext(c, out int slot)) TaskStart.Stand(W.Characters, slot);
        }
        public void Face(CharacterId c, Vector3 at) => PgEngine.Face(W, c, at);
        public void SetFinishClip(CharacterId c, bool on)
        {
            if (!W.Characters.TryResolveNext(c, out int slot) || W.Characters.Cold(slot) is not { } cold) return;
            if (on) cold.ActionClip = CaptiveSystem.ChopClip;
            else if (cold.ActionClip == CaptiveSystem.ChopClip) cold.ActionClip = null;
        }
        public float FinishClipSeconds => Captive()?.ChopSeconds ?? 1.5f;
        public bool ExecuteBlow(CharacterId executioner, CharacterId victim, int blow)
        {
            var table = W.Characters;
            if (PgEngine.FindCombat(W) is not { } combat || !table.TryResolveNext(executioner, out int a) || !table.TryResolveNext(victim, out int d))
                return false;
            bool died = combat.Execute(W, a, d, blow);
            if (table.Cold(d)?.Medical is { Incapacitated: true }) TaskStart.Stand(table, d);   // as the captive execution does after each blow
            return died;
        }
        public void Kill(CharacterId victim, CharacterId executioner)
        {
            var table = W.Characters;
            if (!table.TryResolveNext(victim, out int slot) || table.Cold(slot)?.Medical is not { Dead: false } medical) return;
            deaths.Clear();
            medical.Kill(deaths);   // Meitou's DebugKill (DebugCommands.Kill)
            if (deaths.Count > 0) { MovementSystem.Stop(table, slot); table.Next[slot].Velocity = Vector3.Zero; }
            Deaths.Report(W, victim, executioner, DeathSite.Execution);
        }

        public void Log(string line) => S.OwnLog?.Invoke(line);

        CaptiveSystem? Captive()
        {
            if (!ReferenceEquals(captiveWorld, W))
            {
                captiveWorld = W;
                captive = null;
                foreach (var system in W.Systems)
                    if (system is CaptiveSystem c) { captive = c; break; }
            }
            return captive;
        }
    }
}
