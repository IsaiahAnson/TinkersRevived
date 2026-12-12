# Tinkers Revived

Tinkers Revived is a BepInEx 5 plugin for Risk of Rain 2 1.5.x by Mentalize. It brings back content that
TinkersSatchel 6.0 removed (Artifact of Reconfiguration, Mostly-Tame Mimic, more planned), built on the game's
own 1.5 systems. It loads the original art from the installed TinkersSatchel at runtime. `README.md` has the
settings and log lines, `TESTING.md` the test rounds, and `docs/superpowers/` the design and step plans.

## Parts

- `src/TinkersRevivedPlugin.cs`: plugin entry. `src/Settings.cs`: the config file. `src/Mimic*.cs`: the Mimic.
- `src/Reconfiguration.cs`, `src/ExtraSlots.cs`, `src/SlotIL.cs`: the artifact and its extra equipment slots.
- `src/Art.cs`, `src/AssetPaths.cs`: art loading. `src/StepAside.cs`: detects TinkersSatchel's own version.
- `tests/revivetest/`: offline checks. `tools/`: test runner, asset check, test profile and install scripts.

## Commands

- Build: `dotnet build TinkersRevived.csproj -c Release` (references come from a mod manager profile).
- Tests: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\run_tests.ps1` (exit 0 only with no FAIL;
  compare the SKIP count with the last run).
- Test install: `tools\install_on_close.ps1 -ProfileName "Revived Test"` (`TESTING.md` says how to start it).

## Rules for every change

1. **None of TinkersSatchel's code or files.** Nothing of it is copied in or shipped, and its files are never
   changed. Art is borrowed from its loaded bundle at runtime. This keeps the GPL-3.0 notice in `README.md` true.
2. **A missing asset never breaks the game.** It logs `Art: missing <path>; placeholder used`.
   `src/AssetPaths.cs` and `tools/asset-paths.txt` hold the same list; the harness checks they match.
3. **Step aside for the original.** If TinkersSatchel brings back its own version (`StepAside` tokens), ours
   stays off and logs that it did.
4. **New content is off until turned on.** With Mimic `Enabled = false` it never drops and held Mimics do
   nothing. The artifact is only on when the lobby turns it on.
5. **The host decides.** Gameplay runs on the host with the host's settings. Every player needs the same version,
   because the plugin adds content the lobby checks. A change to what is registered is a version bump.
6. **Copies stay copies.** Mimic copies can't be scrapped, printed or dropped, vanish when the Mimic goes, and
   never come from scrap, consumables, used-up items or `Exclude`. Turrets and minions don't get Mimics.
7. **Only players' equipment is used up.** Equipment Drones and monsters keep theirs, and equipment that
   changes on use still changes.
8. **A wrong game or TinkersSatchel version is left alone.** That part logs "not applied" and changes nothing.
   Repeat errors are shown once.
9. **Test installs stay off Default.** Scripts refuse while the game runs, and `install_on_close.ps1` refuses
   Default unless `-AllowDefault` is passed. Keep `Deterministic`, `PathMap` and the AI disclosure metadata.

## Working rules

- Never commit to `main`. One topic per branch and pull request, linked to its issue.
- A change in behaviour comes with a revivetest check that fails without it.
- A release bumps the csproj `Version` and `manifest.json` together, with a `CHANGELOG.md` entry, and keeps
  the README status column true. A live round's result goes in `TESTING.md`.

## Reviewing a pull request

- Check the change against the rules above first, then look for bugs.
- Name the rule a finding breaks, with the file and line.
- Flag a behaviour change with no revivetest check, and a check that was loosened or turned into a SKIP.
- Skip style and naming, and problems that were there before the pull request.
