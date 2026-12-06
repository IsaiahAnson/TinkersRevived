# Contributing to TinkersSatchel Unofficial Patch

This patch is a one-person project by Isaiah Anson (Mentalize). Contributions are welcome under the rules below. A license hasn't been chosen yet (see the README); until one is, nobody else may publish a copy or a changed version of this patch.

- **Bug reports** are welcome as issues. Say your game version and your TinkersSatchel version, and attach `BepInEx/LogOutput.log`. Report problems with this patch here, not to ThinkInvis.
- **Code or text from anyone else:** ask in an issue first. I only take it after we agree in writing (an issue or PR comment is enough).
- **If I accept your contribution,** you confirm that you made it yourself or have the right to give it, and you give Isaiah Anson (Mentalize) a free, permanent, irrevocable, worldwide, non-exclusive right to use, change, publish and license it as part of this patch, under any license chosen now or later. You keep your own copyright. You'll be credited in the changelog unless you ask not to be.
- **Don't submit** TinkersSatchel's code or art, game files, files from other authors' mods, or anything you can't give that right to.
- **AI tools:** if you used one, say which and for what in the PR. This patch's own code is written with Claude (see the README).

## Checks before a PR

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\run_tests.ps1
```

It builds the patch and the offline checks in `tests\patchtest` and runs every mode. It needs a mod manager profile with BepInExPack, and the game's `Managed` folder, for the references; checks on a real DLL that isn't installed print SKIP. Add the result to `TESTING.md`.
