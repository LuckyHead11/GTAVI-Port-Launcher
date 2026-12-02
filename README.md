# ViceLauncher

<p align="center"><img src="logo.png" alt="ViceLauncher" width="120"></p>

A launcher for the public GTA VI PC port projects, for Windows and Linux. It lists the builds the
trackers carry, scores each one against your hardware, installs only what you pick into a workspace
on the game's drive, and runs it with the flags that project's own documentation gives. Projects no
tracker carries can be added as runners, from the shipped catalogue or by hand.

It contains no game files. Every port runs against the copy of the game you already own, linked into
the port's folder rather than copied.

Windows has a WPF interface; Linux has a GTK 4 front end that runs the same ports through Proton. Both
read the same `Recipes/*.json`, settings and state files.

![ViceLauncher](screenshots/app.png)

## Contents

[What's new](#whats-new) - [Install](#install) - [First run](#first-run) -
[Settings](#settings) - [Where things go](#where-things-go) - [Sources and scoring](#sources-and-scoring) -
[The Vice Board](#the-vice-board) - [Build from source](#build-from-source) - [Linux](#linux) -
[Security](#security) - [Reporting problems](#reporting-problems) - [Support](#support) -
[License](#license)

## What's new

### 2.1.0 (unreleased)

Prepared, not published.

- **Native Linux builds are first-class.** VKtory and VIctory xmem are listed as native Linux ports
  with a NATIVE LINUX badge and a Linux fit floor (92 and 96); they are visible on Windows too,
  marked Linux only, and cannot be installed there.
- **Linux packages and an uninstaller.** Every Linux release carries an AppImage, `.tar.gz`, `.zip`,
  `.deb` and `.rpm`, and the tarball/zip ship `uninstall-linux.sh` (`--purge` removes settings and
  ports).
- **Build tools install themselves.** git is installed through one password prompt when a source
  build needs it; the MinGW cross-linker is unpacked into the user's home (no root, nothing written
  to a small SteamOS root partition); Rust still comes from rustup.
- **NUKED ports.** Every build's repository is checked in the background (cached for a day). A gone
  repository is marked with a ☣ NUKED chip: its download is refused, but a copy already installed
  keeps launching. The card points at Tools, where the link can be changed, or at waiting for an
  update.
- **Repository links live in Tools.** A listed port can point at another copy (owner/name or a full
  URL) from **Tools > REPOSITORY**, applied to the clone, the card and update checks.
- **New ports.** Mandy (Leonida Continued) for Windows and Linux; Vice-Tay and VIctory-NVIDIA now
  clone from their gtahub mirrors after the GitHub originals were taken down.
- **Build Watch only, on a fresh install.** PortWatch and vi.hails.app start switched off and can be
  turned on in the source row.
- **Linux rail fix.** The `COLS` crash that emptied the Linux port list is gone; the window title
  carries the version so a report names its build.

- **NUKED ports.** Every build's repository is checked in the background (the answer is cached
  for a day). A repository that is gone is marked with a ☣ NUKED chip: its download is refused,
  but a copy already installed keeps launching. The card says the link can be changed with
  Change link, or the port can be waited out until it is updated.

- **VIctory-NVIDIA installs again.** Its GitHub repository was taken down. The recipe now installs
  the release asset from the read-only mirror at
  <https://git.gtahub.st/github/trustno1-coder--VIctory-NVIDIA>, verifies its SHA-256, and the card's
  Repository button opens that mirror instead of a dead GitHub link.
- **Ports whose repository is just `github.com` are gone.** A build with no repository of its own is
  listed only when the launcher hosts a recipe for it (Whiplash); a bare `github.com` entry no longer
  produces an empty row.

### 2.0.2

- **The Linux port list works again.** The rail's row widget still asked for a column width
  constant that the new rail had dropped, so on a machine with any ports cached the list failed with
  `name 'COLS' is not defined` and showed "Nothing to list". The constant is back, and the smoke test
  now builds a row even on a machine with no tracker data, so this cannot slip through again.

### 2.0.1

- **Vice-Tay builds again.** The fork was restructured upstream into its own `vice-tay` workspace
  (`apps/vice-tay`, `crates/vice-tay-*`); there is no `victory` package to build anymore, which made
  the old recipe fail with *"cannot specify features for packages outside of workspace"*. The recipe
  now builds `-p vice-tay`, runs `vice-tay.exe play <game exe>`, uses `VICE_TAY_ADAPTER` for the
  chosen card, and offers the fork's real switches (prepare shaders, Series S build, output size,
  DLSS mode) instead of the retired `VICTORY_*` variables.
- The Linux CI no longer hangs when the first-run setup report cannot be dismissed headlessly, and
  the smoke test is time-limited; the Linux packages for 2.0.0 were rebuilt and attached after this.

### 2.0.0

2.0.0 is the release that puts the ports, the numbers and the people in one place.

### The Vice Board

A public website at **<https://luckyhead11.github.io/ViceLauncher/>** that shows what the launcher
sees, without anyone having to install anything:

- **Live board.** How many launchers are open, how many people are inside each port, each build's
  progress, its average verdict and its review count, plus 14-day activity charts.
- **A page per port.** Score, the stages people reached (menu only, prologue, in-game, missions), how
  many reported each known problem, recent reviews with the machine each ran on, and - for the builds
  the board hosts - the download itself.
- **Reviews** are one per person, per port, per UTC day: a five-star verdict, FPS, resolution, how far
  the build got and which of a fixed list of issues were seen. There is no free-for-all text field.
- **Search, filters and sorts.** Narrow by name, GPU family and state; sort by playing, progress,
  verdict, reviews or name. Windows and Linux are counted apart, and the OS split shows nothing rather
  than a made-up 50/50 when nobody has reported.
- **Linux distributions, per port.** A Linux launcher sends the distribution it runs (Arch Linux,
  Bazzite 43, Ubuntu 24.04...), and each port page shows how many people got that port working on
  each one. Windows sends nothing.
- **An honest privacy page** that lists every field, in the order it is sent, with an example.

### Anonymous participation, in both launchers

- A two-step consent prompt that says what is sent (CPU, RAM, GPU, on Linux the distribution, the
  port, how far the build got, how it ran), what never is (name, account, game folder, saves, logs,
  IP address), and links to the full field list before you answer.
- **No** is permanent and survives updates. Closing the prompt means "not now".
- Participation stays reversible in **Settings > Share anonymous counts and reviews with the board**.
- Heartbeats while idle and while a port runs; reviews are posted from inside the launcher.

### Board data inside the launcher

- **"N playing now"** on the port card, and a **REVIEWS** sort on the rail fed by one board call.
- **Daily trend arrows.** The launcher keeps yesterday's progress and review count locally and shows
  an up (green) or down (red) arrow when today moved. A day the board could not be read is not
  written down, so a bad connection cannot fake a red arrow tomorrow.
- **Build Watch ticks are green**, other sources white, so a measured build reads differently from a
  merely verified one.
- **Retired ports** leave the catalogue but are never deleted from a PC: if one is installed it stays
  listed with "no longer supported, nothing was removed from your PC".
- **No embedded board.** One link to the website, wherever the board is configured.

### Sources

- **Build Watch is primary and read live**, so newly published ports appear without an update.
- **PortWatch** is the secondary source; **vi.hails.app** is optional behind its own switch.
- Build Watch wins every overlap, duplicates are merged, and only vi.hails.app rows carry a warning
  triangle.
- Builds with no repository are not listed - except where the board hosts the build itself.
- **Fit scoring was reweighted** toward builds that are further along.

### Whiplash, both flavours

- The **AMD** and **NVIDIA** builds are compiled and hosted by the board, and installable from both
  launchers through a new `url` recipe source that verifies a SHA-256 before unpacking.
- The recipe ships the project's own 18 `play.ps1` defaults, applied from the first launch, plus
  FSR/DLSS, ray tracing and the safe-mode switches, with `warm --used` for shader preparation.
- Build Watch's score (55%, verified) is what the card and the board show.

### Install system

- **A recipe for every Build Watch port that ships a program**, using each project's documented flags
  instead of guesses.
- **MinGW installs itself on Linux** when a Windows-target build needs the cross-linker: one polkit
  prompt through `pkexec`, and a remembered failure so Retry does not ask again. Immutable images
  (Bazzite, SteamOS) still get the exact command and the reboot they need.
- **git installs itself** the same way when a source build needs it and it is missing: one
  polkit prompt, the distribution's own package, and a remembered failure so Retry does not
  ask again.
- **Rust installs itself** when a source build needs it, from rustup, SHA-256 checked.
- Visual C++ runtime offer, Proton cross-run for Windows builds, and the port's own crash log quoted
  when something fails.
- **Install progress stays visible**: the bar lives on the port's own rail row, so clicking another
  port or letting the tracker refresh no longer hides a running install.

### Linux has the Windows rail

Rank, name with NVIDIA/AMD chip, `FIT / % / N rev`, trend arrow, state dot, source switches and the
five sorts - the same layout as Windows, beside the detail card. Linux also gained the review sort,
the trend arrows and the retired-port warning.

### Fixes in 2.0.0

- Turning sharing off now reaches the live board timer on both platforms; before, the opt-out only
  changed the setting while heartbeats kept going.
- The "your IP is never sent" wording was corrected to "your address is never recorded": the address
  is necessarily used to deliver the request.
- Linux no longer preselects a verdict and a stage in the review window; both need a choice.
- The review window guards the closed-window race, disables Cancel while sending, and has normal
  window chrome.
- The server refuses a resolution that is not `1920x1080`-shaped, includes `next_allowed` in the 409
  for a duplicate review, and tells an unknown launcher apart from an unknown port.
- A newly playing port appears on the board immediately instead of on the next poll.
- The board's mobile layout no longer overflows: navigation wraps, the duplicate Download action is
  gone, download columns collapse, and all pages measure zero horizontal overflow at 360 and 390 px.
- Online and playing are defined consistently, and removed from rows where they could disagree; the
  five- and ten-minute windows are printed under the table.
- API-offline, missing-port and unknown-port states say what happened instead of showing a permanent
  loading state or a fake chart.
- Chart labels count back from today and include a busiest-day caption; small print and zero values
  were lifted past 4.5:1 contrast.
- Verdict alignment, average-verdict wording, sort captions and the download band's release claim
  were corrected.
- The privacy page now includes every current field (including `reached` and the Linux distribution).
- Build Watch's pros and cons are cleaned as they are read, so profanity from the feed cannot reach
  the app or the board.
- A failed board read no longer records a false zero and a red trend arrow the next day.
- The port row's install bar is bound one way after a WPF two-way binding crash on a read-only
  property.
- Env options that document a default are applied from the first run instead of starting unchecked.
- The tracker can be switched off without failing the port load.
- Search, quick filters and star counts cover every port, and a port that has never launched can
  still have its folder found.

## Install

Download the installer, the portable zip or a Linux package from **Releases**.

- **Windows 10/11 x64.** The build is self-contained: no .NET install is needed.
- **Linux x86_64**: an AppImage, a portable tarball, or `./install-linux.sh`. Details under
  [Linux](#linux).
- `git`, Rust, MinGW and the Visual C++ runtime are installed by the launcher when a project needs
  them. Only a missing `winget` asks you to install anything by hand.
- Your own copy of the game.
- **Portable**: the Windows zip and the Linux tarball carry `portable.txt`; with it, settings, cache,
  logs and reports live in `data/` beside the executable instead of `%LOCALAPPDATA%` or
  `~/.local/share`.

## First run

1. **Game folder** - press *Find it* to search the drives for `game_scarlett_master.exe`, or browse
   for it yourself. The folder is only ever read.
2. **Ports folder** - where ports install; it must be on the game's drive so files can be linked.

Both can be changed later in Settings. A one-time setup check confirms the folders and tools.

## Settings

Appearance, folders, output folder, check interval and check-on-start, automatic port updates,
automatic app updates, minimise on launch, console window, desktop notifications, debug logs,
sharing with the Vice Board, and this PC (graphics card, VRAM, CPU, RAM, Windows build, free space,
DirectX).

## Where things go

| Path | What |
| --- | --- |
| `%LOCALAPPDATA%\ViceLauncher` (or `data\` in portable mode) | settings, tracker cache, runs |
| `...\logs` | one debug log per launch, last five kept |
| `...\output` | run reports, save exports, shared saves, diagnostics |
| `<game drive>\ViceLauncher\ports\<id>` | `app` (the port), `game` (hardlinks), `archive`, `logs` |

## Sources and scoring

| Source | Role |
| --- | --- |
| [buildwatch.online](https://buildwatch.online/) | Primary. Read live, measured scores, wins overlaps. |
| [portwatch-vi.xyz](https://portwatch-vi.xyz) | Secondary tracker. |
| vi.hails.app | Optional; the only rows that carry a warning triangle. |

**Fit for this PC** is a 0-100 score from your GPU against the project's target, its measured FPS,
stability and story progress. Each row shows an NVIDIA and/or AMD chip for the cards that project
supports, and the best match is marked. Ports that accept an adapter are told to use the same card
you picked in Settings.

## The Vice Board

The public site is **<https://luckyhead11.github.io/ViceLauncher/>**. The page is static (`site/`);
the numbers behind it are a small Python service (`board/`) and are reached from the browser at the
API address the launcher is configured with. Nothing on the site needs an account.

Sharing is a choice, asked once, and the second prompt links to the privacy page with every field
listed. Turning it off is **Settings > Share anonymous counts and reviews with the board**; the
launcher works exactly as before either way, and nothing waits on the network.

![The Vice Board](screenshots/board.png)

## Build from source

```
git clone https://github.com/LuckyHead11/ViceLauncher
cd ViceLauncher
dotnet build -c Release
dotnet publish -c Release -r win-x64 --self-contained true -o dist\win-x64
```

The Windows installer is built from that folder with Inno Setup (`installer/PortWatchVI.iss`),
written to `dist/`.

## Linux

The Linux front end is **lasselian's work**. They designed and wrote it - the GTK 4 port, automatic
Proton discovery, Steam Linux Runtime handling, the AppImage and tarball packaging and the Linux CI -
and contributed it as [PR #12](https://github.com/LuckyHead11/ViceLauncher/pull/12). It is
maintained here and kept in step with the Windows build.

A native Linux front end lives in `linux/vicelauncher/` (Python 3 + GTK 4.10+, no pip packages). It
uses the same `Recipes/*.json` and the same settings and state files as the Windows app, and runs the
Windows ports through **Proton**, found in your Steam install.

```sh
./vicelauncher                 # start it
./vicelauncher --selftest      # self-test (log: ~/.local/share/ViceLauncher/selftest.log)
./vicelauncher --list-protons  # the Proton builds found, and the runtime each one needs
./install-linux.sh             # add ~/.local/bin/vicelauncher, a menu entry and the icon
./uninstall-linux.sh           # remove those; add --purge to delete settings and ports too
```

You need Python 3 with PyGObject and GTK 4.10 (`sudo dnf install python3-gobject gtk4`,
`sudo apt install python3-gi gir1.2-gtk-4.0` or `sudo pacman -S python-gobject gtk4`), and Steam with
any Proton. Source ports also need `git`, Rust and the MinGW cross-linker, because a port is a
Windows program: it is cross-compiled and then run under Proton. The launcher installs git
and the cross-linker itself when they are missing (one password prompt), and Rust when it is
not there. Rust comes from **rustup** with the
`x86_64-pc-windows-gnu` target; if it is missing, the launcher installs it from
`static.rust-lang.org`, SHA-256 checked, into `~/.cargo`. **If MinGW is missing, the launcher offers
to install it** through one graphical password prompt (`pkexec` and the distribution's own package
command); immutable images need the command and a reboot, and the failure names both.

- **Proton detection.** Every Steam library, `compatibilitytools.d` (GE-Proton) and the system tool
  folders are scanned. A folder only counts if it holds a `proton` script plus `toolmanifest.vdf` or a
  bundled Wine; a `proton` command on `PATH` is never used. Each build's Steam Linux Runtime is found
  and used as its container.
- **Per port.** The executable decides how it runs (`MZ` -> Proton, ELF or script -> native), and
  Options can force either. Each port gets its own prefix in `<port>/compatdata`, arguments that point
  at the game are passed as `Z:\...`, and Stop ends the whole process tree and the port's `wineserver`.
- **Files.** The game tree is linked into the port folder, not copied; a filesystem without hardlinks
  falls back to symlinks. Every downloaded release asset is checked against the SHA-256 GitHub
  publishes for it before anything is unpacked.
- **Portable mode.** Create an empty `portable.txt` beside `vicelauncher` and everything goes to
  `data/` next to it.
- **XDC on Proton.** Microsoft's `dxcompiler.dll` and `dxil.dll` are cached once and placed into the
  prefix, so helper shaders that need DXC render under Wine.

**Packages.** Every Linux release carries an AppImage, a portable `.tar.gz`, a portable `.zip`, a
Debian `.deb` and an RPM `.rpm`.

```sh
sudo apt install ./ViceLauncher-<version>-linux-x86_64.deb    # Debian, Ubuntu, Mint
sudo dnf install ./ViceLauncher-<version>-linux-x86_64.rpm    # Fedora, RHEL, openSUSE
sudo apt remove vicelauncher                                  # uninstall a package
```

The tarball and zip carry `install-linux.sh` and `uninstall-linux.sh`; the AppImage needs neither.
`./uninstall-linux.sh --purge` also removes settings, caches and the ports it installed.

The Linux front end covers the same features as the Windows build: the rail with five sorts, board
counts, review sort and trend arrows; the Tools window (launch presets, environment and extra
arguments, saves export/import, shader warm-up, game-file check, repair), custom runners, the install
queue, run reports, portable mode, failure history, a diagnostics zip and an issue search.

**What still differs.**

- There is no malware scan on Linux: Windows Defender does not exist there, and the launcher does not
  pretend ClamAV is a substitute.
- ViceLauncher on Linux never replaces itself. A newer release shows its notes and the command to
  update the checkout or replace the AppImage; the Windows build runs its own installer.
- The Windows build uses WPF, Linux uses GTK 4, so window chrome, colours and some layout details are
  the same design rather than the same code.
- Linux writes its settings under `~/.local/share/ViceLauncher` (or `data/` in portable mode); a
  Windows install can be copied over, but the two are not synced automatically.

### Build Linux packages

```sh
./scripts/build-linux.sh --fetch-appimagetool
```

That writes `ViceLauncher-<version>-linux-x86_64.AppImage`, `...-linux-x86_64.tar.gz` and
`...-SHA256SUMS.txt` into `dist/`. `.github/workflows/linux.yml` runs the self-test and a GTK 4 smoke
test on pushes and pull requests, and attaches the packages when a GitHub Release is published.

## Security

This launcher installs and runs software other people wrote. That is the risk, and it is worth being
plain about what the app does and does not do about it.

**Before anything runs**

- Every release asset is compared against the size and SHA-256 digest GitHub publishes for it **before**
  anything is unpacked. A stale cached copy is downloaded once more; a file that still does not match
  is deleted and the install stops. Ports installed from source are cloned with git, which verifies
  every object it fetches.
- The launcher's own update, and the rustup fallback it may use to install Rust, are verified the same
  way.
- On Windows, a finished install is handed to Windows Defender when it is available, and the card says
  per file what was checked. A reported threat warns and tells you to uninstall. **Linux has no
  equivalent.**

**Your game folder**

- Game files are **hardlinked** into the port's folder, never copied and never rewritten. Links are
  refused across filesystems and for protected system folders.
- A link *is* the file, so the launcher cannot stop a port that writes through one. Instead it records
  a snapshot at install and compares it on every launch, naming any file that changed.
- The ports folder cannot be set to the game folder, to a folder containing it, or to a drive root, and
  the uninstaller refuses to delete it under those conditions. On Linux it only removes port subfolders
  that hold a `state.json`.

**What it never does**

- No analytics, no telemetry, no account, no phone-home. Besides the port sources it talks to
  `api.github.com` and `raw.githubusercontent.com` (releases, updates, runner catalogue),
  `static.rust-lang.org` (only if it has to install Rust), the configured Vice Board address, and
  whatever cargo and winget contact for a source build.
- Nothing is sent to the board unless you said yes there; that is the only optional traffic.
- A crash or a failed install is prepared as text on your PC and opened in your browser for you to
  read, edit and submit. The diagnostics zip is written locally, with your user name and paths
  replaced.

## Reporting problems

**Suggest** opens a pre-filled issue in your browser. Crash and install-failure dialogs carry the
port's own log with the report, and the Tools window writes a diagnostics zip with absolute paths
removed. Nothing is uploaded automatically.

![Port page on the Vice Board](screenshots/port.png)

## Support

[Open an issue](https://github.com/LuckyHead11/ViceLauncher/issues) for a bug, a port that stopped
working or a feature. [Suggestions](https://github.com/LuckyHead11/ViceLauncher/issues/new) are read
the same way.

If it has done well for you, a star helps other people find it.

## License

The launcher's own code is MIT. Each port it installs belongs to its authors under their own licence;
the launcher does not relicense or redistribute them.
