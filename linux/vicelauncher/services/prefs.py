"""PortPrefs: per-port presets, environment, extra arguments and the shader command.

The file is `prefs.json` in the port folder, the same name and shape the Windows build writes, so a
port configured in one front end reads the same in the other.
"""

from __future__ import annotations

import shlex
from typing import Dict, List, Optional, Tuple

from ..model import LaunchPreset, PortPrefs, Recipe, Settings
from . import port_store, paths
from .fs_util import write_atomic
import json
import os


def load(s: Settings, pid: str) -> PortPrefs:
    path = paths.prefs_file(s, pid)
    try:
        if os.path.isfile(path):
            with open(path, encoding="utf-8-sig") as f:
                data = json.load(f)
            if isinstance(data, dict):
                return PortPrefs.from_json(data)
    except (OSError, ValueError):
        # Keep an unreadable file instead of overwriting the user's presets with defaults.
        pass
    return PortPrefs()


def save(s: Settings, pid: str, prefs: PortPrefs) -> None:
    d = paths.port_dir(s, pid)
    os.makedirs(d, exist_ok=True)
    write_atomic(paths.prefs_file(s, pid), json.dumps(prefs.to_json(), indent=2, ensure_ascii=False))


def all_presets(recipe: Recipe, prefs: PortPrefs) -> List[LaunchPreset]:
    """Shipped presets first, then the user's; a user preset with the same name wins."""
    out: List[LaunchPreset] = []
    for preset in list(recipe.presets or []) + list(prefs.presets or []):
        out = [p for p in out if p.name.lower() != preset.name.lower()]
        out.append(preset)
    return out


def active_preset(recipe: Recipe, prefs: PortPrefs) -> Optional[LaunchPreset]:
    name = (prefs.active_preset or "").strip().lower()
    if not name:
        return None
    return next((p for p in all_presets(recipe, prefs) if p.name.lower() == name), None)


def env_vars(prefs: PortPrefs, preset: Optional[LaunchPreset]) -> Dict[str, str]:
    """The preset's variables, then the port's own, so an explicit value always wins."""
    env: Dict[str, str] = {}
    if preset is not None:
        env.update({k: v for k, v in (preset.env or {}).items() if k})
    env.update({k: v for k, v in (prefs.env or {}).items() if k})
    return env


def extra_args(prefs: PortPrefs, preset: Optional[LaunchPreset]) -> str:
    return " ".join(x for x in ((preset.args if preset else "") or "", prefs.args or "") if x.strip()).strip()


def parse_env(text: str) -> Dict[str, str]:
    """`KEY=value` per line, blank lines and # comments ignored."""
    out: Dict[str, str] = {}
    for raw in (text or "").splitlines():
        line = raw.strip()
        if not line or line.startswith("#") or "=" not in line:
            continue
        key, value = line.split("=", 1)
        key = key.strip()
        if key:
            out[key] = value.strip()
    return out


def format_env(env: Dict[str, str]) -> str:
    return "\n".join(f"{k}={v}" for k, v in (env or {}).items())


def shader_command(s: Settings, pid: str, recipe: Recipe) -> Tuple[str, str, str]:
    """(exe, args, label): the recipe's documented warm-up, else what the user typed."""
    if recipe.shader_prep.is_configured:
        return recipe.shader_prep.exe, recipe.shader_prep.args, recipe.shader_prep.label or "Prepare shaders"
    prefs = load(s, pid)
    if (prefs.shader_exe or "").strip():
        return prefs.shader_exe, prefs.shader_args, "Prepare shaders"
    return "", "", "Prepare shaders"


def preset_names(recipe: Recipe, prefs: PortPrefs) -> List[str]:
    return [p.name for p in all_presets(recipe, prefs) if p.name]


def tokens(text: str) -> List[str]:
    try:
        return shlex.split(text or "")
    except ValueError:
        return (text or "").split()
