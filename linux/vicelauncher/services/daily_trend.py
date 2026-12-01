"""Yesterday's numbers, so a port can say whether it moved.

One entry per day: the build's progress and how many reviews it had. Everything stays on this
machine — it is a memory, not a report.
"""

from __future__ import annotations

import datetime as _dt
import json
import os
from typing import Iterable

from ..model import Effort
from . import paths


def _path() -> str:
    return os.path.join(paths.local_root(), "cache", "trend.json")


def _load() -> dict:
    try:
        with open(_path(), encoding="utf-8") as f:
            data = json.load(f)
        return data if isinstance(data, dict) else {}
    except (OSError, ValueError):
        return {}


def _save(store: dict) -> None:
    try:
        paths.ensure_local()
        os.makedirs(os.path.dirname(_path()), exist_ok=True)
        with open(_path(), "w", encoding="utf-8") as f:
            json.dump(store, f)
    except OSError:
        pass


def apply(efforts: Iterable[Effort]) -> None:
    """+1 when a port moved up since yesterday, -1 down, 0 unchanged or unknown."""
    today = _dt.datetime.now(_dt.timezone.utc).strftime("%Y-%m-%d")
    yesterday = (_dt.datetime.now(_dt.timezone.utc) - _dt.timedelta(days=1)).strftime("%Y-%m-%d")

    store = _load()
    before = store.get(yesterday) or {}
    now: dict = {}

    for effort in efforts:
        if not effort.id:
            continue
        now[effort.id] = {"score": effort.percent, "reviews": effort.board_reviews}
        was = before.get(effort.id)
        if not isinstance(was, dict):
            continue
        score_moved = (effort.percent > float(was.get("score") or 0)) - \
                      (effort.percent < float(was.get("score") or 0))
        reviews_moved = (effort.board_reviews > int(was.get("reviews") or 0)) - \
                        (effort.board_reviews < int(was.get("reviews") or 0))
        effort.trend = score_moved or reviews_moved

    store[today] = now
    for old in sorted((key for key in store if key < today), reverse=True)[14:]:
        store.pop(old, None)
    _save(store)
