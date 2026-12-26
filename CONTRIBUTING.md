# Contributing to Tinkers Revived

Tinkers Revived (both the plugin and its TinkersSatchel compatibility patcher) is a one-person project by Isaiah Anson (Mentalize). Contributions are welcome under the rules below. All rights are reserved; download and play are permitted under [LICENSE](LICENSE).

- **Bug reports** are welcome as issues. Say your game version, TinkersSatchel version, and Tinkers Revived version, and attach `BepInEx/LogOutput.log`. Report problems here, not to ThinkInvis.
- **Code or text from anyone else:** ask in an issue first. I only take it after we agree in writing (an issue or PR comment is enough).
- **If I accept your contribution,** you confirm that you made it yourself or have the right to give it, and you give Isaiah Anson (Mentalize) a free, permanent, irrevocable, worldwide, non-exclusive right to use, change, publish and license it as part of this project, under any license chosen now or later. You keep your own copyright. You'll be credited in the changelog unless you ask not to be.
- **Don't submit** TinkersSatchel's code or art, game files, files from other authors' mods, or anything you can't give that right to.
- **AI tools:** if you used one, say which and for what in the PR. This project's own code is written with AI assistance (see the README).

## Checks before a PR

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\run_tests.ps1
```

It builds the plugin, the patcher, and both offline check suites (`tests\revivetest` and `tests\patchtest`), and runs every mode. It needs a mod manager profile with BepInExPack, R2API and TinkersSatchel, and the game's `Managed` folder, for the references; checks on a real DLL or optional Python package that isn't installed print SKIP. Add the result to `TESTING.md`.
