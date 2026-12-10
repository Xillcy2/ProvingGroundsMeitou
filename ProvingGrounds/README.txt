Proving Grounds for Meitou 0.4.2

A C# port of Proving Grounds 1.3.4 by Shutori (Steam Workshop item 3774745195) for Meitou. Same rules, windows and texts: the
arena, the Registry, Leaderboards, the reward shop, prisoner recruiting and the town arena of Scratch.
Needs the newest Meitou: Meitou 0.27.0 or newer. Built and tested on Meitou 0.27.0.

REQUIRES the original mod
  This port brings no art or data of its own. It needs Proving Grounds (Workshop 3774745195) installed and enabled.
  If it is missing, our mod switches itself off and writes one error line to Meitou's log.txt.

HOW TO INSTALL
  1. Subscribe to Proving Grounds (3774745195) on the Steam Workshop and install this mod.
  2. In the launcher's mod list enable "Proving Grounds", then "ProvingGroundsMeitou" BELOW it (so the original is above ours).
  3. Close and reopen the launcher before you press Play.

SETTINGS
  Esc > Settings > Mods > ProvingGroundsMeitou > "Settings", then the Save button.
  Most changes need a restart of the game. The debug menu key and crowd performance apply at once.
  The remaining options (gear, weapons, supplies, licences) are in pg_config.json in this mod's folder; it is written on first start.
  Debug menu key: Off by default; pick O, N or V. (F8 is Meitou's screenshot key. The setting's hint still says F8: that is the
  original's text, kept.)

YOUR PROGRESS
  Ratings, Marks and rewards are stored inside each Kenshi save. There is no separate sidecar file, and no import of old files.

WORKS WITH OTHER MODS
  - Other code mods can ask Proving Grounds who is in a bout (including the walk to the ring and the aftercare) and who is one of
    Scratch's town fighters, and (from 0.4.0) stage bouts between your caged prisoners, fights to the death included, and read who
    won and who lived: docs/api.md in the source (ProvingGrounds.ProvingGroundsApi).
  - With The Wasteland Remembers installed (its versions with a public API): Scratch's fighters are never made its rivals or
    renamed, arena upsets and your squad's big wins become town news, History lines and Recap moments, and it can tell a spar or a
    town bout from an assault.

KNOWN DIFFERENCES FROM THE ORIGINAL
  - Settings are on Meitou's Settings page, not in a window of our own.
  - Fighter identity comes from the character's portrait and record, not an id written into the save.
  - Time counts the game's simulation time and stops while paused.
  - Limb replacements go only to the town's own fighters, for free.
  - The announcer is for the player's bouts.
  - The town's own AI is kept off the people the port borrows (bout fighters, medics, the Teams 1v1 bench, spectators) with orders,
    as Meitou's mod guide advises.
  - A few Rewards window labels can sit 1 px off after a purchase (Meitou's window layout).
  - Full list: docs/divergences.md in the source.

LICENCE AND CREDIT
  GPLv3 (see LICENSE and NOTICE.md). Original Proving Grounds by Shutori, source:
  https://github.com/shutori/Shutori_Re_Kenshi_Source. This port is a translation of that code and uses none of its art.
  Source of this port: source.zip in this mod's folder (GPLv3; BUILD.txt inside says how to build it).
