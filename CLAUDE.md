# TinkersSatchel Unofficial Patch

A BepInEx 5 preloader patcher for Risk of Rain 2 by Mentalize. It lets the deprecated TinkersSatchel 6.0.1 finish
loading on game 1.5.x and moves seven items' hooks to the methods the game uses now. Every player in multiplayer
needs it. `README.md` is the promise to players, `CONTRIBUTING.md` the contribution rules, `TESTING.md` the log.

## Parts

- `src/Preloader.cs` (entry, `Plan` with settings, dependencies and step-aside), `src/Settings.cs`.
- One file per change; `src/ItemRebuild.cs` and `src/RemovedHooks.cs` hold the removed-hook replacements.
- `tests/patchtest`: offline checks, one mode per change plus stepaside, settings, loadpath and census.

## Commands

- Build: `dotnet build -c Release` (override the mod manager profile with `-p:RoR2Profile=...`).
- Tests: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\run_tests.ps1` (`-Detailed` shows all).
  Exit 0 means no FAIL. A SKIP is a real DLL that isn't installed; compare the count with the last run.
- `tools\install_on_close.ps1` and `set_items_on_close.ps1` write into a profile. Run them only when asked.

## Rules for every change

1. **None of TinkersSatchel is in here.** Its members are named as strings. Extra references are MonoMod's
   RuntimeDetour and `UnityEngine.CoreModule` (play time). No code, art or files from it, the game or other mods.
2. **Only our own settings file is written**, `Mentalize.TinkersSatchelUnofficialPatch.cfg`. No network requests.
   Items are turned on in TinkersSatchel's own config, never by the patch DLL.
3. **Only TinkersSatchel's hooks are touched.** The hook guard and handler lookup act on its assembly only.
   Other mods' hooks take MonoMod's own path, and their errors pass through with the stack trace.
4. **Nothing on the load path touches Unity**, the handler lookup and rebuild planning included (`loadpath`).
5. **The items stay TinkersSatchel's.** A replacement only moves a hook to the game's current method and runs
   only while its item is installed. The one number changed is Wrangler's recharge, behind its own setting.
6. **Failures stay contained.** A skipped hook or a throwing setup step is logged and later items still load. A
   replacement that throws `RemovedHooks.SwitchOffAfter` (10) times switches off until restart. An item with
   other code next to its removed hook, or with no replacement, is left alone.
7. **Dependencies hold.** `RemovedHookReplacements` turns itself off, with a log line, when `ItemSetupIsolation`
   or `HandlerLookup` is off or left to CompatShield. Unstable Bomb's part also needs `SkipOutdatedHooks`.
8. **Step aside for CompatShield**, per change, only while its matching setting is on. Two patchers must never
   patch the same method.
9. **Settings and versions agree.** Every key is in `Settings.All` with the README table's default
   (`HeadsetNoInventory` off) and says who needs it. Our version matches in `manifest.json`, the csproj, the top
   `CHANGELOG.md` entry and the README's status line.
10. **No personal values** (names, Steam ids, local paths) in code, logs, tests, docs or commit text.

## Working rules

- Never commit to the default branch. A merge waits for Mentalize's yes.
- Run the tests before a PR and add the result to `TESTING.md`. Contributions follow `CONTRIBUTING.md`.
- A behaviour change comes with a check in the matching `tests/patchtest` mode.
- README log lines and "Tested:" lines must match the code and `TESTING.md`.

## Reviewing a pull request

- Check the rules above first, then look for bugs. Name the rule, the file and the line.
- Flag a behaviour change without a check in `tests/patchtest`, and a check that was loosened to pass.
- Flag a catch that could swallow another mod's hook error, and a balance change without its own setting.
- Skip style, naming and problems that were there before the pull request.
