"""DebugLog: one log file per launch, newest five kept. Never throws into the app."""

from __future__ import annotations

import datetime as _dt
import os
import platform
import sys
import threading
from typing import Optional

from .. import VERSION
from ..model import Settings
from . import paths

KEEP = 5
_gate = threading.Lock()
_writer = None


def folder() -> str:
    return os.path.join(paths.local_root(), "logs")


def start(settings: Settings, args) -> None:
    global _writer
    with _gate:
        if _writer is not None:
            return
        try:
            os.makedirs(folder(), exist_ok=True)
            old = sorted((os.path.join(folder(), f) for f in os.listdir(folder())
                          if f.startswith("debug-") and f.endswith(".log")),
                         key=lambda p: os.path.getmtime(p), reverse=True)
            for path in old[KEEP - 1:]:
                try:
                    os.remove(path)
                except OSError:
                    pass
            name = "debug-" + _dt.datetime.now().strftime("%Y%m%d-%H%M%S") + ".log"
            _writer = open(os.path.join(folder(), name), "w", encoding="utf-8", buffering=1)
        except OSError:
            return

    write("app", f"ViceLauncher {VERSION} (Linux) starting")
    write("app", "exe: " + os.path.realpath(sys.argv[0]))
    write("app", f"os: {platform.platform()} · python {platform.python_version()} · {os.cpu_count()} cores")
    write("app", "args: " + " ".join(args))
    write("app", "data: " + paths.local_root())
    write("app", "game: " + (settings.game_folder or "not set"))
    write("app", "ports: " + paths.workspace(settings))
    write("app", f"settings: theme={settings.theme} interval={settings.check_interval_minutes} "
                 f"onStart={settings.check_on_start} autoPorts={settings.auto_update_ports} "
                 f"autoApp={settings.auto_update_app} console={settings.show_console} "
                 f"minimise={settings.minimise_on_launch} proton={settings.proton_version} "
                 f"slr={settings.proton_use_slr} nvapi={settings.proton_enable_nvapi}")


def write(source: str, line: Optional[str]) -> None:
    if not line:
        return
    with _gate:
        if _writer is None:
            return
        try:
            stamp = _dt.datetime.now().strftime("%H:%M:%S.%f")[:-3]
            for part in str(line).replace("\r", "").split("\n"):
                _writer.write(f"{stamp} [{source}] {part}\n")
        except Exception:  # noqa: BLE001
            pass


def stop() -> None:
    global _writer
    with _gate:
        try:
            if _writer is not None:
                _writer.close()
        except Exception:  # noqa: BLE001
            pass
        _writer = None
