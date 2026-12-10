// Port only (API version 2, 2026-12-01): what ProvingGroundsApi.GetPrisonerBout answers, and the board the arena publishes it on. Each report is
// immutable: the arena publishes a new one at every change of the bout (src/Game/PrisonerBouts.cs, the sim thread) and readers on any thread
// get the newest. docs/api.md "Version 2".
using Meitou.Simulation;
using ProvingGrounds.Core;
using ProvingGrounds.Core.Glue;

namespace ProvingGrounds;

/// <summary>One fighter of a bout another mod started (immutable). While the bout runs the numbers are as of the report; once it is finished
/// they are final.</summary>
public sealed class PrisonerBoutFighter
{
    /// <summary>The character.</summary>
    public CharacterId Id { get; }
    /// <summary>Its name as the game showed it ("" before the arena first read it).</summary>
    public string Name { get; }
    /// <summary>1 = the first list (side A), 2 = the second (side B); 0 in a free-for-all.</summary>
    public int Side { get; }
    /// <summary>A prisoner taken from its cage for the bout (false: a member of the player's squad).</summary>
    public bool Prisoner { get; }
    /// <summary>On the winning side, or the last one standing.</summary>
    public bool Won { get; }
    /// <summary>Alive (when the bout ended, once it is finished).</summary>
    public bool Alive { get; }
    /// <summary>Awake and alive (when the bout ended, once it is finished).</summary>
    public bool Conscious { get; }
    /// <summary>Knocked out during the bout (it may have got up since).</summary>
    public bool KnockedOut { get; }
    /// <summary>Finished by a winner in a fight to the death.</summary>
    public bool Finished { get; }
    /// <summary>Who killed it (<see cref="CharacterId.None"/>: alive, or no one named, e.g. it bled out).</summary>
    public CharacterId KilledBy { get; }
    /// <summary>How it died: "" alive, "finished" (by a winner after the fight), "blow" (in the fight), "bled-out", "other".</summary>
    public string Death { get; }
    /// <summary>Damage it dealt in the bout (0 until the result).</summary>
    public float DamageDealt { get; }
    /// <summary>Damage it took in the bout (0 until the result).</summary>
    public float DamageTaken { get; }
    /// <summary>Hits it landed (0 until the result).</summary>
    public int HitsLanded { get; }
    /// <summary>Its rating change (0 for an unrated bout or a prisoner the leaderboard does not rate).</summary>
    public float RatingDelta { get; }
    /// <summary>Arena Marks it earned (0 for an unrated bout).</summary>
    public int MarksEarned { get; }

    internal PrisonerBoutFighter(BoutFighterReport<CharacterId> f)
    {
        Id = f.Id; Name = f.Name; Side = f.Side; Prisoner = f.Prisoner; Won = f.Won; Alive = f.Alive; Conscious = f.Conscious;
        KnockedOut = f.KnockedOut; Finished = f.Finished; KilledBy = f.KilledBy; Death = f.Death; DamageDealt = f.DamageDealt;
        DamageTaken = f.DamageTaken; HitsLanded = f.HitsLanded; RatingDelta = f.RatingDelta; MarksEarned = f.MarksEarned;
    }

    internal PrisonerBoutFighter(CharacterId id, int side)   // a request the arena has not read yet: nobody known dead
    {
        Id = id; Name = ""; Side = side; Alive = true; Conscious = true; KilledBy = CharacterId.None; Death = "";
    }
}

