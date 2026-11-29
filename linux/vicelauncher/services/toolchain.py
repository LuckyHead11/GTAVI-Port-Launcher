"""Toolchain: git, cargo/rustup and the MinGW cross-linker that source builds need on Linux.

The ports are Windows programs, so a source build cross-compiles for x86_64-pc-windows-gnu and
runs the result with Proton. Nothing here installs system packages: a missing system tool comes
back as an error that names the exact command for this distribution.
"""

from __future__ import annotations

import os
import re
from typing import Callable, Dict, List, Optional, Tuple

from .cancel import CancelToken
from .launcher import run, run_capture, tool_path, which

WINDOWS_TARGET = "x86_64-pc-windows-gnu"
MINGW_GCC = "x86_64-w64-mingw32-gcc"


def os_release() -> Dict[str, str]:
    out: Dict[str, str] = {}
    try:
        with open("/etc/os-release", encoding="utf-8") as f:
            for line in f:
                if "=" in line:
                    k, v = line.rstrip("\n").split("=", 1)
                    out[k] = v.strip().strip('"')
    except OSError:
        pass
    return out


def _family() -> str:
    rel = os_release()
    ids = " ".join([rel.get("ID", ""), rel.get("ID_LIKE", "")]).lower()
    if any(x in ids for x in ("fedora", "rhel", "centos", "nobara", "bazzite")):
        return "fedora"
    if any(x in ids for x in ("debian", "ubuntu", "mint", "pop")):
        return "debian"
    if any(x in ids for x in ("arch", "manjaro", "endeavour", "cachyos")):
        return "arch"
    if any(x in ids for x in ("suse", "opensuse")):
        return "suse"
    return "other"


def install_command(tool: str) -> str:
    fam = _family()
    table = {
        "git": {"fedora": "sudo dnf install git", "debian": "sudo apt install git",
                "arch": "sudo pacman -S git", "suse": "sudo zypper install git"},
        "mingw": {"fedora": "sudo dnf install mingw64-gcc",
                  "debian": "sudo apt install gcc-mingw-w64-x86-64",
                  "arch": "sudo pacman -S mingw-w64-gcc",
                  "suse": "sudo zypper install cross-x86_64-w64-mingw32-gcc"},
        "rust": {"fedora": "sudo dnf install rustup && rustup-init -y",
                 "debian": "curl --proto '=https' --tlsv1.2 -sSf https://sh.rustup.rs | sh",
                 "arch": "sudo pacman -S rustup && rustup default stable"},
    }
    choices = table.get(tool, {})
    if tool == "rust":
        return choices.get(fam, "curl --proto '=https' --tlsv1.2 -sSf https://sh.rustup.rs | sh")
    return choices.get(fam, choices.get("fedora", tool))


def find_git() -> Optional[str]:
    return which("git")


def find_cargo() -> Optional[str]:
    return which("cargo")


def find_rustup() -> Optional[str]:
    return which("rustup")


def find_mingw_gcc() -> Optional[str]:
    return which(MINGW_GCC)


def has_cargo() -> bool:
    cargo = find_cargo()
    return cargo is not None and run_capture([cargo, "--version"]) is not None


def missing_reason(needs_build: bool) -> Optional[str]:
    if not needs_build:
        return None
    if not has_cargo():
        return ("Rust is not installed. The build needs cargo: " + install_command("rust")
                + " (cargo lands in ~/.cargo/bin, which ViceLauncher finds even when it is not on PATH).")
    return None


def ensure_git(log: Callable[[str], None]) -> str:
    git = find_git()
    if git and run_capture([git, "--version"]) is not None:
        return git
    raise RuntimeError("git is not installed. Install it with: " + install_command("git")
                       + ", then press Retry install.")


def ensure_rust(log: Callable[[str], None], cancel: Optional[CancelToken]) -> str:
    cargo = find_cargo()
    if cargo and run_capture([cargo, "--version"]) is not None:
        return cargo
    rustup = find_rustup()
    if rustup:
        # rustup on its own may have no toolchain selected; give it the stable one.
        log("rustup has no default toolchain — installing Rust stable (about 200 MB, once)…")
        code = run([rustup, "toolchain", "install", "stable", "--profile", "minimal"], os.path.expanduser("~"),
                   None, log, cancel)
        if code == 0:
            run([rustup, "default", "stable"], os.path.expanduser("~"), None, log, cancel)
        cargo = find_cargo()
        if cargo and run_capture([cargo, "--version"]) is not None:
            return cargo
    raise RuntimeError("Rust is not installed. Install it with: " + install_command("rust")
                       + ", then press Retry install.")


