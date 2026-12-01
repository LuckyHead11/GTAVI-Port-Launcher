# ViceLauncher

<p align="center"><img src="logo.png" alt="ViceLauncher" width="120"></p>

A launcher for the public GTA VI PC port projects tracked at
[portwatch-vi.xyz](https://portwatch-vi.xyz), for Windows and Linux. It lists the projects the
tracker carries, scores each one against your hardware, installs only what you pick into a workspace
on the game's drive, and runs it with the flags that project's README documents. Projects the
tracker does not carry can be added as runners, from the shipped catalogue or by hand.

It contains no game files. Every port runs against the copy of the game you already own, linked into
the port's folder rather than copied.

Windows has a WPF interface and can hand a finished install to Windows Defender. Linux has a GTK 4
front end and runs the ports through Proton, found in your Steam install.

![ViceLauncher](screenshots/home.png)

## Contents

[What it does](#what-it-does) · [Install](#install) · [First run](#first-run) ·
[Settings](#settings) · [Where things go](#where-things-go) · [Build from source](#build-from-source) ·
[Linux](#linux) · [Good to know](#good-to-know) · [The board](#the-board) · [Security](#security) ·
[Reporting problems](#reporting-problems) · [Support](#support) · [License](#license)

## What it does

- **Live board.** Reads the tracker's own JSON on start, every hour (or 15/30 minutes, 3 or 6
  hours — your choice), and on Refresh. Offline starts use the cached board.
- **A sortable table.** Every port on one screen with fit, speed, graphics, progress, installed
  version and the space it adds to the disk. Click a header to sort by fit, speed, graphics or
  progress; click a row and its details open underneath, full width.
- **Fit for this PC.** A 0-100 score from your GPU against the project's target, its measured
  fps, stability and story progress. The best match is pinned with **RECOMMENDED**, and each row shows an
  **NVIDIA** and/or **AMD** badge for the cards that project supports.
- **Your card, not a guess.** *Settings → This PC → Graphics card* picks the adapter the fit score is
  worked out for, through a discrete card on a laptop. Ports that accept an adapter are told to use the
  same one when they launch.
- **Your own runners.** Add a runner from the table — repository, branch, install type, executable
  — or take one from the maintained remote list; it installs and launches like any tracked port. A port
  does not have to be on GitHub: a full-repository URL works, and its README comes from the same host.
- **Presets and saves.** Named environment presets and extra arguments per port, one shared save
  folder if you want it, and save export/import with a backup.
- **Checked files.** Release assets are verified against GitHub's published SHA-256 before use, a
  finished install is scanned by Windows Defender when present — the launch exe, the binaries beside
  it and anything placed in the game folder — and the tools window checks the game folder against
  what the install recorded and against a known build (exe size, `.rpf` count, total size).
- **Honest about the unknown.** A port that is brand new to the board and has no launcher recipe
  is marked with a warning triangle and a notice: not officially supported yet, expect issues, wait
  for an update.
- **Speed and graphics up front.** Each card shows the frame rate the project reports and a
  graphics rating from the tracker's render-completeness value, with a plain description of how
  much of the game's look is actually there.
- **Install on demand.** Nothing downloads until you press Install. Each project has a recipe:
  release zip, single exe, `Setup.cmd`, or a Rust build.
- **Queue and repair.** *Install all* works through every listed port that is not installed, one at
  a time. *Repair* re-links game files that went missing without touching the port's own files.
- **A report after every run.** Exit code, duration, the exact command, the environment and the
  last 300 lines go into the output folder, including when you stop the game yourself.
- **Console window.** A detached window shows the port's output in large text with live CPU,
  memory, GPU and GPU-memory graphs. Each graph retracts, the whole panel hides, the window
  can be turned off in Settings, and it stays open when the launcher itself is minimised. Closing it asks before stopping the game.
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
  needs them. Only a missing `winget` asks you to install anything by hand. If a port stops
  because the Visual C++ runtime is missing, the launcher offers to install it (Windows asks for
  permission once), and if you decline, copies the runtime it carries beside the port instead,
  which needs no permission.
- Your own copy of the game.
- **Portable**: the zip contains `portable.txt`; with it, settings, cache, logs and reports live in
  `data\` beside the exe instead of `%LOCALAPPDATA%`.

## First run

1. **Game folder** — press *Find it* to search the drives for `game_scarlett_master.exe`, or browse
   for it yourself. The folder is only ever read.
2. **Ports folder** — where ports install; it must be on the game's drive so files can be linked.

Both can be changed later in Settings.

## Settings

appearance · folders · output folder · check interval and check-on-start
· automatic port updates · automatic app updates · minimise on launch · console window · desktop
notifications · debug logs · this PC (graphics card, VRAM, CPU, RAM, Windows build, free space,
DirectX).

## Where things go

| Path | What |
| --- | --- |
| `%LOCALAPPDATA%\ViceLauncher` (or `data\` in portable mode) | settings, tracker cache, runs |
| `…\logs` | one debug log per launch, last five kept |
| `…\output` | run reports, save exports, shared saves, diagnostics |
| `<game drive>\ViceLauncher\ports\<id>` | `app` (the port), `game` (hardlinks), `archive`, `logs` |

## Build from source

```
git clone https://github.com/LuckyHead11/ViceLauncher
cd ViceLauncher
dotnet build -c Release
dotnet publish -c Release -r win-x64 --self-contained true -o dist\win-x64
```

The Windows installer is built from that folder with Inno Setup.

## Linux

The Linux front end is **lasselian's work**. They designed and wrote it — the GTK 4 port, the
automatic Proton discovery, the Steam Linux Runtime handling, the AppImage and tarball packaging and
the Linux CI — and contributed it as
[PR #12](https://github.com/LuckyHead11/ViceLauncher/pull/12). It is maintained here and kept in
step with the Windows build; the 1.1 features were added on top of their code, not in place of it.

A native Linux front end lives in `linux/vicelauncher/` (Python 3 + GTK 4.10+, no pip packages). It
uses the same `Recipes/*.json` and the same settings and state files as the Windows app, and runs the
Windows ports through **Proton**, which it finds in your Steam install.

```sh
./vicelauncher                 # start it
./vicelauncher --selftest      # self-test (log: ~/.local/share/ViceLauncher/selftest.log)
./vicelauncher --list-protons  # the Proton builds found, and the runtime each one needs
./install-linux.sh             # add ~/.local/bin/vicelauncher, a menu entry and the icon
./install-linux.sh --uninstall # remove those again; --purge also deletes settings and ports
```

You need Python 3 with PyGObject and GTK 4.10 (`sudo dnf install python3-gobject gtk4`,
`sudo apt install python3-gi gir1.2-gtk-4.0` or `sudo pacman -S python-gobject gtk4`), and Steam with
any Proton. Source ports also need `git`, Rust and the MinGW cross-linker, because a port is a Windows
program: it is cross-compiled and then run under Proton. Rust has to come from **rustup**, with the
Windows target added (`rustup target add x86_64-pc-windows-gnu`); a distribution `rust` package alone
cannot build for Windows. **If Rust is missing, the launcher installs it**: it fetches `rustup-init`
from `static.rust-lang.org`, checks the SHA-256 rustup publishes beside it, and installs a minimal
stable toolchain into `~/.cargo` — no root, no change to your shell files, about 200 MB once. The
MinGW cross-linker is the one thing it cannot install for you, because that needs root; the failure
names the exact command for your distribution. Ports that ship a release `.exe` need none of this.

- **Proton detection.** Every Steam library, `compatibilitytools.d` (GE-Proton) and the system tool
  folders are scanned. A folder only counts if it holds a `proton` script plus `toolmanifest.vdf` or a
  bundled Wine; a `proton` command on `PATH` is never used. Each build's Steam Linux Runtime is found
  and used as its container.
- **Per port.** The executable decides how it runs (`MZ` → Proton, ELF or script → native), and
  Options can force either. Each port gets its own prefix in `<port>/compatdata`, arguments that point
  at the game are passed as `Z:\…`, and Stop ends the whole process tree and the port's `wineserver`.
- **Files.** The game tree is linked into the port folder, not copied; a filesystem without hardlinks
  falls back to symlinks. Every downloaded release asset is checked against the SHA-256 GitHub
  publishes for it before anything is unpacked.
- **Portable mode.** Create an empty `portable.txt` beside `vicelauncher` and everything the launcher
  stores — settings, ports, reports and exports — goes to `data/` next to it instead of
  `~/.local/share/ViceLauncher`.
- **DXC on Proton.** Microsoft's `dxcompiler.dll` and `dxil.dll` are cached once and placed into the
  prefix, so helper shaders that need DXC render under Wine.

The Linux front end covers the same features as the Windows build: the Tools window
(launch presets, environment and extra arguments, saves export/import, shader warm-up with Pause and
Stop, game-file check, repair), custom runners, the install queue, an output folder with run
reports, portable mode, failure history, a diagnostics zip and an issue search. Every downloaded
release asset is checked against the SHA-256 GitHub publishes, as on Windows.

The shader warm-up there runs the port's own Windows program through the **same Proton plan as the
launch** — same prefix, same runtime, DXC placed in it — so *Prepare shaders* works on Linux rather
than trying to execute a Windows executable directly.

**What still differs.** The two front ends are not identical yet:

- There is no malware scan on Linux: Windows Defender does not exist there, and the launcher does
  not pretend ClamAV is a substitute. The card shows no "malware check" block on Linux.
- ViceLauncher on Linux never replaces itself. A newer release shows its notes and the command to
  update the checkout or replace the AppImage; the Windows build runs its own installer.
- The Windows build uses WPF; Linux uses GTK 4, so window chrome, colours and some layout details
  are the same design rather than the same code.
- Linux writes its settings under `~/.local/share/ViceLauncher` (or `data/` in portable mode);
  a Windows install can be copied over, but the two are not synced automatically.

### Build Linux packages

```sh
./scripts/build-linux.sh --fetch-appimagetool
```

That writes `ViceLauncher-<version>-linux-x86_64.AppImage`, `…-linux-x86_64.tar.gz` and
`…-SHA256SUMS.txt` into `dist/`. `.github/workflows/linux.yml` runs the self-test and a GTK 4 smoke
test on pushes and pull requests, and attaches the packages when a GitHub Release is published.

## Good to know

- Ports are third-party projects and get taken down; the launcher keeps the release it already
  downloaded, so a reinstall does not need GitHub.
- Hardlinks share the file record: a port that rewrites an existing game file would reach the
  original. The app detects and names any file that changed.
- The Windows interface is WPF; Linux has its own GTK 4 front end.

## The Vice Board

An optional, anonymous board — the Vice Board — at <https://luckyhead11.github.io/ViceLauncher>: how many people have the
launcher open, how many are inside each port, and what the people who ran a port said about it.
The page is static (`site/`), the numbers behind it are a small Python service (`board/`).

Sharing is a choice, asked once. The prompt says exactly what would be sent — the CPU, RAM and
GPU, the port, how far the build got, and how it ran — and what never is: your name or account,
your game folder, your saves, your logs. Saying no is final, including after updates. The full
list, field by field with an example request, is on the board's privacy page, and the same page
is linked from the second prompt.

Turning it off: **Settings → Share anonymous counts and reviews with the board**. The launcher
works exactly as before either way, and nothing about it waits on the network.

## Security

This launcher installs and runs software other people wrote. That is the risk, and it is worth being
plain about what the app does and does not do about it.

**Before anything runs**

- Every release asset is compared against the size and SHA-256 digest GitHub publishes for it
  **before** anything is unpacked. A stale cached copy is downloaded once more; a file that still
  does not match is deleted and the install stops. Ports installed from source are cloned with git,
  which verifies every object it fetches.
- The launcher's own update, and the rustup fallback it may use to install Rust, are verified the
  same way.
- On Windows, a finished install is handed to Windows Defender when it is available, and the card
  says per file what was checked. A reported threat warns and tells you to uninstall.
  **Linux has no equivalent:** no Defender, no scan, no clean/threat verdict.

**Your game folder**

- Game files are **hardlinked** into the port's folder, never copied and never rewritten. Links are
  refused across filesystems and for protected system folders.
- A link *is* the file, so the launcher cannot stop a port that writes through one. Instead it
  records a snapshot at install and compares it on every launch, naming any file that changed.
- The ports folder cannot be set to the game folder, to a folder containing it, or to a drive root,
  and the uninstaller refuses to delete it under those conditions. On Linux it only removes port
  subfolders that hold a `state.json`.

**What it never does**

- No analytics, no telemetry, no account, no phone-home. The hosts it talks to are `portwatch-vi.xyz`
  (the public port list), `api.github.com` and `raw.githubusercontent.com` (releases, updates and the
  runner catalogue), `static.rust-lang.org` (only if it has to install Rust) and whatever cargo and
  winget contact for a source build.
- Nothing is sent anywhere by itself. A crash or a failed install is prepared as text on your PC and
  opened in your browser for you to read, edit and submit. The diagnostics zip is written locally,
  with your user name and paths replaced.
- It does not run as administrator: the installer installs per user, and only the toolchain step may
  ask to elevate.

**What you should do anyway**

- Read a port's repository before installing it, and prefer the ones whose source is public.
- Keep a separate copy of your game and a backup of your saves. These are third-party programs, and
  no launcher makes running them safe.
- On Linux, treat the first installs as new software: there is no malware scan there, and that front
  end is newer than the Windows one.

## Reporting problems

An install or launch that fails opens a dialog that can file a GitHub issue for you, with local
paths replaced by placeholders — nothing is sent until you press submit. **Search issues** opens a
GitHub search for the same error first, and **Save diagnostics** writes a zip with the report, the
launcher log and the port's logs into the output folder.

A crash inside a port is recognised as that port's problem: the dialog says so, explains the exit
code, shows the last output and offers the port's own page, not a launcher issue. When the stack
names a module, that module is named in the message; when the port's own crash handler left a
minidump, its path is quoted. That file is the most useful thing to attach to the port's tracker.
The same applies to rate limits, removed repositories, blocked downloads and missing build tools.

For anything else, run the app, reproduce it, then open the newest file in **Settings → Debug logs
→ Open**. It records the version, your hardware, the tracker result, every update check, the
install output and the port's console, one file per launch.

**Suggest** opens GitHub's issue form with your title and text and the `enhancement` label already
filled in, titled `[Suggestion]` so it lands in one place. Nothing is posted until you press submit.

## Support

If it has done well for you, a star on the repository helps other people find it. The app asks once,
after a run long enough to count as a real one; **Star on GitHub** in the corner of the window stays
there for after that.

## License

[Apache License 2.0](LICENSE). You can use it, change it, publish your own version of it and sell
it, as long as you keep the copyright and licence notices and state what you changed. You cannot
take it unchanged and present it as your own work.

