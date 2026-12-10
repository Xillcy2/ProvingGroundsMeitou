# Proving Grounds for Meitou: API for other Meitou mods

Proving Grounds for Meitou (from 0.2.0) has a small public class other code mods can call, so mods can work together without depending
on each other. Find it by reflection (or declare it as an optional dependency, below); if the mod isn't installed you get null and carry on.

```csharp
using System.Reflection;
using Meitou.Simulation;

static readonly Type? Pg = AppDomain.CurrentDomain.GetAssemblies()
    .FirstOrDefault(a => a.GetName().Name == "ProvingGroundsMeitou")
    ?.GetType("ProvingGrounds.ProvingGroundsApi");

static readonly Func<CharacterId, bool>? InBout =
    Pg?.GetMethod("InBout", [typeof(CharacterId)])?.CreateDelegate<Func<CharacterId, bool>>();
static readonly Func<string, bool>? IsTownFighter =
    Pg?.GetMethod("IsTownFighter", [typeof(string)])?.CreateDelegate<Func<string, bool>>();

// a blow between two characters that are both in a bout is sport, not an assault
bool sport = InBout?.Invoke(striker) == true && InBout(victim);
// one of Scratch's arena fighters: don't make it a rival or rename it (the leaderboard shows it by name)
bool leaveAlone = IsTownFighter?.Invoke(name) == true;
```

Mods load in any order, so look the type up on first use (in a tick), not in your mod's `Initialize`. Every version 1 member answers from one
immutable view the arena publishes at the end of its tick: it is safe from any thread, allocates nothing and never throws. Before a game
is loaded, and when the original Proving Grounds data is missing (which switches our mod off), every answer is false.

`Version` goes up when something is added. Nothing is removed and nothing changes meaning, so check `Version >= n` for what you need.

## Version 1

| Member | What it does |
|---|---|
| `int Version` (const) | 1 |
| `string Build` | The mod's version, e.g. `0.2.0` |
| `bool Ready` | A game is loaded and the arena runs in it |
| `bool InBout(CharacterId id)` | The character is in one of the arena's bouts or being walked to or from one: walking to the ring, fighting, benched between Teams 1v1 bouts, knocked out in it, carried and treated by Scratch's medics in the aftercare, or a match prisoner on its way from its cage and back. In the squad's own arena and in Scratch's town arena alike. Stays true for 30 s of game time after the arena lets the character go, so a bout's last blow (the knock-out) that your mod counts a moment later is still sport. False for `CharacterId.None`, a stale id (the slot reused by someone else) and before a game is loaded |
| `bool IsTownFighter(string name)` | One of Scratch's town fighters by name, as the game shows it (letter case and spaces around it ignored): the Bloodstamp characters of the arena's fighter templates and its unique fighters (Senn, Torka, Skarn, Ressa Vane, Bum-Per, Veyr). The leaderboard shows them by name. Read every few seconds |
| `bool IsTownFighterId(CharacterId id)` | The same test by character (exact) |

`CharacterId` is the game's own type (`Meitou.Simulation`), the same in every mod, so it crosses between mods as is.

## Version 2: bouts your mod starts (from 0.4.0)

Your mod can ask the player's arena for a bout between caged prisoners (and members of the player's squad), with rules such as a fight
to the death, and read how it went: who won, who lived, who died and how.

```csharp
// with Proving Grounds as an optional dependency in your meitou.json ("dependencies": [{"id": "ProvingGroundsMeitou", "optional": true}])
// you use the types directly (guard every call with a check that the mod is loaded):
int bout = ProvingGroundsApi.StartPrisonerBout([prisoner], [champion], ProvingGroundsApi.BoutToTheDeath, "MyMod");
ProvingGroundsApi.PrisonerBoutChanged += id =>
{
    if (id != bout || ProvingGroundsApi.GetPrisonerBout(id) is not { Finished: true } b) return;
    bool championLived = b.Survivors.Contains(champion);
    foreach (var f in b.Fighters)
        Log($"{f.Name}: {(f.Won ? "won" : "lost")}, {(f.Alive ? "alive" : "dead (" + f.Death + ")")}");
};
```

