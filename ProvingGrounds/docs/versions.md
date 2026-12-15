# Meitou versions (task 9.3d, 2026-11-17)

**Since 0.3.0 (2026-11-25) the mod is built for the newest Meitou only (owner rule: nobody plays an older Meitou). Today: one net11.0 build
against Meitou 0.29.0, `"apiVersion": 9`, `"gameVersion": ">=0.29.0"` (0.4.4). The sections before "Meitou 0.23.1 only
(0.3.0)" are the history of 0.2.x, which ran one build on every game from 0.17.3.**

Which Meitou games Proving Grounds for Meitou runs on, how that was checked, and what differs between them. Decision D1 says "Meitou
0.17.3 and later" (meitou.json `"gameVersion": ">=0.17.3"`). Every gate M1-M8 ran on 0.17.3; this task checked the newer games the owner
has (installed under `%LOCALAPPDATA%\Meitou\versions`, plus the official 0.19.0 / 0.20.0 zips in `MeitouMods/_hosts`).

## How one build runs on every version

- One package for every game: the two DLLs are built against 0.17.3, the oldest supported game (`Directory.Build.props`
  `MeitouModernDir`), target net10.0, with the game assemblies referenced `Private=false` (the game supplies them). .NET loads a reference
  whose assembly version is HIGHER than the one compiled in (it refuses only an older one), so the 0.17.3 build binds to 0.20's
  `Meitou.*.dll` / `MeitouClient.dll`; the 0.20 games run on .NET 11 (`MeitouClient.runtimeconfig.json` tfm net11.0) and load a net10.0
  DLL as they load every other Workshop code mod. This is the shipping model: no per-version build, no 0.20 build.
