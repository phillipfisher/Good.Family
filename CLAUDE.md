# Claude Code: start here

Good Family is a working app with released test builds, not a scaffold. Protect the people already using it.

1. Read [AGENTS.md](AGENTS.md), then [docs/STATUS.md](docs/STATUS.md) for what is done, tested and open. Read the other documents that your task touches.
2. Read the [Good.Games](https://github.com/phillipfisher/Good.Games) reference: its CLAUDE.md, AGENTS.md and the standards for your task. Note the exact commit and VERSION at the start, use that one throughout, and name it in your report.
3. If the packages, catalog or shared storage are involved, read the current code of [Good.Frame](https://github.com/phillipfisher/Good.Frame) too. Check real APIs and versions; do not work from memory.
4. Finish the task with tests, run the checks below, and update STATUS.md with what was really tested. Say plainly what was not.
5. Commit to `main` and push; no branches or pull requests. When the app changed and the checks pass, start the iOS TestFlight action. Public store releases, package publishing and signing changes need the owner's explicit request.

Good.Games, Good.Frame and the games are read-only from here unless the owner assigns them. Report changes they need instead of making them.

## Checks

```bash
dotnet test --project tests/Good.Family.Core.Tests      # also .Storage.Tests and .Client.Tests
bash eng/sync-catalog.sh --check
python3 .github/scripts/good-games/test_capture.py      # Screenshot Maker, without a Mac
dotnet build src/Good.Family.App -f net11.0-android     # also net11.0-ios and, on Windows, net11.0-windows10.0.19041.0
```

CI also runs Good.Frame's tests against the packages built from the change.