Without a dependency, by reflection (avoid looking up an overload: none of these has one):

```csharp
static readonly Func<CharacterId[], CharacterId[], int, string, int>? StartBout =
    Pg?.GetMethod("StartPrisonerBout")?.CreateDelegate<Func<CharacterId[], CharacterId[], int, string, int>>();
static readonly Func<int, object?>? GetBout =
    Pg?.GetMethod("GetPrisonerBout")?.CreateDelegate<Func<int, object?>>();   // the report: read its properties by name
int toTheDeath = (int)(Pg?.GetField("BoutToTheDeath")?.GetValue(null) ?? 1);
int bout = StartBout?.Invoke([prisoner], [champion], toTheDeath, "MyMod") ?? 0;
// later (or in a PrisonerBoutChanged handler: Pg.GetEvent("PrisonerBoutChanged").AddEventHandler(null, (Action<int>)OnBout))
object? b = GetBout?.Invoke(bout);
string state = (string)b!.GetType().GetProperty("State")!.GetValue(b)!;
var survivors = (CharacterId[])b.GetType().GetProperty("Survivors")!.GetValue(b)!;
```

How a bout runs: it is queued and starts once the arena is free (no match or walk to the ring running, the prisoners of the bout before it
back in their cages; a bout still waiting after 2 minutes of game time is refused). It then runs exactly as the Arena window's Start runs
one, which the player sees: the finished Arena Registry nearest the fighters is used; each fighter is a prisoner in a cage near it or a
member of the player's squad within 25 m of it; every prisoner needs one free squad member there as its handler (who lets it out, walks it
to the ring and takes it back to its cage afterwards); the arena's place (arena, small arena or banner, as last chosen in the Arena window)
must be built. A two-sided bout is the arena's Team battle, a free-for-all its Last Standing. A game save during a bout stops it
("cancelled"), as for any bout.

| Member | What it does |
|---|---|
| `int Version` (const) | 2 |
| `int BoutToTheDeath` (const 1) | Rule: the beaten side dies. Nobody treats a fighter during the bout. Once a side is down (the whole side: the arena's "downed" balance setting is not used), the bout is held while the winners walk to each living loser and finish it with execution blows (the game's own captive execution, one blow per strike animation; a loser still alive after 30 s or 12 blows is killed outright, the death still counted to its executioner). A loser who gets up before the last blow fights on (not in a free-for-all, where a knocked-out fighter stays out of the match). Everyone down at once is a draw: nobody is finished. The survivors are patched up on the way back to their cages, unless `BoutNoFirstAid` is set too |
| `int BoutFreeForAll` (const 2) | Rule: every fighter for itself: all fighters in the first list, the second list empty |
| `int BoutNoFirstAid` (const 4) | Rule: no first aid during or after the bout (the arena's Bloodsport protocol): a knocked-out fighter may bleed to death |
| `int BoutUnrated` (const 8) | Rule: no ratings and no Arena Marks change |
| `int BoutNoResultsWindow` (const 16) | Rule: no Results window afterwards |
| `int StartPrisonerBout(CharacterId[] sideA, CharacterId[] sideB, int rules, string requester)` | Asks for a bout (rules added together; 0 = a plain bout to a knock-out with first aid; `requester` names your mod in the log and the report). Returns the bout's number (above 0). A bad request (an empty side, a fighter twice, `CharacterId.None`, more than 16 fighters, an unknown rule bit) and a request before any game runs are refused at once: the report says so and no event is raised |
| `PrisonerBout? GetPrisonerBout(int id)` | The newest report (an immutable snapshot; ask again for a later one), or null for an unknown number. The last 64 finished bouts are kept; reports outlive a game load (a bout running then ends "cancelled") |
| `bool CancelPrisonerBout(int id)` | Stops a bout: a waiting one is refused, one on its way to the ring called off, a running one stopped (cancelled, no winner); the prisoners go back to their cages. False for an unknown or finished bout |
| `event Action<int> PrisonerBoutChanged` | Raised with the bout's number at every change of its report, on the game's simulation thread during its tick. Read the report there; change the world only as your own system may. A handler that throws is logged and the others still run |
| `CharacterId[] ArenaPrisoners()` | The prisoners in cages near the player's Arena Registry (the one last used, else the one nearest the player's squad), as the Arena window lists them. Read every 5 s of game time while you keep asking: the first call may answer an empty list |

