"""Diagnostics: a zip of the logs and settings, with the same redaction the report body uses."""

from __future__ import annotations

import datetime as _dt
import json
import os
import zipfile
from typing import Optional

from ..model import Effort, Settings
from . import error_reporter, paths


def _add_text(z: zipfile.ZipFile, name: str, text: str, effort: Optional[Effort], s: Settings) -> None:
    z.writestr(name, error_reporter.sanitize(text, effort, s))


def save(s: Settings, effort: Optional[Effort], report_text: str, extra: Optional[dict] = None) -> str:
    """Writes the diagnostics archive and returns its path."""
    out = paths.diagnostics_dir(s)
    os.makedirs(out, exist_ok=True)
    stamp = _dt.datetime.now().strftime("%Y%m%d-%H%M%S")
    label = (effort.id if effort else "launcher")
    path = os.path.join(out, f"{stamp}-{label}-diagnostics.zip")

    with zipfile.ZipFile(path, "w", zipfile.ZIP_DEFLATED) as z:
        _add_text(z, "report.txt", report_text or "", effort, s)
        try:
            _add_text(z, "settings.json", json.dumps(s.to_json(), indent=2), effort, s)
        except (TypeError, ValueError):
            pass
        if extra:
            for name, value in extra.items():
                _add_text(z, name, value if isinstance(value, str) else json.dumps(value, indent=2), effort, s)

        if effort is not None:
            port = paths.port_dir(s, effort.id)
            for name in ("state.json", "options.json", "flags.json", "prefs.json"):
                src = os.path.join(port, name)
                try:
                    with open(src, encoding="utf-8-sig") as f:
                        _add_text(z, name, f.read(), effort, s)
                except OSError:
                    pass
            logs = paths.logs_dir(s, effort.id)
            if os.path.isdir(logs):
                for name in sorted(os.listdir(logs))[-5:]:
                    try:
                        with open(os.path.join(logs, name), encoding="utf-8", errors="replace") as f:
                            _add_text(z, "logs/" + name, f.read(), effort, s)
                    except OSError:
                        pass

        for name in ("crash.log", "selftest.log"):
            src = os.path.join(paths.local_root(), name)
            try:
                with open(src, encoding="utf-8", errors="replace") as f:
                    _add_text(z, name, f.read()[-20000:], effort, s)
            except OSError:
                pass

    return path
