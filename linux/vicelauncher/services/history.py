"""FailureHistory: the last few failures per port, so a repeating one can be named as such."""

from __future__ import annotations

import datetime as _dt
import json
import os
from typing import List, Optional

from . import paths
from .fs_util import write_atomic

LIMIT = 50


def _file() -> str:
    return os.path.join(paths.local_root(), "failures.json")


def _read() -> List[dict]:
    try:
        with open(_file(), encoding="utf-8-sig") as f:
            data = json.load(f)
        return [x for x in data if isinstance(x, dict)] if isinstance(data, list) else []
    except (OSError, ValueError):
        return []


def record(port_id: str, name: str, stage: str, message: str) -> None:
    try:
        entries = _read()
        entries.append({
            "utc": _dt.datetime.now(_dt.timezone.utc).isoformat(),
            "port": port_id,
            "name": name,
            "stage": stage,
            "message": (message or "")[:400],
        })
        paths.ensure_local()
        write_atomic(_file(), json.dumps(entries[-LIMIT:], indent=2, ensure_ascii=False))
    except OSError:
        pass


def earlier(port_id: str, message: str, ignore_last: bool = True) -> Optional[dict]:
    """An earlier failure with the same first line, if there is one."""
    first = (message or "").strip().splitlines()[0][:120] if (message or "").strip() else ""
    if not first:
        return None
    same = [e for e in _read() if e.get("port") == port_id and
            (e.get("message") or "").strip().splitlines()[0][:120] == first]
    if ignore_last and same:
        same = same[:-1]
    return same[-1] if same else None