def is_windows_target(app_dir: str, run_exe: str) -> bool:
    """A recipe that runs an .exe, or a crate that depends on the Windows API, builds for Windows."""
    if (run_exe or "").lower().endswith(".exe"):
        return True
    try:
        for root, dirs, files in os.walk(app_dir):
            dirs[:] = [d for d in dirs if d not in ("target", ".git", "node_modules")]
            if "Cargo.toml" in files:
                with open(os.path.join(root, "Cargo.toml"), encoding="utf-8", errors="replace") as f:
                    text = f.read()
                if re.search(r"^\s*(windows|windows-sys|winapi)\s*=", text, re.M):
                    return True
            if root.count(os.sep) - app_dir.count(os.sep) > 2:
                dirs[:] = []
    except OSError:
        pass
    return False


def active_toolchain(workdir: str) -> Optional[str]:
    """The toolchain rustup will use in this folder, honouring a rust-toolchain.toml pin."""
    out = run_capture(["rustup", "show", "active-toolchain"], workdir=workdir or None)
    return out.split()[0] if out else None


def cargo_for_windows(workdir: str, fallback: Optional[str]) -> Optional[str]:
    """The cargo of that toolchain, not whatever cargo happens to be first on PATH."""
    if find_rustup() is not None:
        path = run_capture(["rustup", "which", "cargo"], workdir=workdir or None)
        if path and os.path.isfile(path):
            return path
    return fallback


# Variables that point cargo at another compiler or another cache. A port build is reproducible,
# so the toolchain's own compiler and its own target folder are used regardless of what is exported.
FOREIGN_BUILD_VARS = ("RUSTC_WRAPPER", "RUSTC_WORKSPACE_WRAPPER", "CARGO_BUILD_RUSTC",
                      "CARGO_BUILD_RUSTC_WRAPPER", "CARGO_BUILD_TARGET", "CARGO_TARGET_DIR",
                      "RUSTFLAGS", "CARGO_ENCODED_RUSTFLAGS")


def clean_build_env(env: Dict[str, str], log: Callable[[str], None]) -> Dict[str, str]:
    """Drop the shell variables that can make cargo use a foreign compiler or a foreign cache."""
    dropped = [f"{name}={os.environ[name]}" for name in FOREIGN_BUILD_VARS if os.environ.get(name)]
    if dropped:
        log("Ignoring the shell's " + "; ".join(dropped) +
            " for this build, so the toolchain and its own cache are used.")
    result: Dict[str, str] = dict(env)
    for name in FOREIGN_BUILD_VARS:
        result.setdefault(name, None)  # type: ignore[arg-type]
    return result


def cargo_config_rustc_lines(workdir: str = "") -> List[str]:
    """`rustc`/`rustc-wrapper`/`target-dir` lines from the cargo configs, which env vars cannot reach."""
    lines: List[str] = []
    candidates = [os.path.join(workdir, ".cargo", "config.toml") if workdir else "",
                  os.path.join(workdir, ".cargo", "config") if workdir else "",
                  os.path.join(os.path.expanduser("~"), ".cargo", "config.toml"),
                  os.path.join(os.path.expanduser("~"), ".cargo", "config")]
    for path in candidates:
        if not path or not os.path.isfile(path):
            continue
        try:
            with open(path, encoding="utf-8", errors="replace") as f:
                for line in f:
                    if any(word in line for word in ("rustc", "wrapper", "target-dir")):
                        lines.append(f"{path}: {line.strip()}")
        except OSError:
            continue
    return lines


def rustc_on_path_all() -> List[str]:
    found: List[str] = []
    for folder in tool_path().split(os.pathsep):
        candidate = os.path.join(folder, "rustc")
        if os.path.isfile(candidate) and candidate not in found:
            found.append(candidate)
    return found