- What can break is a member: a game member renamed, removed or given another signature fails only when a method that uses it is
  JIT-compiled (MissingMethodException / MissingFieldException), and a by-name lookup (`src/Engine/Members.cs`) silently finds nothing.
  An added OPTIONAL parameter is such a break too (the compiled call names the old signature). So every version is checked three ways:
  - **RefCheck** (`../_dual/RefCheck`, as `tools/package.py` calls it): every game member both DLLs reference, read from the metadata of
    the game folder.
  - **PgCheck** `versions` (metadata of every installed game >= 0.17.3, the members the adapters call), and `hooks`, `engine`, `ui` run ON the
    newer game: `../_dual/swapcheck.py` copies PgCheck's 0.17.3 build, puts the game's DLLs over its copies and runs it on .NET 11 (a
    check cannot be compiled against the net11 games). hooks resolves every `Members.cs` field and applies every Harmony patch for real;
    engine JIT-compiles every adapter method; ui builds, arranges and rebinds every window's layouts. (Run here through a wrapper that adds
    three ProvingGrounds rows to swapcheck's CHECKS list without editing the shared tool: `("PG-<verb>", "ProvingGrounds/Check",
    "ProvingGroundsMeitou", ["ProvingGroundsMeitou", "ProvingGrounds.Core"], ["<verb>"])` with `--dist ProvingGroundsMeitou`.)
  - **Live runs** on 0.20.1: `GAME=<0.20.1 folder> bash tools/live.sh <scenario>` (live.sh needs no other step for another version: it
    launches that folder's MeitouClient.exe with the same installed package).

## Results (build 33fd64a; the review fixes re-checked hooks and engine on 0.17.3, 0.20.1 and 0.20.2)

| Game (commit) | RefCheck Core / Meitou DLL | PgCheck versions | hooks (swap) | engine (swap) | ui (swap) | Live |
|---|---|---|---|---|---|---|
| 0.17.3 (fa34a1b) | OK / OK | OK | 333 rows OK (built against it) | 31 rows OK (30 before the review row) | 2574 PASS | every gate M1-M8 |
| 0.17.4-nightly.20261111 | OK / OK | OK | - | - | - | - |
| 0.17.5-nightly.20261112.2 | OK / OK | OK | - | - | - | - |
| 0.18.0 | OK / OK | OK | - | - | - | - |
| 0.18.1-nightly.20261113 | OK / OK | OK | - | - | - | - |
| 0.19.0 (_hosts zip) | OK / OK | (not installed) | - | - | - | - |
| 0.20.0 (_hosts zip) | OK / OK | (not installed) | 333 OK | 30 OK | - | - |
| 0.20.1-nightly.20261115.3 (8d92723) | OK / OK | OK | 333 OK | 31 OK | 2574 PASS | smoke, prisoner-recruit, rewards, town-ambient PASS |
| 0.20.2-nightly.20261116 (42fc341) | OK / OK (after the fix below) | OK (after the fix) | 333 OK | 31 OK (after the fix; the 5-parameter binding row OK) | 12 of 2574 FAIL (1 px, below) | not run |
| 0.20.2-nightly.20261117.2 (0.2.0 build, 2026-11-17) | OK / OK | OK (after the two fixes below) | 333 OK (after the fix) | 31 OK | not run | interop scenario (docs/PROGRESS.md, 0.2.0) |

"-" = not run (RefCheck and PgCheck versions cover every member the DLLs name; the swap checks were run on the 0.20 line).

## What moved or vanished, and how the port handles it

| Member | 0.17.3 | Where it changed | Resolution |
|---|---|---|---|
| `FixtureRegistry.Release` | `Release(World, CharacterId, int releaserFaction = -1, CrimeSystem? crimes = null)` (src/Meitou.Simulation/Locks/FixtureRegistry.cs:1751; same at 0.20.1, :1869) | 0.20.2-nightly.20261116: `Release(..., CrimeSystem? crimes = null, bool jailer = false)` (FixtureRegistry.cs:1875). RefCheck FAILED and PgCheck engine could not JIT-bind Cages.Release / PutInCage / Imprison before the fix | Bound by reflection: `Members.FixturesRelease` (part CageRelease) takes whichever signature exists; `Cages.Release` calls it with releaser -1, no crime system and, on 0.20.2, `jailer: false` (the mod's releases are no jailer's task). PutInCage, the test verb pg imprison and the spike pg uncage go through it. PgCheck versions lists both signatures, and PgCheck engine binds the delegate for the game's own signature (row "Cages binds FixtureRegistry.Release": 4 parameters on 0.17.3 / 0.20.1, 5 on 0.20.2). Without either the part is off (one log line): the Arena window refuses any match with a prisoner ("Prisoner matches unavailable: this game version cannot release prisoners from cages", docs/divergences.md "Prisoner matches without a cage release"), a recruit is refused with the prisoner left in its cage, a cage return of a prisoner held in another cage fails |
| `Inventory.Add` | `Add(ItemInstance)` (Inventory.cs:146) | 0.20.0: `Add(ItemInstance, bool mainShut = false)` | Already bound by reflection since task 5.2a (`Members.InventoryAdd`, called with `mainShut: false`); live rewards on 0.20.1 PASS |
| `CrimeSystem.SetPending` (the town rules' crime prefix, task 7.4) | `SetPending(World, int culprit, CrimeCode, int victimFaction, CharacterId victim, float timer, bool viaWrapper = false)` | 0.20.2-nightly.20261117.2: two more optional parameters, `string? victimHolder = null, bool wasUp = false` (CrimeSystem.cs:121). PgCheck hooks (swap) found the patch target missing: without it a town bout between the squad and Scratch's fighters would be charged as assault by the game | `Members.CrimeSetPending` takes whichever signature exists (the 7-parameter one first); the prefix reads only world, culprit, code and victim by name, so it is the same prefix on both. PgCheck versions lists both |
| `DialogueSystem.PlayerHeads(World)` (the recruit's faction cap, task 6.4a) | internal static, DialogueSystem.Recruit.cs:48-55 | 0.20.2-nightly.20261117.2: removed; the game's own Recruit and GiveSlaves read public `SquadManagement.CappedHeads(World)` (src/Meitou.Simulation/Factions/SquadManagement.cs) | `Members.PlayerHeads` takes the old one, else `CappedHeads` (the count the game's own cap check now uses: members of a squad a code mod keeps uncounted are left out). Without either the recruitment part switched itself off (one log line, Grant Freedom reads Recruitment Unavailable). PgCheck versions accepts either (a row may name an alternative in another class) |

No other member moved: RefCheck reports 0 missing for both DLLs on every version above once FixtureRegistry.Release is bound, and PgCheck
hooks on 0.20.0 / 0.20.1 / 0.20.2 resolves every `Members.cs` member (by-name, internal ones included) and applies every patch.

## Known differences between the versions

- **The release line for a player prisoner (0.20.2).** At 0.17.3-0.20.1 `FixtureRegistry.Release` posts "{1} has been released from
  prison." for a player-faction prisoner; 0.20.2 posts it only for a jailer's release (`jailer` true, and not for a slave). The mod passes
  `jailer: false`, so on 0.20.2 no such line follows a Proving Grounds release. The mod releases NPC prisoners (the contract release, the
  recruit, the cage return), which the line never named, so nothing visible changes in the mod's own flows. 0.20.2 also changed the escaped-flag
  rule for a releaser of a faction (FixtureRegistry.cs:1896-1899); with releaser -1, the mod's, it is the same as at 0.17.3.
- **Window rebinding pixels (0.20.2, cosmetic).** 0.20.2 rewrote Meitou's MyGUI arrange to follow MyGUI's own history of a widget
  (`MyGuiScale`, `MyGuiPresentation` in src/Meitou.Data/Ui/UiDocument.cs: a position becomes whole pixels when the widget is made and is
  aligned again only when its parent is sized). PgCheck ui's equivalence rows ("bound over model A's layout = model B registered fresh",
  0.01 px) then differ by 1 px in 12 of the Rewards window's model pairs (e.g. `PG_Reward_0_Name` x 701 vs 702, `PG_Licence_2_Buy` width
  199 vs 200): when the Rewards window rebinds a model of the same shape over the layout it already shows (a tab or a purchase that keeps
  the layout), a few labels and buttons can sit 1 px from where a freshly opened window puts them. Every other ui row passes on 0.20.2 and
  all 2574 pass on 0.20.1. Not changed: it is 1 px, only on 0.20.2, and the arrange rules are Meitou's (they follow Kenshi's MyGUI); a
  newer game may change them again. Not seen live (0.20.2 had no live run).
- **0.20.1 live**: smoke 35/0, prisoner-recruit 36/0, rewards 58/0, town-ambient 32/2 then 34/0 (the same counts as the M8 gate on
  0.17.3), only the two mods in the list; no exception, no part-off line. The town-ambient FAILs were both step (8): 30 s after the squad's
  move order west, one of the six player characters still counted as in Scratch, so the announced bout was not cancelled yet. The rerun
  (with a new diagnostic in tools/scenarios/town-ambient.sh that probes every squad member when the walk leaves someone in town) passed:
  0 in town, bout cancelled. Not reproduced, so the cause (a straggler of the game's group move, or a status-town update) is unknown;
  the diagnostic will name the character if it happens again.

## Recommendation for README and the Workshop page (task 9.4c writes them)

- "Requires Meitou 0.17.3 or later. Tested on Meitou 0.17.3 and 0.20.1." The manifest's `>=0.17.3` stays: every game from 0.17.3 to
  0.20.2 passes RefCheck with this build, and 0.20.2 also passes the swapped hooks / engine checks.
- Do not claim 0.20.2 as tested until a live run there (at least smoke, prisoner-recruit and rewards: the release path and the
  Rewards window are what changed). A newer nightly needs the three checks above again (RefCheck, PgCheck versions, the swapped hooks /
  engine / ui) before the wording changes; mod-check alone does not find a changed signature (it never reaches the call).

## Meitou 0.22.1 and the 0.22.2 nightlies (0.2.3, 2026-11-23)

0.22.0 shipped a copy of this port inside the game (`PortedMods/`) and left our Workshop item out when the original was enabled. 0.22.1
removed every built-in port ("RE_Kenshi ports are no longer shipped with the game": `CoveredMods.Endorsed` only names them, the launcher
offers to subscribe), so on 0.22.1 and later the game runs this Workshop item. 0.22.2-nightly.20261123 endorses it the same way
(`CoveredMods` EndorsedPort "[Meitou] Proving Grounds" 3841575072) and is the first game whose mod API (3) removed members the port used:

| Member | Up to 0.22.1 | 0.22.2-nightly.20261123 | Resolution |
|---|---|---|---|
| `CharacterCold.Engaged` (spike S10's hold: the hold registry, the Teams 1v1 bench, the staging park) | the AI leaves an Engaged NPC alone (Self preservation still acts) | removed ("an order or a chooser goal holds the character") | `src/Engine/NpcHold.cs`: Engaged through delegates where it exists (behaviour unchanged); else **the order hold** below. Without either way the hold registry is off (one log line), as before |
| `AiMind.Engine` (TownSpectators.HasDuty: an engine mind counts as on duty) | engine minds (held platoons) | engine minds gone; an engine goal's act-out holds the NPC (`AiMind.Duty`) | Engine where it exists, else `Duty != null` (Members part Duties), both through delegates |
| `PlannedBuilding` constructor (test verb `pg place`) | (string, Vector3, Quaternion, int, string, Vector3) | one more optional part | made at run time, the optional parts at their defaults |
| `GameDatabase.Load(LoadOrder)` (PgCheck engine's limb rows only) | one parameter | + `Action<GameDatabase>? edit = null` | the check calls it by reflection |

### The order hold

A chooser goal needs an AI_TASK record in the NPC's lists, which a code mod cannot add, so orders are the one way left. On a game without
Engaged the hold gives the NPC the player's move order to the spot it stands on (`World.GiveOrder(id, MoveCusOrdered, point: here)`): while an
order runs, the NPC's chooser is off (`DecisionSystem.Ordered`). A move ends near its point, so the order is given again at each re-assert
(every SlowWorld, the hold registry's pass in TownArena.Tick; the staging park's in ArenaIngress.Tick) but only when the NPC's AI would take it:
standing with no task or on a task its AI runs, awake, free, out of a fight and not ordered already (`Core/Glue/OrderHoldPolicy.cs`, tested in
`Tests/Glue/OrderHoldPolicyTests.cs`). A task the mod starts holds the NPC by itself, as the engine's AI leaves an engine task alone (walks are
MoveOrders already; seats, lifts and bed walks are `TaskSource.Npc` starts; on this game the lift's Goal source became Npc, because a Goal start
yields to an order). Two cases need their own order: a treatment is given as the medic's **first aid order** (the AI ends a treatment it did not
start at its next think), and an NPC lying in a bed gets the **bed order** on that bed (`UseBed`, "runs until replaced"; a move order would get it
up; the release takes it away). Before an order the AI's goal, plan and behaviour are dropped, so a later walk of the mod is not taken for the
AI's own. Release = `Ai.Replan`. Differences from Engaged: while the stand order holds a standing NPC its chooser does not run at all (Engaged
still let Self preservation act), but the order is not given while it fights or flees, so a fight that reaches it is fought as before.

Checks of 0.2.3 (all offline, 2026-11-23): RefCheck 0 missing for both DLLs on every installed or unpacked modern game from 0.17.3 to
0.22.2-nightly.20261123 (18 games), and no init-only setter mismatch (the coordinator's initcheck) on 0.17.3, 0.22.1 and the nightly; PgCheck
hooks / engine / versions on 0.17.3 (native and swapped), 0.22.1 and 0.22.2-nightly.20261123 (swapcheck); unit tests 2,535; the game's loader
headless (save test10) on 0.22.1 and 0.22.2-nightly.20261123; and the hold itself headless (`MeitouMods/_shots/pg-n23/PgHoldCheck`: the real hold
registry by reflection on The Hub's NPCs, save `testing`, 900 ticks): on 0.22.2-nightly.20261123 (orders) the held NPCs stayed within 5.2 units
for 600 ticks while the control group walked up to 299, and all six went back to their AI after the release; on 0.22.1 (Engaged) the same
within 8.4 units. The save had no NPC in a bed, so the bed order was not exercised. PgCheck engine's four reward rows (oversized weapon, task
0.2.2) had failed from 0.20.2-nightly.20261117.2 on for the check's fixture alone: `InventoryCommands.TryEquip` puts an item on the back or hip
only when `ItemInstance.AttachSlot` is `Weapon`, which `ItemFactory` gives every real weapon and a bare `new ItemInstance` lacks; the fixture now
sets it. Not live-tested: a town bout, the bench, the aftercare's treatment and bed orders, the spectators on their seats (see the change note).

## Meitou 0.23.1 only (0.3.0, 2026-11-25)

0.23.1 changed `Inventory.HasRoomFor(ItemInstance)` to `HasRoomFor(ItemInstance, bool mainShut = false)` (0.23.0 still had the old one). The
reward shop's room checks (`Items.HasDeliverySpace`, `Items.HasRoomForBlueprint`) called the old one, so on 0.23.1 they threw
MissingMethodException at JIT: buying a reward, a blueprint or a weapon upgrade failed, and the game's notice said the mod needs an update.
(0.2.4 bound it at run time; never released.) 0.3.0 is built for the newest Meitou only and calls `HasRoomFor(item, mainShut: false)` directly.

**Build.** One net11.0 build with the .NET 11 SDK against Meitou 0.23.1 (`Directory.Build.props` GameDir; nothing of `../_dual` is imported):
`ProvingGroundsMeitou.dll` (the entry, `ProvingGrounds.ProvingGroundsMod`) and `ProvingGrounds.Core.dll`, the game's `MeitouClient.dll`,
`Meitou.Simulation.dll`, `Meitou.Data.dll`, `Meitou.Core.dll` and `0Harmony.dll` referenced `Private=false`. meitou.json: `"apiVersion": 3`,
`"version": "0.3.0"`, `"gameVersion": ">=0.23.1"`. source.zip holds the mod folder only (no `_dual/` files).

**What went with the older games.** Every member is called or looked up as 0.23.1 has it:
- called directly now (public members a reflection bind or a run-time choice served for an older signature): `Inventory.Add(item, mainShut:
  false)`, `Inventory.HasRoomFor(item, mainShut: false)`, `FixtureRegistry.Release(world, id, -1, null, jailer: false)`,
  `SquadManagement.CappedHeads(world)` (the recruit's faction cap; `DialogueSystem.PlayerHeads` was the old one), `AiMind.Duty` (the
  spectators' duty test; `AiMind.Engine` was the old one), the `PlannedBuilding` constructor (pg place), `CharacterTable.LimbsChanged`
  (pg town sever), `World.GiveOrder` and `DecisionSystem.Ordered` (the order hold), and in PgCheck `GameDatabase.Load` and
  `ItemInstance.AttachSlot`;
- removed: the `CharacterCold.Engaged` hold (src/Engine/NpcHold.cs keeps only the order hold below), the "one of two ways" members
  (`MemberAttribute.Either`), the parts `Duties` and `CageRelease` and the port-only refusal "Prisoner matches unavailable: this game version
  cannot release prisoners from cages" (with its one unit test), the alternative signature of `CrimeSystem.SetPending` (the prefix is patched
  onto the 9-parameter one), and PgCheck's `versions` mode (it read every installed game from 0.17.3; on one game PgCheck engine and JitAll
  cover it).
- kept on purpose (internal or private members, by their 0.23.1 names, one signature each): everything else in `src/Engine/Members.cs`
  (the save hooks, the window framework, the combat hooks, CharacterAssembly.RefreshEquipment, DialogueSystem.JoinPlayer, the combat
  ratings, AiSystem.StatusTownAt, CombatSystem.Disengage, ...), plus the public members that part availability lists (Walking / Replan /
  Stand, the corpse and limb members) so a part can switch itself off with one log line.
- compiling against 0.23.1 found one name clash: 0.23.1 has a public `Meitou.Game.Ui.UiEventKind`, so ScreenHost.cs and RewardsUI.cs name
  the port's own `ProvingGrounds.Core.Glue.UiEventKind` with a using alias.

A save made with 0.2.x loads as before (the saved arena data did not change format).

**Checks of 0.3.0 (all on 0.23.1, offline, 2026-11-25):** build 0 errors, 0 warnings; unit tests 2,534 pass (one removed: the refusal
above); `PgCheck hooks` 342 rows OK (every member resolves, every patch applied and removed; spikes 40 of 40); `PgCheck engine` 40 rows OK
(1,472 adapter methods in 83 types JIT-bind); `PgCheck ui` 2,568 PASS, 12 FAIL: the same 12 one-pixel Rewards rebind differences as on 0.20.2
and the 0.22.2 nightlies (Meitou's arrange, "Window rebinding pixels" above; not new, not changed); JitAll of both DLLs 0 problems; RefCheck
of both DLLs OK (tools/package.py); the game's loader headless (save test10) prints the ready line. Not live-tested on 0.23.1 (the coordinator's
live run: a reward purchase, a blueprint, a weapon upgrade, a town bout with its borrowed fighters held).

## Meitou 0.25.0 (0.4.0, 2026-12-01)

Built against the newest Meitou installed, 0.25.0 (source sha 4493978, the installed build 449397806), `"apiVersion": 4` (0.25.0's mod API;
nothing in 4 that the port used before changed), `"gameVersion": ">=0.25.0"`. The 0.25.0 changes the port depends on: none broke; the new
engine members 0.4.0 uses are public (`CombatSystem.Execute`, `CaptiveSystem.ChopClip` / `ChopSeconds`, `CharacterCold.ActionClip`,
`TaskStart.Stand`, `MedicalState.Kill`, `Deaths.Report`, `ICharacterDeathObserver`). Note from 0.25.0's notes: NPC medics now stop treating a
patient who fights (no effect on the arena's own medic orders).

**Checks of 0.4.0 (all on 0.25.0, 2026-12-01):** build 0 errors, 0 warnings; unit tests 2,568 pass (34 new: the bouts of other mods);
`PgCheck hooks` 348 rows OK (spikes 40 of 40); `PgCheck engine` 40 rows OK; `PgCheck ui` 2,568 PASS, 12 FAIL: the same 12 one-pixel Rewards
rebind differences as before (not new); RefCheck of both DLLs OK and JitAll 0 problems (tools/package.py). Live (tools/scenarios/bout-api.sh,
`START="Scratch Test"`): a fight to the death between a caged Dust Bandit and a squad member (released by its handler, walked to the ring, the
bandit finished by the winner, the report right, no "Could not secure" message, unrated, Bloodsport during it and Ringside Aid after) and a
plain rated knock-out bout between squad members.

## Meitou 0.29.0 (0.4.4, 2026-12-14)

Meitou 0.29.0 removed the instance `DialogueSystem.JoinPlayer(World, int, CharacterCold)` that the prisoner recruit called. The recruit now
goes through the static `JoinPlayer(World, PopulationData, int, PlayerSeat, CharacterCold? talker = null)` (in multiplayer it puts the recruit in
the talker's squad when the talker's player may order it). On 0.29.0, 0.4.3 found no JoinPlayer, so the recruitment part was off: "Grant
Freedom" read "Recruitment Unavailable" and no prisoner could be recruited. 0.4.4 binds the new method (Members.JoinPlayer) and the seat the
old method chose, `PlayerRoster.SeatOrFirst(CharacterCold)` (Members.SeatOrFirst), and passes the talker. Single player: the same seat and the
same squad as before. Built against 0.29.0, `"apiVersion": 9`, `"gameVersion": ">=0.29.0"`.

**Checks of 0.4.4 (all on 0.29.0, 2026-12-14):** build 0 errors; unit tests 2,569 pass; `PgCheck hooks` 351 rows OK (the new SeatOrFirst
row); `PgCheck engine` 40 OK; `PgCheck ui` 2,580 PASS; JitAll 0 problems; BindDiff: JoinPlayer and SeatOrFirst resolve (0.4.3 on 0.29.0:
JoinPlayer NULL); the game's own mod loader in a headless game with the other code mods on. New `PgCheck recruit <save folder>`: a real
recruit through `Recruiting.Recruit` on a copy of a populated save (the part binds, outcome Joined, the recruit is a player character of the
player's faction in the active squad, one more head, money untouched, still a player character 30 ticks later): all PASS.

## Meitou 0.28.2 (0.4.3, 2026-12-14)

Meitou 0.28 made room for multiplayer: the portrait atlas now has 64 cells, the squad bar's cells come from `PortraitBar.MemberCells()`, and
the cells the game leaves free for other users come from `PortraitBar.SpareCells()` (`PortraitMembers()` is gone). On 0.28.2, 0.4.2 found no
`PortraitMembers()`, so the fighters' portraits in the arena windows were off. 0.4.3 takes only the spare cells and shows a squad member in the
cell the game already draws for it (`PortraitCells.Update` takes the usable set). `GameHost.Session` is now a `ClientSession`; the hook check
accepts that. Built against 0.28.2, `"apiVersion": 9`, `"gameVersion": ">=0.28.2"`.

**Checks of 0.4.3 (all on 0.28.2, 2026-12-14):** build 0 errors; unit tests 2,568 pass (the ScreenHostLogic ones 42 of 42, with the new
`OnlyTheUsableCellsAreTaken`); `PgCheck
hooks` 350 rows OK; `PgCheck ui` 2,580 PASS; JitAll 0 problems; the game's own mod loader in a headless game with the other code mods on.

## Meitou 0.27.0 (0.4.2, 2026-12-07)

Meitou 0.27.0 changed `CombatSystem.Disengage(CharacterTable, CharacterId)` to `Disengage(World, CharacterId)` (it now also keeps the
fighter's remaining recovery time). On 0.27.0, 0.4.1 found no Disengage, so ending a bout could not take a prisoner fighter out of its fight
(the "PrisonerCombat" part logged it missing). 0.4.2 binds the new shape (Members.CombatDisengage) and calls it with the world.
Built and tested on 0.27.0.

## Meitou 0.26.3 nightly (0.4.1)

Built and tested on 0.26.3-nightly.20261204. The rewards catalogue now preserves pixel coordinates when existing controls are resized or repositioned. All 2,580 UI checks, 348 hook checks and 40 engine checks passed, and the local package loaded in the full 760-entry order.
