"""Notifier: desktop notifications through notify-send (libnotify); silently does nothing without it."""

from __future__ import annotations

import os
import shutil
import subprocess

from .. import resource


def open_uri(target: str) -> bool:
    """xdg-open a URL or folder without blocking."""
    opener = shutil.which("xdg-open") or shutil.which("gio")
    if not opener:
        return False
    argv = [opener, "open", target] if opener.endswith("gio") else [opener, target]
    try:
        subprocess.Popen(argv, stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
                         start_new_session=True)
        return True
    except OSError:
        return False


class Notifier:
    def notify(self, title: str, body: str) -> bool:
        exe = shutil.which("notify-send")
        if not exe:
            return False
        argv = [exe, "--app-name=ViceLauncher", "--expire-time=6000"]
        icon = resource("logo.png")
        if os.path.isfile(icon):
            argv.append("--icon=" + icon)
        argv += [title, body]
        try:
            subprocess.Popen(argv, stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
                             start_new_session=True)
            return True
        except OSError:
            return False

    def dispose(self) -> None:
        pass