def build_env_note(cargo: str, workdir: str = "") -> str:
    """What will build, so a failure can name the toolchain and a redirected target directory."""
    rustc = os.path.join(os.path.dirname(cargo), "rustc") if os.path.dirname(cargo) else "rustc"
    parts = [run_capture([cargo, "--version"], workdir=workdir or None) or "cargo version unknown",
             run_capture([rustc, "-V"], workdir=workdir or None) or "rustc version unknown"]
    target_dir = os.environ.get("CARGO_TARGET_DIR")
    if target_dir:
        parts.append("CARGO_TARGET_DIR=" + target_dir)

    # Cargo records no compiler version when the rustc it is told to use is not the real one — a
    # wrapper, a distro binary, or an override in config.toml. Those names answer it in one line.
    for name in ("RUSTC", "RUSTC_WRAPPER", "CARGO_BUILD_RUSTC", "RUSTUP_TOOLCHAIN"):
        value = os.environ.get(name)
        if value:
            parts.append(f"{name}={value}")

    # Every rustc on PATH, not just the first: a distro compiler beside rustup's is the classic
    # reason a build mixes two and then refuses its own artifacts as "unknown rustc version".
    found = rustc_on_path_all()
    parts.append("rustc on PATH: " + (", ".join(found) if found else "none"))
    parts.extend(cargo_config_rustc_lines(workdir))
    return "; ".join(parts)


def rustc_version(cargo: str, workdir: str = "") -> Optional[str]:
    """The compiler version that cargo will use here, so a change between attempts can be seen."""
    rustc = os.path.join(os.path.dirname(cargo), "rustc") if os.path.dirname(cargo) else "rustc"
    out = run_capture([rustc, "--version"], workdir=workdir or None)
    return out.strip() if out else None


def target_libdir(cargo: str, workdir: str = "") -> Optional[str]:
    """Where rustc keeps the standard library for the Windows target."""
    rustc = os.path.join(os.path.dirname(cargo), "rustc") if os.path.dirname(cargo) else "rustc"
    out = run_capture([rustc, "--print", "target-libdir", "--target", WINDOWS_TARGET],
                      workdir=workdir or None)
    return out.strip() if out else None


def windows_std_present(cargo: str, workdir: str = "") -> bool:
    """True when the Windows target's libstd is really installed, not just assumed."""
    libdir = target_libdir(cargo, workdir)
    if not libdir or not os.path.isdir(libdir):
        return False
    try:
        return any(n.startswith("libstd-") and n.endswith(".rlib") for n in os.listdir(libdir))
    except OSError:
        return False


