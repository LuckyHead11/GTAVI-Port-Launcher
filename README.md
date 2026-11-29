# ViceLauncher

<p align="center"><img src="logo.png" alt="ViceLauncher" width="120"></p>

> **This project contains no GTA VI files, executables or assets.** It is only a launcher: it
> starts copies of the game and third-party projects that you already have on your own PC.
> Nothing from the game is bundled, downloaded or redistributed.
>
> **Not affiliated with Rockstar Games or Take-Two Interactive.** Grand Theft Auto, GTA VI and
> related marks belong to their owners.

A Windows launcher for the public GTA VI PC port projects tracked at
[portwatch-vi.xyz](https://portwatch-vi.xyz). It lists every live project, scores each one
for your hardware, installs only what you pick into an isolated workspace, and runs it with
the flags that project's README documents.

![ViceLauncher](screenshots/home.png)

## What it does

- **Live board.** Reads the tracker's own JSON on start, every hour (or 15/30 minutes, 3 or 6
  hours — your choice), and on Refresh. Offline starts use the cached board.
- **A sortable table.** Every port on one screen with fit, speed, graphics, progress, installed
  version and the space it adds to the disk. Click a header to sort by fit, speed, graphics or
  progress; click a row and its details open underneath, full width.
- **Fit for this PC.** A 0–100 score from your GPU against the project's target, its measured
  fps, stability and story progress. The best match is pinned with **RECOMMENDED**, and each row shows an
  **NVIDIA** and/or **AMD** badge for the cards that project supports.
- **Honest about the unknown.** A port that is brand new to the board and has no launcher recipe
  is marked with a warning triangle and a notice: not officially supported yet, expect issues, wait
  for an update.
- **Speed and graphics up front.** Each card shows the frame rate the project reports and a
  graphics rating from the tracker's render-completeness value, with a plain description of how
  much of the game's look is actually there.
- **Install on demand.** Nothing downloads until you press Install. Each project has a recipe:
  release zip, single exe, `Setup.cmd`, or a Rust build.
- **Console window.** A detached window shows the port's output in large text with live CPU,
  memory, GPU and GPU-memory graphs. Each graph retracts, the whole panel hides, and the window
  can be turned off in Settings. Closing it asks before stopping the game.
- **Update checks.** Each installed port is compared with its own repository; an **UPDATE** tag,
  an amber dot and **Open release** / **Update now** appear when it is behind. Rows show the
  installed version.
- **Updates itself.** Release notes in a dialog, download with a SHA-256 check, silent install,
  automatic restart. Optional fully automatic mode.
- **Your game folder stays yours.** Ports run from a workspace of hardlinks, and the launcher
  records every game file's size and timestamp and reports any that changed.
- **Uninstall** removes the workspace, the downloaded release and the port's saves, and says so
  when it is done. The Windows uninstaller offers to delete settings and workspaces too.

![Console window](screenshots/console.png)

## Install

Download the installer or the portable zip from **Releases**.

- Windows 10/11 x64. The app is self-contained.
- `git`, Rust, MinGW and the Visual C++ runtime are installed by the launcher when a project
  needs them. Only a missing `winget` asks you to install anything by hand.
- Your own copy of the game.

## First run

1. **Game folder** — the folder holding `game_scarlett_master.exe`. It is only ever read.
2. **Ports folder** — where ports install; it must be on the game's drive so files can be linked.

Both can be changed later in Settings.

## Settings

Appearance · folders · check interval and check-on-start · automatic port updates · automatic
app updates · minimise on launch · console window · desktop notifications · debug logs · detected
hardware.

## Where things go

| Path | What |
| --- | --- |
| `%LOCALAPPDATA%\ViceLauncher` | settings, tracker cache, self-test log |
| `%LOCALAPPDATA%\ViceLauncher\logs` | one debug log per launch, last five kept |
| `<game drive>\ViceLauncher\ports\<id>` | `app` (the port), `game` (hardlinks), `archive`, `logs` |

## Build from source

```
git clone https://github.com/LuckyHead11/ViceLauncher
cd ViceLauncher
dotnet build -c Release
dotnet publish -c Release -r win-x64 --self-contained true -o dist\win-x64
```

The Windows installer is built from that folder with Inno Setup.

## Good to know

- Ports are third-party projects and get taken down; the launcher keeps the release it already
  downloaded, so a reinstall does not need GitHub.
- Hardlinks share the file record: a port that rewrites an existing game file would reach the
  original. The app detects and names any file that changed.
- Windows only: the interface is WPF.

## License

[Apache License 2.0](LICENSE). You can use it, change it, publish your own version of it and sell
it, as long as you keep the copyright and licence notices and state what you changed. You cannot
take it unchanged and present it as your own work.

## Reporting problems

An install or launch that fails opens a dialog that can file a GitHub issue for you, with local
paths replaced by placeholders — nothing is sent until you press submit.

A crash inside a port is recognised as that port's problem: the dialog says so, explains the exit
code, shows the last output and offers the port's own page, not a launcher issue.

For anything else, run the app, reproduce it, then open the newest file in **Settings → Debug logs
→ Open**. It records the version, your hardware, the tracker result, every update check, the
install output and the port's console, one file per launch.
