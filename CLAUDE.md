# Tinkers Revived

Tinkers Revived is a single-repo, single-package Risk of Rain 2 1.5.x mod by Mentalize that combines two
BepInEx 5 assemblies for TinkersSatchel 6.0.1:

1. **The plugin (`plugin/` -> `TinkersRevived.dll`, in `BepInEx\plugins\`):** brings back content that
   TinkersSatchel 6.0 removed (Artifact of Reconfiguration, Mostly-Tame Mimic, Scavenger's Rucksack, more
   planned), built on the game's own 1.5 systems and borrowing the original art from the installed
   TinkersSatchel at runtime.
2. **The preloader patcher (`patcher/` -> `TinkersSatchelUnofficialPatch.dll`, in `BepInEx\patchers\`):**
   lets the deprecated TinkersSatchel 6.0.1 finish loading on game 1.5.x, replaces its removed hooks,
   finishes author-noted gaps, adds newer-survivor Go-Faster Stripes boosts and visuals/displays, and offers
   opt-in ideas.

Every player in multiplayer needs it, at the same version. `README.md` is the promise to players,
`CONTRIBUTING.md` the contribution rules, `TESTING.md` and `docs/PATCHER_TESTING.md` the test logs, and
`docs/superpowers/` the plugin design and step plans.

## Parts

- `TinkersRevived.sln`: builds the plugin, the patcher, and both offline check suites in dependency order.
- `plugin/TinkersRevived.csproj` & `plugin/src/`:
  - `TinkersRevivedPlugin.cs`: plugin entry. `Settings.cs`: `Mentalize.TinkersRevived.cfg`.
  - `Reconfiguration.cs`, `ExtraSlots.cs`, `SlotIL.cs`: Artifact of Reconfiguration and extra equipment slots.
  - `Mimic*.cs`: Mostly-Tame Mimic. `Rucksack*.cs`: Scavenger's Rucksack.
  - `Art.cs`, `AssetPaths.cs`: runtime art loading. `StepAside.cs`: detects TinkersSatchel's own versions.
- `patcher/TinkersSatchelUnofficialPatch.csproj` & `patcher/src/`:
  - `Preloader.cs`: preloader entry, `Plan` with settings, dependencies and CompatShield step-aside.
  - `Settings.cs`: `Mentalize.TinkersSatchelUnofficialPatch.cfg`.
  - One file per change; `ItemRebuild.cs` and `RemovedHooks.cs` hold the removed-hook replacements.
- `tests/revivetest/`: offline checks for the plugin.
- `tests/patchtest/`: offline checks for the patcher (one mode per change plus `stepaside`, `settings`, `loadpath`, `census`).
- `tools/`: unified `run_tests.ps1`, unified `install_on_close.ps1`, `make_test_profile.ps1`, `set_items_on_close.ps1`, `check_assets.py`, `asset-paths.txt`.

## Commands

- Build everything: `dotnet build TinkersRevived.sln -c Release` (override the mod manager profile with `-p:RoR2Profile=...`).
- Build one side: `dotnet build plugin\TinkersRevived.csproj -c Release` or `dotnet build patcher\TinkersSatchelUnofficialPatch.csproj -c Release`.
- Tests: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\run_tests.ps1 [-Detailed] [-Only all|plugin|patcher]`
  (exit 0 only with no FAIL; compare the SKIP count with the last run).
- Test install: `tools\install_on_close.ps1 -ProfileName "Revived Test"` (`TESTING.md` says how to start it; pass
  `-RemoveOldPatcher` when upgrading a profile that still has `Mentalize-TinkersSatchel_Unofficial_Patch`).
  `install_on_close.ps1` and `set_items_on_close.ps1` write into a profile — run them only when asked.

## Rules for every change

### Shared rules

1. **None of TinkersSatchel's code or files.** Nothing of it is copied in or shipped, and its files on disk
   are never changed. Plugin art is borrowed from its loaded bundle at runtime; patcher code names its
   members as strings. This keeps the TinkersSatchel non-redistribution notice in `README.md` true.
2. **Only our own config files are written** (`Mentalize.TinkersRevived.cfg` and
   `Mentalize.TinkersSatchelUnofficialPatch.cfg`). No network requests. TinkersSatchel's own items are turned
   on in TinkersSatchel's config, never by our DLLs.
3. **No personal values** (names, Steam ids, local paths) in code, logs, tests, docs or commit text. Keep
   `Deterministic`, `PathMap` and the `AI_Assisted_Creation` assembly metadata in both csproj files.
4. **Test installs stay off Default.** Scripts refuse while the game runs, and `install_on_close.ps1` refuses
   `Default` unless `-AllowDefault` is passed.
5. **Versions and docs agree.** A release bumps `plugin/TinkersRevived.csproj`, `patcher/TinkersSatchelUnofficialPatch.csproj`,
   `TinkersRevivedPlugin.Version`, and `manifest.json` together, with a `CHANGELOG.md` entry, and keeps the
   README tables, log lines and "Tested:" lines matching the code and `TESTING.md`.

### Plugin rules (`plugin/`)

6. **A missing asset never breaks the game.** It logs `Art: missing <path>; placeholder used`.
   `plugin/src/AssetPaths.cs` and `tools/asset-paths.txt` hold the same list; `revivetest` checks they match.
7. **Step aside for the original.** If TinkersSatchel brings back its own version (`StepAside` tokens), ours
   stays off and logs that it did.
8. **Revived content is on by default, with a switch.** With `Enabled = false`, Mimic and Rucksack never drop and held
   copies do nothing. The artifact is only on when the lobby turns it on.
9. **The host decides.** Gameplay runs on the host with the host's settings. Every player needs the same
   version, because the plugin adds content the lobby checks. A change to what is registered is a version bump.
10. **Copies stay copies.** Mimic copies can't be scrapped, printed or dropped, vanish when the Mimic goes,
    and never come from scrap, consumables, used-up items or `Exclude`. Turrets and minions don't get Mimics.
11. **Only players' equipment is used up.** Equipment Drones and monsters keep theirs, and equipment that
    changes on use still changes.
12. **A wrong game or TinkersSatchel version is left alone.** That part logs "not applied" and changes nothing.
    Repeat errors are shown once.

### Patcher rules (`patcher/`)

13. **Only TinkersSatchel's hooks are touched.** The hook guard and handler lookup act on its assembly only.
    Other mods' hooks take MonoMod's own path, and their errors pass through with the stack trace.
14. **Nothing on the load path touches Unity**, the handler lookup and rebuild planning included (`patchtest`
    `loadpath` checks this). Never Harmony-patch `TinkersSatchelPlugin.Awake` or `Module.Init*` (they inspect
    `Assembly.GetCallingAssembly`).
15. **The items stay TinkersSatchel's.** Removed-hook replacements only move hooks to the game's current
    methods and run only while the item is installed. Every behaviour or balance tweak has its own setting.
16. **Failures stay contained.** A skipped hook or throwing setup step is logged and later items still load.
    A replacement that throws `RemovedHooks.SwitchOffAfter` (10) times switches off until restart. An item
    with other code next to its removed hook, or with no replacement, is left alone.
17. **Dependencies hold.** `RemovedHookReplacements` turns itself off, with a log line, when
    `ItemSetupIsolation` or `HandlerLookup` is off or left to CompatShield. Unstable Bomb's part also needs
    `SkipOutdatedHooks`; `PackBoxClosedIcon` and `PackBoxGhost` need `RemovedHookReplacements`.
18. **Step aside for CompatShield**, per change, only while its matching setting is on. Two patchers must
    never patch the same method.
19. **Patcher settings agree.** Every key is in `Settings.All` (or `Settings.Numbers`) with the README table's
    default and says who needs it.

## Working rules

- Never commit to `main`. One topic per branch and pull request, linked to its issue. A merge waits for Mentalize's yes.
- Run `tools\run_tests.ps1` before a PR and record the result in `TESTING.md` (or `docs/PATCHER_TESTING.md` for patcher rounds). Contributions follow `CONTRIBUTING.md`.
- A behaviour change in `plugin/` comes with a `tests/revivetest` check that fails without it; a behaviour
  change in `patcher/` comes with a check in the matching `tests/patchtest` mode.

## Reviewing a pull request

- Check the change against the rules above first, then look for bugs. Name the rule a finding breaks, with the file and line.
- Flag a behaviour change with no `revivetest`/`patchtest` check, and any check that was loosened or turned into a SKIP.
- Flag a catch that could swallow another mod's hook error, and a balance change without its own setting.
- Skip style and naming, and problems that were there before the pull request.
