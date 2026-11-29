"""Toolchain: git, cargo/rustup and the MinGW cross-linker that source builds need on Linux.

The ports are Windows programs, so a source build cross-compiles for x86_64-pc-windows-gnu and
runs the result with Proton. Nothing here installs system packages: a missing system tool comes
back as an error that names the exact command for this distribution.
"""

from __future__ import annotations

import os
import re
from typing import Callable, Dict, Optional, Tuple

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


def target_libdir(cargo: str) -> Optional[str]:
    """Where rustc keeps the standard library for the Windows target."""
    rustc = os.path.join(os.path.dirname(cargo), "rustc") if os.path.dirname(cargo) else "rustc"
    out = run_capture([rustc, "--print", "target-libdir", "--target", WINDOWS_TARGET])
    return out.strip() if out else None


def windows_std_present(cargo: str) -> bool:
    """True when the Windows target's libstd is really installed, not just assumed."""
    libdir = target_libdir(cargo)
    if not libdir or not os.path.isdir(libdir):
        return False
    try:
        return any(n.startswith("libstd-") and n.endswith(".rlib") for n in os.listdir(libdir))
    except OSError:
        return False


def prepare_windows_target(log: Callable[[str], None], cancel: Optional[CancelToken]) -> Dict[str, str]:
    """The environment for `cargo build --target x86_64-pc-windows-gnu` with the MinGW linker."""
    gcc = find_mingw_gcc()
    if gcc is None:
        raise RuntimeError(
            "This port is a Windows program, so it is cross-compiled with MinGW and run with Proton. The MinGW "
            f"linker ({MINGW_GCC}) is missing. Install it with: {install_command('mingw')}, then press Retry install.")

    cargo = find_cargo()
    rustup = find_rustup()
    if rustup is not None:
        installed = run_capture([rustup, "target", "list", "--installed"]) or ""
        if WINDOWS_TARGET not in installed:
            log(f"Adding Rust's {WINDOWS_TARGET} target (once).")
            code = run([rustup, "target", "add", WINDOWS_TARGET], os.path.expanduser("~"), None, log, cancel)
            if code != 0:
                raise RuntimeError(f"rustup target add {WINDOWS_TARGET} exited with {code}. See the log.")

    # A distro Rust (Arch's `rust`, Debian's rustc) carries no Windows standard library and has no
    # rustup to add one, so the build would fail minutes later with "can't find crate for std".
    if cargo is None or not windows_std_present(cargo):
        hint = ("Rust here has no rustup, so nothing can add it: install rustup first (the `rustup` "
                "package, then `rustup default stable`). " if rustup is None else "")
        raise RuntimeError(
            "This port is a Windows program, so it is cross-compiled and needs Rust's "
            f"{WINDOWS_TARGET} standard library, which this Rust does not have. {hint}Then add the "
            f"target with `rustup target add {WINDOWS_TARGET}` and press Retry install. Ports that "
            "ship a release .exe need no Rust at all.")

    env = {
        "PATH": tool_path(),
        "CARGO_TARGET_X86_64_PC_WINDOWS_GNU_LINKER": gcc,
        "CC_x86_64_pc_windows_gnu": gcc,
        "CXX_x86_64_pc_windows_gnu": gcc.replace("-gcc", "-g++"),
        "AR_x86_64_pc_windows_gnu": gcc.replace("-gcc", "-ar"),
    }
    log(f"Cross-compiling for {WINDOWS_TARGET} with {os.path.basename(gcc)}.")
    return env


def describe() -> Tuple[str, str, str]:
    return (find_git() or "missing", find_cargo() or "missing", find_mingw_gcc() or "missing")