/// <summary>A bout another mod started (immutable; ask <see cref="ProvingGroundsApi.GetPrisonerBout"/> again for the newest).</summary>
public sealed class PrisonerBout
{
    /// <summary>The number <see cref="ProvingGroundsApi.StartPrisonerBout"/> returned.</summary>
    public int Id { get; }
    /// <summary>The requester the mod gave.</summary>
    public string Requester { get; }
    /// <summary>The rules (<see cref="ProvingGroundsApi.BoutToTheDeath"/> and the others added together).</summary>
    public int Rules { get; }
    /// <summary>The beaten side dies (<see cref="ProvingGroundsApi.BoutToTheDeath"/>).</summary>
    public bool ToTheDeath => (Rules & PrisonerBoutRules.ToTheDeath) != 0;
    /// <summary>"queued" (waiting for the arena), "starting" (prisoners released, walking to the ring, the countdown), "fighting",
    /// "finishing" (a fight to the death is decided and the winners finish the losers), then one of the finished states: "over" (decided),
    /// "refused" (never started), "cancelled" (started, but ended without a decision).</summary>
    public string State { get; }
    /// <summary>The state is "over", "refused" or "cancelled": the report will not change again.</summary>
    public bool Finished => State is "over" or "refused" or "cancelled";
    /// <summary>Why it was refused or cancelled, or the arena's result line ("Over: Team B wiped").</summary>
    public string Reason { get; }
    /// <summary>"side-a", "side-b", "last-standing", "draw"; "stopped" for a cancelled bout that had begun fighting; "" before a result.</summary>
    public string Outcome { get; }
    /// <summary>1 = side A won, 2 = side B won, 0 = none (a draw, a free-for-all, not decided).</summary>
    public int WinningSide { get; }
    /// <summary>The winner of a free-for-all (<see cref="CharacterId.None"/> otherwise).</summary>
    public CharacterId LastStanding { get; }
    /// <summary>The first list as asked.</summary>
    public CharacterId[] SideA { get; }
    /// <summary>The second list as asked (empty for a free-for-all).</summary>
    public CharacterId[] SideB { get; }
    /// <summary>Every fighter, side A first.</summary>
    public PrisonerBoutFighter[] Fighters { get; }
    /// <summary>The winners (empty until the bout is over, and for a draw).</summary>
    public CharacterId[] Winners { get; }
    /// <summary>The beaten (empty until the bout is over with a winner).</summary>
    public CharacterId[] Losers { get; }
    /// <summary>The fighters alive (when the bout ended, once it is finished).</summary>
    public CharacterId[] Survivors { get; }
    /// <summary>The fighters dead.</summary>
    public CharacterId[] Dead { get; }
    /// <summary>The game tick (1/30 s) the request was taken.</summary>
    public long QueuedTick { get; }
    /// <summary>The game tick the fight began (-1: not yet, or never).</summary>
    public long StartedTick { get; }
    /// <summary>The game tick it finished (-1: not yet).</summary>
    public long EndedTick { get; }

    PrisonerBout(int id, string requester, int rules, string state, string reason, string outcome, int winningSide, CharacterId lastStanding,
        CharacterId[] sideA, CharacterId[] sideB, PrisonerBoutFighter[] fighters, long queued, long started, long ended)
    {
        Id = id; Requester = requester; Rules = rules; State = state; Reason = reason; Outcome = outcome; WinningSide = winningSide;
        LastStanding = lastStanding; SideA = sideA; SideB = sideB; Fighters = fighters; QueuedTick = queued; StartedTick = started; EndedTick = ended;
        bool decided = state == "over" && outcome is "side-a" or "side-b" or "last-standing";
        Winners = decided ? fighters.Where(f => f.Won).Select(f => f.Id).ToArray() : [];
        Losers = decided ? fighters.Where(f => !f.Won).Select(f => f.Id).ToArray() : [];
        Survivors = fighters.Where(f => f.Alive).Select(f => f.Id).ToArray();
        Dead = state is "queued" or "refused" ? [] : fighters.Where(f => !f.Alive).Select(f => f.Id).ToArray();
    }

    internal static PrisonerBout From(BoutReport<CharacterId> r) => new(r.Id, r.Requester, r.Rules,
        PrisonerBoutLogic<CharacterId>.StateWord(r.Phase), r.Reason, r.Outcome, r.WinningSide, r.LastStanding, [.. r.SideA], [.. r.SideB],
        [.. r.Fighters.Select(f => new PrisonerBoutFighter(f))], r.QueuedTick, r.StartedTick, r.EndedTick);

