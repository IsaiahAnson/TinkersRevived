# Testing log

Offline checks: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\run_tests.ps1`.

Live rounds: solo on the `Revived Test` profile first, then one multiplayer round with a friend when a batch goes to Default. Each round has a checklist issue; results are logged here.

## Test profile and install

Both scripts refuse to run while the game is open or from inside the Claude desktop package, so start them with `Invoke-CimMethod Win32_Process Create`. Each logs to `dist\install.log` and ends with `RESULT ok` or `RESULT failed: <why>`. `-DryRun` checks and lists without changing anything.

- `tools\make_test_profile.ps1`: copies the Default profile to `Revived Test`. `-Refresh` mirrors Default's plugins, patchers, config and `mods.yml` into an existing `Revived Test`, keeping Tinkers Revived's folder and config.
- `tools\install_on_close.ps1 -ProfileName "Revived Test" [-DebugLog]`: waits for the game to close, then copies the built DLL, `manifest.json`, `README.md` and `CHANGELOG.md` to `BepInEx\plugins\Mentalize-TinkersRevived`. `-DebugLog` turns on `DebugLog` in that profile's config. It refuses Default unless `-AllowDefault` is passed.
