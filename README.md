# ViceLauncher

> **This project contains no GTA VI files, executables or assets.**
> It is only a launcher. It starts copies of the game and of third-party projects that
> you already have on your own PC — nothing from the game is bundled, downloaded,
> redistributed or unlocked here. Point it at your own installation; it never writes to it.
>
> **Not affiliated with Rockstar Games or Take-Two Interactive.** Grand Theft Auto, GTA VI
> and related marks belong to their owners. This is an unofficial community tool, and the
> ports it lists are independent third-party projects.

A desktop launcher for the unofficial GTA VI PC port projects tracked at
[portwatch-vi.xyz](https://portwatch-vi.xyz). It reads the tracker's own data feed,
ranks every public project against **your** hardware, installs only what you pick, and
starts it with the flags that project documents.

Windows 10/11 x64 · WPF on .NET 6 · no third-party libraries.

---

## Contents

- [What it does](#what-it-does)
- [How a port is scored](#how-a-port-is-scored)
- [Install](#install)
- [First run](#first-run)
- [The window](#the-window)
- [Settings](#settings)
- [Where it puts things](#where-it-puts-things)
- [How an install works](#how-an-install-works)
- [Flags](#flags)
- [Adding a port](#adding-a-port)
- [Automatic checks and notifications](#automatic-checks-and-notifications)
- [Network requests](#network-requests)
- [Build from source](#build-from-source)
- [Self-test](#self-test)
- [Troubleshooting](#troubleshooting)
- [Good to know](#good-to-know)

---

## What it does

- **Reads the tracker directly.** It downloads `data/tracker.json` from PortWatch VI —
  the same file the website renders — so the list is whatever the community board says
  today, without scraping a page.
- **Lists every live project.** Each effort that still has a public repository and has
  not been taken down appears, watchlist included. Projects whose repository is gone are
  dropped rather than shown as broken rows.
- **Ranks them for your PC.** Every row carries a 0–100 fit score built from your
  graphics card, that project's stated GPU target and its measured frame rate. The best
  match is pinned to the top of the list with a **BEST** tag.
- **Shows what you are actually getting.** Progress toward a finished port, the estimated
  picture quality in plain words, measured fps, how far into the story the build reaches,
  and a pros/cons list taken from the tracker's highlights and blockers.
- **Installs on demand.** Nothing is downloaded until you press Install on a specific
  project. Each project has a recipe: release zip, single executable, `Setup.cmd`, or a
  local build.
- **Keeps your game folder read-only.** Ports run from a workspace that holds hardlinks
  to your game files, so saves, logs and caches land in the workspace. The launcher
  records the size and timestamp of every game file and reports any that changed.
- **Starts the game.** Launch runs the port with the options you ticked, writes the output
  to a log, and stops the whole process tree when you press Stop.
- **Tells you when a port is out of date.** Every check compares each installed port with its
  own repository: an **UPDATE** tag appears on the row, the dot turns amber, and the card
  offers **Open release** and **Update now** (a git pull and rebuild, or a fresh release).
- **Updates itself.** On start and on every check it looks at this repository's latest
  release; when there is a newer one, a button appears in the header, the release notes are
  shown, and **Update and restart** downloads the installer, applies it and relaunches.
- **Uninstalls cleanly.** One button removes the workspace, the downloaded release and the
  port's saves. Your GTA VI folder is never part of that.

## How a port is scored

Two different numbers, both shown in the app.

**Progress toward a finished port (0–100%).** This is the tracker's own score, computed
with the same model the site uses (`scoring.js`): a ladder from groundwork to Playable
worth the first 50%, then four tracks worth the other 50% — story progress (35%),
rendering (25%), performance as average fps ÷ 30 (20%) and stability (20%). A score of
100 means the whole game can be finished, looking like the console, at 30 fps, without
crashing.

**Fit for your rig (0–100).** This one is the launcher's, and it answers a different
question: how well would *this* build behave on *this* machine?

| Input | Weight | What it means |
| --- | ---: | --- |
| GPU target match | 45% | 100 when the project lists your vendor, 25 when it lists only the other one, 60 when it lists none |
| Frame rate | 30% | measured fps ÷ 30, so 30 fps and above is full marks |
| Stability | 15% | the tracker's stability rating, 0 to 1 |
| Story progress | 10% | a build that plays further is worth more than one that idles in a menu |

So an AMD-only build on an NVIDIA card scores low even when its progress percentage is
high — which is the point. A project with no playable build scores 0 rather than a
flattering guess. The score is a heuristic from published numbers, not a benchmark of
your machine.

## Install

**Windows installer** — download `PortWatchVI-Setup-*.exe` from the Releases tab and run
it. It installs per user (no administrator prompt) to
`%LOCALAPPDATA%\Programs\PortWatchVI`, adds Start Menu and desktop shortcuts, and registers
an uninstaller in Apps & features.

**Portable** — the release also ships a zip of the same build; extract it anywhere and run
`ViceLauncher.exe`.

**Requirements**

- Windows 10 or 11, x64.
- The installer is self-contained; running from source needs the .NET 6 SDK.
- `git` on `PATH` for the projects that build from source, and Rust from rustup. If Visual
  Studio's C++ workload is not installed, the launcher builds with Rust's GNU toolchain and
  MinGW instead, which need no administrator rights.
- Your own copy of the game. The launcher ships no game files, keys or binaries.

## First run

1. Press **Settings** and choose your GTA VI folder. The window scans it and reports what
   it found (`game_scarlett_master.exe`, the number of `.rpf` archives, file count, size).
2. Close Settings. The tracker is checked on start; the list fills with live projects,
   best fit first.
3. Pick a project, read its card, press **Install**. Watch the status line: fetching,
   extracting, linking, building, ready.
4. Press **Launch**. Options are applied at launch; tick the ones you want first.

## The window

- **Header** — the mark, the current check state (`checked just now`, with a progress bar
  while a check runs), Settings and Refresh.
- **Left rail** — every live project: rank, name, fit, fps, progress percentage, a
  **BEST** tag on the top match, and a dot that turns green when installed or red when the
  last attempt failed.
- **Detail** — the verdict card (fit, why, progress bar, facts), the project summary,
  PROS and CONS, the setup block with Install/Launch/Stop/Uninstall and a collapsible log,
  then the option checkboxes and the recipe's notes.
- **Status bar** — what just happened, the last check time, and the count of live ports.

## Settings

| Section | What it controls |
| --- | --- |
| Appearance | Dark or light theme, applied immediately |
| Game folder | The folder holding your GTA VI install, plus its scan results |
| Workspace | Opens the folder where ports are installed |
| Updates | Check the tracker every hour, and a **Check now** button |
| Notifications | A desktop notification when a newly listed port fits this PC well |
| This PC | The detected GPU, VRAM, CPU, RAM and OS the fit scores are based on |

Settings are saved as you change them; there is no Save button to forget.

## Where it puts things

| Path | What |
| --- | --- |
| `%LOCALAPPDATA%\ViceLauncher\settings.json` | folder, theme, checks, notifications, known ports, selected port |
| `%LOCALAPPDATA%\ViceLauncher\cache\tracker.json` | the last tracker download |
| `%LOCALAPPDATA%\ViceLauncher\selftest.log` | the result of `--selftest` |
| `<game volume>\ViceLauncher\ports\<id>\game` | hardlinks of your game tree, plus the port exe when it must sit beside the game exe |
| `<game volume>\ViceLauncher\ports\<id>\app` | the project's own files, or its source checkout |
| `<game volume>\ViceLauncher\ports\<id>\archive` | the downloaded release, kept so a reinstall survives a takedown |
| `<game volume>\ViceLauncher\ports\<id>\logs` | launch output |
| `<game volume>\ViceLauncher\ports\<id>\state.json` | phase, executable, game-folder snapshot |

The workspace sits on the game's volume because hardlinks cannot cross volumes. If you
point the launcher at a folder on another drive, existing installs are marked
`NotInstalled`; the next install re-links them, which takes seconds.

## How an install works

1. **Link** — the game tree is mirrored into the workspace with hardlinks: same files, no
   extra disk, and the originals stay untouched. Paths a recipe marks writable are copied.
2. **Fetch** — a release asset from GitHub, or a shallow `git clone` when the project
   ships no release.
3. **Prepare** — `cargo build --release`, `Setup.cmd`, or nothing, depending on the recipe.
4. **Verify** — the recorded size and timestamp of every game file are re-checked, so an
   installer that wrote through a link is named instead of ignored.

Each step reports a phase, a percentage when the size is known, and a detail line. Cancel
stops the child process tree; Retry starts from a clean state.

## Flags

Three sources, merged, with the recipe winning on conflicts:

1. The recipe's curated options, with a human-written description.
2. The project's README, for lines that list an option (`--rt   enable ray tracing`).
3. The built executable, when it answers `--help`.

Options come in three kinds: a plain switch, a flag with a value, and a flag with an inline
value (`--set KEY={value}`). Ticked options are persisted per port, and environment
variables are supported for projects that read them.

## Adding a port

Add `Recipes/<tracker-id>.json`. The id is the `id` field in the tracker data;
the shape is in `Model/Recipe.cs`.

```json
{
  "id": "example",
  "repo": "owner/repo",
  "branch": "main",
  "source": { "type": "release", "asset": "*-windows-x64.zip", "dest": "app" },
  "prep": { "type": "none" },
  "run": { "exe": "app\\Example.exe", "args": "play \"{game}\"", "workingDir": "app" },
  "flags": [
    { "key": "--monitor", "label": "--monitor", "desc": "Live performance monitor.", "kind": "Switch" }
  ],
  "writable": ["*.log", "Saves/**"],
  "notes": "Anything worth showing under the options."
}
```

- `source.type`: `release` (latest GitHub release, asset glob) or `git` (shallow clone).
- `prep.type`: `none`, `cargo`, or `setup-cmd`.
- `run.args`: the command line; `{game}` is the game folder, `{gameExe}` the detected game
  executable, `{port}` the port's workspace. Quote the tokens in the template.
- `writable`: globs copied instead of linked, for files a project rewrites.

Anything without a recipe falls back to the generic one: clone it and open the folder.

## Automatic checks and notifications- The tracker is checked **on every start** and **every hour** while the window is open.
  The header shows a progress bar while a check runs and `checked 12 min ago` after it.
- The last good response is cached, so an offline start still shows the board, marked
  `offline`.
- New ports are detected by comparing ids with the previous check. If a new one scores
  fit ≥ 70 for this machine, a desktop notification names it with its fit and fps. The
  first check after a fresh install only records the baseline, never notifies about it.
- Notifications can be switched off in Settings; the tray icon stays available.

## Network requests

The launcher talks to three hosts and nothing else:

| Host | Why |
| --- | --- |
| `portwatch-vi.xyz` | the tracker data file |
| `api.github.com` | release metadata for the project you install |
| `github.com` / `raw.githubusercontent.com` | the release file itself, source clones, project READMEs |

No telemetry, no analytics, no account, no upload.

## Build from source

```
git clone https://github.com/LuckyHead11/ViceLauncher
cd ViceLauncher
dotnet build -c Release
bin/Release/net6.0-windows/ViceLauncher.exe
```

Self-contained publish (what the installer ships):

```
dotnet publish -c Release -r win-x64 --self-contained true -o dist\win-x64
```

The Windows installer is built from that folder with Inno Setup (`PrivilegesRequired=lowest`,
installs to `%LOCALAPPDATA%\Programs\PortWatchVI`).

## Self-test

```
ViceLauncher.exe --selftest
```

Runs without a window and writes `%LOCALAPPDATA%\ViceLauncher\selftest.log`. It covers tracker
parsing and filtering, the scoring model, rig fit, glob matching, hardlinking and
write-through detection, README flag scanning, argv construction, and that every shipped
recipe loads. Exit code 0 means everything passed.

## When a port does not start

The launcher does the recovery itself, and logs what it did:

- **First-run questions.** Some builds ask on the console ("download DLSS now? [Y/n]"). The
  launcher closes the child's input immediately, so the default answer is used instead of
  waiting forever behind a prompt nobody can see.
- **A moved or renamed binary.** If the recipe's path is missing, the engine or play executable
  is picked out of the port folder and used.
- **A rejected command.** A build that answers `unrecognized subcommand` is retried against its
  engine binary with `run "<game exe>" --execute`.
- **A missing toolchain.** With Rust but no C++ workload, builds switch to Rust's GNU toolchain
  and MinGW automatically — both install per user, no administrator rights. Only a missing Rust
  is a hard stop.
- **A setup script that pins MSVC.** The port's own copy of the script is patched to build the
  GNU target when that is what the machine can do.
- **Evidence.** Every install and launch writes a log under the port's `logs` folder, and the
  log drawer in the window has a Copy button.

## Troubleshooting

| Symptom | What to do |
| --- | --- |
| Nothing visible for a minute after Launch | Shader pipelines compile on first run; the status line says Starting… until the game window exists, then shows its title |
| A build sits on a question | The launcher already closes its input; if a build still waits, add a `stdin` answer to its recipe |
| "This port builds from source, and this PC is missing part of the toolchain" | Press the install button in that banner, approve the Windows prompt, then Retry install |
| "This project or its latest release is gone" | These repositories get removed; the launcher keeps the release it already downloaded in `archive`, and Retry uses it |
| "cargo is not on PATH" | Install Rust (rustup.rs) with the MSVC target and restart the launcher |
| "The workspace has to sit on the game's volume" | The workspace follows the game folder; move the game folder or clear `workspaceRoot` in `settings.json` |
| "Could not find the game executable" | Point Settings at the folder that directly holds the game files, not its parent |
| Cancel left a port half-installed | Press Install again; the game tree is re-linked and a broken checkout is cleared |
| The window says "offline" | The cached board is shown; Refresh retries |
| No notification appeared | Windows notifications may be off for the app, or the new port's fit is below 70 |

## Good to know

- The launcher never writes inside your game folder. Hardlinks share the file record, so a
  project that rewrites an existing game file would reach the original; the app detects and
  names any file that changed and re-baselines after reporting it once.
- Everything the app stores lives under `%LOCALAPPDATA%\ViceLauncher` and the workspace folder.
  Deleting those two folders resets it completely.
- The ports themselves are third-party projects with their own licences. This repository
  contains only the launcher.