def prepare_windows_target(log: Callable[[str], None], cancel: Optional[CancelToken],
                           workdir: str = "") -> Dict[str, str]:
    """The environment for `cargo build --target x86_64-pc-windows-gnu` with the MinGW linker."""
    gcc = find_mingw_gcc()
    if gcc is None:
        raise RuntimeError(
            "This port is a Windows program, so it is cross-compiled with MinGW and run with Proton. The MinGW "
            f"linker ({MINGW_GCC}) is missing. Install it with: {install_command('mingw')}, then press Retry install.")

    cargo = find_cargo()
    rustup = find_rustup()
    toolchain_name: Optional[str] = None
    if rustup is not None:
        toolchain_name = active_toolchain(workdir)
        if toolchain_name is None:
            # A port that pins its own toolchain (rust-toolchain.toml) has none installed yet.
            log("Resolving the Rust toolchain this port pins.")
            run([rustup, "show"], workdir or os.path.expanduser("~"), None, log, cancel)
            toolchain_name = active_toolchain(workdir)

        scope = ["--toolchain", toolchain_name] if toolchain_name else []
        installed = run_capture([rustup, "target", "list", "--installed", *scope],
                                workdir=workdir or None) or ""
        if WINDOWS_TARGET not in installed:
            log(f"Adding Rust's {WINDOWS_TARGET} target" +
                (f" to {toolchain_name}" if toolchain_name else "") + " (once).")
            code = run([rustup, "target", "add", *scope, WINDOWS_TARGET],
                       workdir or os.path.expanduser("~"), None, log, cancel)
            if code != 0:
                said = ("rustup target add " + WINDOWS_TARGET +
                        (f" --toolchain {toolchain_name}" if toolchain_name else ""))
                raise RuntimeError(f"{said} exited with {code}. A proxy, an offline machine or a full "
                                   "disk is the usual cause; run that command by hand in the port's "
                                   "folder to see why, then press Retry install.")

    # A distro Rust (Arch's `rust`, Debian's rustc) carries no Windows standard library and has no
    # rustup to add one, so the build would fail minutes later with "can't find crate for std".
    if cargo is None or not windows_std_present(cargo, workdir):
        hint = ("Rust here has no rustup, so nothing can add it: install rustup first (the `rustup` "
                "package, then `rustup default stable`). " if rustup is None else "")
        where = f" (the port uses {toolchain_name})" if toolchain_name else ""
        raise RuntimeError(
            "This port is a Windows program, so it is cross-compiled and needs Rust's "
            f"{WINDOWS_TARGET} standard library, which this Rust does not have{where}. {hint}In the "
            f"port's folder run `rustup target add{' --toolchain ' + toolchain_name if toolchain_name else ''} "
            f"{WINDOWS_TARGET}` and press Retry install. Ports that ship a release .exe need no Rust at all.")

    # Cargo and rustc must come from the same toolchain. A RUSTC exported in the user's shell (or a
    # config.toml "build.rustc") can point at another compiler, and then cargo records no version for
    # the artifacts and refuses them as "compiled by <unknown rustc version>" — forever, because every
    # rebuild repeats it. The compiler is named explicitly here instead.
    cargo_dir = os.path.dirname(cargo) if cargo else ""
    toolchain_rustc = ""
    for name in ("rustc", "rustc.exe"):
        candidate = os.path.join(cargo_dir, name) if cargo_dir else ""
        if candidate and os.path.isfile(candidate):
            toolchain_rustc = candidate
            break
    rustc = toolchain_rustc or "rustc"

    if not toolchain_rustc or not os.path.isfile(toolchain_rustc):
        raise RuntimeError(
            "Could not find rustc next to the cargo that will build this port, so the two could come "
            "from different toolchains. Install Rust with rustup (`rustup default stable`) and retry; "
            "a distribution Rust package does not provide what a Windows build needs.")

    version = run_capture([rustc, "-vV"], workdir=workdir or None) or ""
    if "release:" not in version:
        raise RuntimeError(
            f"{rustc} did not report a compiler version, so it is not a working rustc (or something "
            "wraps it). If RUSTC or RUSTC_WRAPPER is set in your shell, remove it, or run "
            "`rustup default stable` and press Retry install.")

    if os.environ.get("RUSTC"):
        log(f"Ignoring RUSTC={os.environ['RUSTC']} and building with {rustc}, the compiler of the "
            "toolchain cargo comes from.")

    # Arch and friends ship a rustc in /usr/bin beside rustup's, and a build that mixes the two
    # writes metadata the other refuses ("compiled by <unknown rustc version>"). The toolchain's own
    # folder goes first for the whole build, so every child that resolves "rustc" finds the same one.
    toolchain_bin = os.path.dirname(rustc)
    build_path = toolchain_bin + os.pathsep + tool_path() if toolchain_bin else tool_path()

    on_path = which("rustc")
    if on_path and toolchain_bin and os.path.realpath(on_path) != os.path.realpath(rustc):
        log(f"Two Rust installations are in play: this build uses {rustc}, and PATH has {on_path}. "
            "The toolchain's copy is put first for the build; removing the distribution rust package "
            "(or putting ~/.cargo/bin before /usr/bin) settles it for good.")

    env = {
        "PATH": build_path,
        "RUSTC": rustc,
        "CARGO_TARGET_X86_64_PC_WINDOWS_GNU_LINKER": gcc,
        "CC_x86_64_pc_windows_gnu": gcc,
        "CXX_x86_64_pc_windows_gnu": gcc.replace("-gcc", "-g++"),
        "AR_x86_64_pc_windows_gnu": gcc.replace("-gcc", "-ar"),
    }
    log(f"Cross-compiling for {WINDOWS_TARGET} with {os.path.basename(gcc)}.")
    return env


def describe() -> Tuple[str, str, str]:
    return (find_git() or "missing", find_cargo() or "missing", find_mingw_gcc() or "missing")
