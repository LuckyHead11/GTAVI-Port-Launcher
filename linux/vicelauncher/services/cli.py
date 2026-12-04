"""Headless commands: list, install, update, run, with no window and no prompts."""

from __future__ import annotations

import json
import os
import subprocess
import sys
from typing import List, Optional

from ..model import Effort
from . import flag_scanner, fs_util, install_engine, launcher, paths, port_store, proton, recipe_store, runners
from .cancel import CancelToken

COMMANDS = {"--list", "--install", "--update", "--run", "--help", "-h", "--version"}


def wants(argv) -> bool:
    return bool(argv) and argv[0].lower() in COMMANDS


def _need_gb(recipe) -> int:
    kind = (recipe.source.type or "").lower()
    return 15 if ("git" in kind or "local" in kind) else 12


def _ports(settings) -> List[tuple]:
    ids = set()
    try:
        for name in os.listdir(recipe_store.recipes_dir()):
            if name.endswith(".json"):
                ids.add(name[:-5])
    except OSError:
        pass
    for entry in runners.all_entries():
        ids.add(entry.id)
    rows = []
    for pid in sorted(ids):
        entry = runners.find(pid)
        rows.append((pid, entry.name if entry else pid, port_store.port_exists(settings, pid)))
    return rows


def _install(settings, pid: str) -> int:
    if not recipe_store.has_recipe(pid):
        print(f"No recipe for '{pid}' in this build. Try --list.", file=sys.stderr)
        return 1
    if not settings.game_folder or not os.path.isdir(settings.game_folder):
        print("Set the game folder in the app's Settings first; headless installs never prompt.", file=sys.stderr)
        return 1

    recipe = recipe_store.load(pid)
    entry = runners.find(pid)
    need = _need_gb(recipe)
    free = fs_util.free_gb(paths.workspace(settings))
    if 0 <= free < need:
        print(f"Not enough space on the ports drive: about {need} GB needed, {free:.1f} GB free.", file=sys.stderr)
        return 1

    effort = Effort(id=pid, name=entry.name if entry else pid, repo=recipe.repo)
    state = port_store.load_state(settings, pid)
    engine = install_engine.InstallEngine(settings, effort, recipe)
    try:
        done = engine.install(
            state,
            lambda p: print(f"{('%.0f%% ' % p.percent) if p.percent is not None else ''}{p.detail}", flush=True),
            lambda line: print(line, flush=True),
            CancelToken())
        port_store.save_state(settings, pid, done)
        print(f"{pid}: {done.phase}")
        return 0 if done.phase in ("Ready", "Stopped") else 1
    except Exception as ex:  # noqa: BLE001
        print("install failed: " + str(ex), file=sys.stderr)
        return 1


def _run(settings, pid: str) -> int:
    if not recipe_store.has_recipe(pid):
        print(f"No recipe for '{pid}' in this build. Try --list.", file=sys.stderr)
        return 1
    recipe = recipe_store.load(pid)
    state = port_store.load_state(settings, pid)
    exe = install_engine.resolve_path(settings, pid, recipe.run.exe) or state.exe
    if not exe or not os.path.isfile(exe):
        print(f"{pid} is not installed. Run --install {pid} first.", file=sys.stderr)
        return 1
    if proton.needs_proton(exe, "auto"):
        print(f"{pid} is a Windows build and needs Proton; start it from the app so the prefix is set up.",
              file=sys.stderr)
        return 1

    game = paths.game_dir(settings, pid)
    flags = flag_scanner.merge(recipe.flags, port_store.load_flag_cache(settings, pid))
    argv = launcher.build_argv(recipe, flags, game, install_engine.find_game_exe(game))
    env = dict(os.environ)
    env.update(launcher.build_env(flags))
    work = install_engine.resolve_path(settings, pid, recipe.run.working_dir) or state.work_dir or paths.port_dir(settings, pid)
    process = subprocess.run(argv, cwd=work, env=env)
    return 0 if process.returncode == 0 else 1


def _update(settings, pid: Optional[str], as_json: bool) -> int:
    targets = [pid] if pid else [r[0] for r in _ports(settings) if r[2]]
    if not targets:
        print("Nothing is installed.")
        return 0
    failed = sum(1 for target in targets if _install(settings, target) != 0)
    return 0 if failed == 0 else 1


def run(argv) -> int:
    command = argv[0].lower()
    as_json = "--json" in [a.lower() for a in argv[1:]]
    rest = [a for a in argv[1:] if a.lower() != "--json"]
    settings = port_store.load_settings()

    if command in ("--help", "-h"):
        print("""ViceLauncher, headless

  --list [--json]            Ports this launcher can install, and their state
  --install <id>             Install or reinstall one port, waiting for it to finish
  --update [id|--all]        Reinstall every installed port, or one of them
  --run <id>                 Start an installed native Linux port and wait for it to exit
  --version                  Print the version
  --help                     This text

Exit codes: 0 ok, 1 failed, 2 usage.""")
        return 0

    if command == "--version":
        from .. import VERSION
        print(f"ViceLauncher {VERSION} (Linux)")
        return 0

    if command == "--list":
        rows = _ports(settings)
        if as_json:
            print(json.dumps([{"id": i, "name": n, "installed": inst} for i, n, inst in rows]))
        else:
            for i, n, inst in rows:
                print(f"{i:<32} {n:<34} {'installed' if inst else ''}")
        return 0

    if command == "--install":
        return _install(settings, rest[0]) if len(rest) == 1 else 2

    if command == "--run":
        return _run(settings, rest[0]) if len(rest) == 1 else 2

    if command == "--update":
        target = rest[0] if rest and rest[0] != "--all" else None
        return _update(settings, target, as_json)

    return 2