    /// <summary>TEST ONLY: the report as one JSON object (the PG-BOUT lines while the test verbs are armed, and <c>pg bout status</c>).</summary>
    internal string Json()
    {
        static string Ids(IEnumerable<CharacterId> ids) => "[" + string.Join(",", ids.Select(c => PGLog.Quote(Engine.CharacterIdText.Format(c)))) + "]";
        static string N(float v) => v.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
        static string B(bool v) => v ? "true" : "false";
        var sb = new System.Text.StringBuilder();
        sb.Append("{\"id\":").Append(Id).Append(",\"requester\":").Append(PGLog.Quote(Requester)).Append(",\"rules\":").Append(Rules)
          .Append(",\"state\":").Append(PGLog.Quote(State)).Append(",\"reason\":").Append(PGLog.Quote(Reason))
          .Append(",\"outcome\":").Append(PGLog.Quote(Outcome)).Append(",\"winningSide\":").Append(WinningSide)
          .Append(",\"lastStanding\":").Append(PGLog.Quote(Engine.CharacterIdText.Format(LastStanding)))
          .Append(",\"winners\":").Append(Ids(Winners)).Append(",\"losers\":").Append(Ids(Losers))
          .Append(",\"survivors\":").Append(Ids(Survivors)).Append(",\"dead\":").Append(Ids(Dead))
          .Append(",\"ticks\":[").Append(QueuedTick).Append(',').Append(StartedTick).Append(',').Append(EndedTick).Append("],\"fighters\":[");
        for (int i = 0; i < Fighters.Length; i++)
        {
            var f = Fighters[i];
            if (i > 0) sb.Append(',');
            sb.Append("{\"id\":").Append(PGLog.Quote(Engine.CharacterIdText.Format(f.Id))).Append(",\"name\":").Append(PGLog.Quote(f.Name))
              .Append(",\"side\":").Append(f.Side).Append(",\"prisoner\":").Append(B(f.Prisoner)).Append(",\"won\":").Append(B(f.Won))
              .Append(",\"alive\":").Append(B(f.Alive)).Append(",\"conscious\":").Append(B(f.Conscious)).Append(",\"ko\":").Append(B(f.KnockedOut))
              .Append(",\"finished\":").Append(B(f.Finished)).Append(",\"killedBy\":").Append(PGLog.Quote(Engine.CharacterIdText.Format(f.KilledBy)))
              .Append(",\"death\":").Append(PGLog.Quote(f.Death)).Append(",\"dealt\":").Append(N(f.DamageDealt)).Append(",\"taken\":").Append(N(f.DamageTaken))
              .Append(",\"hits\":").Append(f.HitsLanded).Append(",\"rating\":").Append(N(f.RatingDelta)).Append(",\"marks\":").Append(f.MarksEarned).Append('}');
        }
        return sb.Append("]}").ToString();
    }

    /// <summary>A request taken but not yet seen by the arena (or refused before any game runs).</summary>
    internal static PrisonerBout Taken(int id, CharacterId[] sideA, CharacterId[] sideB, int rules, string requester, string state, string reason)
    {
        bool ffa = (rules & PrisonerBoutRules.FreeForAll) != 0;
        var fighters = sideA.Select(c => new PrisonerBoutFighter(c, ffa ? 0 : 1)).Concat(sideB.Select(c => new PrisonerBoutFighter(c, 2))).ToArray();
        return new(id, requester, rules, state, reason, "", 0, CharacterId.None, [.. sideA], [.. sideB], fighters, -1, -1, -1);
    }
}

/// <summary>The newest report of each bout, readable from any thread; the arena's sim thread publishes and tells the listeners.</summary>
static class PrisonerBoutBoard
{
    const int MaxKept = 64;
    static int nextId;
    static readonly object gate = new();
    static readonly Dictionary<int, PrisonerBout> reports = [];
    static readonly List<int> order = [];

    internal static event Action<int>? Changed;

    internal static int NextId() => Interlocked.Increment(ref nextId);

    internal static PrisonerBout? Get(int id)
    {
        lock (gate) return reports.TryGetValue(id, out var b) ? b : null;
    }

    /// <summary>Stores the report (the oldest finished ones beyond 64 forgotten), then tells every listener; one that throws is logged and the
    /// others still hear. <paramref name="tell"/> false: stored only.</summary>
    internal static void Publish(PrisonerBout report, bool tell = true)
    {
        lock (gate)
        {
            if (!reports.ContainsKey(report.Id)) order.Add(report.Id);
            reports[report.Id] = report;
            for (int i = 0; order.Count > MaxKept && i < order.Count;)
            {
                if (reports.TryGetValue(order[i], out var old) && old.Finished && old.Id != report.Id) { reports.Remove(order[i]); order.RemoveAt(i); }
                else i++;
            }
        }
        if (Spikes.SpikePatches.Armed) ProvingGroundsMod.Ctx?.Log("PG-BOUT " + report.Json());   // TEST ONLY: one line per change
        if (!tell || Changed is not { } changed) return;
        foreach (Action<int> listener in changed.GetInvocationList())
        {
            try { listener(report.Id); }
            catch (Exception e)
            {
                ProvingGroundsMod.Ctx?.Log($"bout {report.Id}: a PrisonerBoutChanged listener threw ({e.GetType().Name}: {e.Message})");
            }
        }
    }
}