`PrisonerBout`:

| Property | Meaning |
|---|---|
| `int Id`, `string Requester`, `int Rules`, `bool ToTheDeath` | As asked |
| `string State` | `queued` (waiting for the arena), `starting` (prisoners released, the walk to the ring, the countdown), `fighting`, `finishing` (a fight to the death is decided and the winners finish the losers), then one of `over` (decided), `refused` (never started), `cancelled` (started, ended without a decision) |
| `bool Finished` | The state is `over`, `refused` or `cancelled`: the report will not change again |
| `string Reason` | Why it was refused or cancelled, or the arena's result line ("Over: Team B wiped") |
| `string Outcome` | `side-a`, `side-b`, `last-standing`, `draw`; `stopped` for a cancelled bout that had begun fighting; `""` before a result |
| `int WinningSide` | 1 or 2 (0: a draw, a free-for-all, not decided) |
| `CharacterId LastStanding` | The winner of a free-for-all |
| `CharacterId[] SideA`, `SideB` | As asked |
| `PrisonerBoutFighter[] Fighters` | Every fighter, side A first |
| `CharacterId[] Winners`, `Losers` | Empty until the bout is `over` with a winner |
| `CharacterId[] Survivors`, `Dead` | Alive / dead (when the bout ended, once it is finished) |
| `long QueuedTick`, `StartedTick`, `EndedTick` | Game ticks (1/30 s); -1 for not yet |

`PrisonerBoutFighter`: `Id`, `Name`, `Side` (1, 2; 0 in a free-for-all), `Prisoner`, `Won`, `Alive`, `Conscious`, `KnockedOut` (during
the bout), `Finished` (by a winner after the fight), `KilledBy` (`CharacterId.None`: alive or nobody named), `Death` (`""` alive,
`finished`, `blow` in the fight, `bled-out`, `other`), `DamageDealt`, `DamageTaken`, `HitsLanded`, `RatingDelta`, `MarksEarned`.

## What Proving Grounds tells other mods by itself

When **The Wasteland Remembers** (from its build with its API version 3) is installed, Proving Grounds calls its public API
(`LivingWasteland.MeitouMod.WastelandApi`, by reflection: neither mod needs the other):

- `LeaveAlone(name, "Bloodstamp", "ProvingGroundsMeitou")` for every town fighter, once per game: it never makes one of them a rival or
  renames it.
- After a bout in Scratch's arena, news when it is news (`Report(kind, "Scratch", "Bloodstamp", text, weight, "ProvingGroundsMeitou")`):
  - `arena-upset` (weight 30): two sides of town fighters, and the underdog won (its chance by the ratings before the bout was one in
    four or less). "Ruka beat the favourite Hagar in the arena at Scratch."
  - `arena-squad-upset` (weight 50): the player's side beat the favourite.
  - `arena-unique-beaten` (weight 65): the player's side beat one of the arena's unique fighters.
  - `arena-skarn-beaten` (weight 80): the player's side beat Skarn.
  The player's own wins also go to the squad's History tab (`Note`) and to Recap (`Moment`). An ordinary win, a loss, a stop or a spar in
  the squad's own arena is not news.

Questions or requests: the Proving Grounds for Meitou Workshop page, or the Meitou Discord.
