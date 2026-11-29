"""GameCheck: does the linked game tree still match the copy on disk, and is it a build we know?

This is the Linux side of Checksums/Repair on Windows: the same `game-builds.json`, a repair that
re-links files that changed, and no Defender scan (that program does not exist here).
"""

from __future__ import annotations

import json
import os
import shutil
from typing import Callable, List, Optional, Tuple

from ..model import PortState, Recipe, Settings
from .. import REPO_ROOT
from . import fs_util, hardlinker, paths, port_store
from .cancel import CancelToken


def known_builds() -> List[dict]:
    path = os.path.join(REPO_ROOT, "game-builds.json")
    try:
        with open(path, encoding="utf-8-sig") as f:
            data = json.load(f)
        builds = data.get("builds") if isinstance(data, dict) else None
        return [b for b in builds if isinstance(b, dict)] if isinstance(builds, list) else []
    except (OSError, ValueError):
        return []


def _match_build(builds: List[dict], exe: Optional[str]) -> Optional[dict]:
    base = os.path.basename(exe or "").lower()
    if base:
        hit = next((b for b in builds if str(b.get("exe", "")).lower() == base), None)
        if hit is not None:
            return hit
    return builds[0] if builds else None


def check(s: Settings, pid: str, state: PortState, recipe: Recipe, scan) -> List[Tuple[bool, str]]:
    """(ok, line) findings, in the order the Windows dialog shows them."""
    out: List[Tuple[bool, str]] = []
    game = paths.game_dir(s, pid)
    if not os.path.isdir(game) or not os.listdir(game):
        return [(False, "The port's game folder is empty: install it again.")]

    exe = next((os.path.join(r, f) for r, _d, fs in os.walk(game) for f in fs
                if f.lower() == "game_scarlett_master.exe"), None)
    out.append((exe is not None, "Game executable: " + (os.path.basename(exe) if exe else "not found")))

    builds = known_builds()
    build = _match_build(builds, exe or (scan.exe if scan else None))
    if build is None:
        out.append((True, "No known build is listed, so only the files are checked."))
    else:
        name = build.get("name") or "known build"
        if exe and build.get("exeSize"):
            size = os.path.getsize(exe)
            ok = size == int(build["exeSize"])
            out.append((ok, f"{name}: executable {size:,} bytes" + ("" if ok else f", expected {int(build['exeSize']):,}")))
        if build.get("rpfCount"):
            rpfs = sum(1 for r, _d, fs in os.walk(game) for f in fs if f.lower().endswith(".rpf"))
            ok = rpfs == int(build["rpfCount"])
            out.append((ok, f"{name}: {rpfs} .rpf archive(s)" + ("" if ok else f", expected {int(build['rpfCount'])}")))

    if build and build.get("totalBytes"):
        total = fs_util.dir_size(game)
        expected = int(build["totalBytes"])
        tolerance = float(build.get("tolerancePercent") or 0) / 100.0
        ok = abs(total - expected) <= expected * tolerance
        out.append((ok, f"{total / 1024 ** 3:.1f} GB linked" + ("" if ok else
                                                              f", expected about {expected / 1024 ** 3:.0f} GB")))

    changed = hardlinker.verify(state.game_root or "", state.snapshot or [])
    out.append((not changed,
                "Every linked file still matches the game folder." if not changed
                else f"{len(changed)} file(s) changed since the install: " + ", ".join(changed[:3])))

    missing = [f for f in (state.snapshot or [])
               if not os.path.isfile(os.path.join(game, f.rel.replace("\\", "/")))]
    if missing:
        out.append((False, f"{len(missing)} linked file(s) are missing (Repair re-links them)."))
    return out


def repair(s: Settings, pid: str, state: PortState, recipe: Recipe,
           log: Callable[[str], None], cancel: CancelToken) -> int:
    """Re-links files that changed or went missing. Never writes into the game folder."""
    game_root = state.game_root or s.game_folder
    if not game_root or not os.path.isdir(game_root):
        raise RuntimeError("The game folder is not set, so there is nothing to link from.")
    game = paths.game_dir(s, pid)
    os.makedirs(game, exist_ok=True)

    wanted: List[str] = []
    changed = set(hardlinker.verify(game_root, state.snapshot or []))
    for stamp in state.snapshot or []:
        rel = stamp.rel.replace("\\", "/")
        target = os.path.join(game, rel)
        if rel in changed or not os.path.isfile(target):
            wanted.append(rel)

    linked = copied = 0
    for i, rel in enumerate(wanted, 1):
        cancel.throw_if_cancelled()
        src = os.path.join(game_root, rel)
        dst = os.path.join(game, rel)
        if not os.path.isfile(src):
            continue
        os.makedirs(os.path.dirname(dst), exist_ok=True)
        if os.path.lexists(dst):
            fs_util.delete_tree(dst)
        try:
            os.link(src, dst)
            linked += 1
        except OSError:
            try:
                shutil.copy2(src, dst)
                copied += 1
            except OSError:
                continue
        if i % 500 == 0:
            log(f"Repaired {i} of {len(wanted)} file(s)")
    log(f"Repair: re-linked {linked} file(s), copied {copied}.")
    if linked or copied:
        state.snapshot = hardlinker.snapshot(game_root)
        port_store.save_state(s, pid, state)
    return linked + copied
