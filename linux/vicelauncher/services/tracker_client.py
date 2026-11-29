"""TrackerClient: reads portwatch-vi.xyz's tracker.json, with a three-hour cache for offline starts."""

from __future__ import annotations

import datetime as _dt
import json
import os
from dataclasses import dataclass, field
from typing import List, Optional

from ..model import Effort, GroundworkInfo
from . import http, paths, score

URL = "https://portwatch-vi.xyz/data/tracker.json"

# The list shipped with the app: a first start on a blocked network must not look empty.
FALLBACK = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "data",
                        "tracker-fallback.json")


@dataclass
class TrackerResult:
    top: List[Effort] = field(default_factory=list)
    fetched_at: Optional[_dt.datetime] = None
    offline: bool = False
    error: Optional[str] = None
    built_in: bool = False


def _mtime_utc(path: str) -> Optional[_dt.datetime]:
    try:
        return _dt.datetime.fromtimestamp(os.path.getmtime(path), _dt.timezone.utc)
    except OSError:
        return None


def load(force: bool) -> TrackerResult:
    paths.ensure_local()
    cache = paths.tracker_cache()
    stamp = _mtime_utc(cache)
    now = _dt.datetime.now(_dt.timezone.utc)
    # A stamp in the future (clock set back, VM snapshot restored) would count as fresh for ever.
    fresh = stamp is not None and now - _dt.timedelta(hours=3) < stamp < now + _dt.timedelta(minutes=5)

    if not force and fresh:
        cached = _try_parse_file(cache)
        if cached is not None:
            return TrackerResult(cached, _mtime_utc(cache), False, None)

    try:
        text = http.get_text(URL, timeout=25)
        parsed = parse(text)
        if not parsed:
            raise RuntimeError("tracker returned no usable ports")
        os.makedirs(os.path.dirname(cache), exist_ok=True)
        with open(cache, "w", encoding="utf-8") as f:
            f.write(text)
        return TrackerResult(parsed, _mtime_utc(cache), False, None)
    except Exception as ex:  # noqa: BLE001 - offline is a normal state
        cached = _try_parse_file(cache) if os.path.exists(cache) else None
        if cached is not None:
            return TrackerResult(cached, _mtime_utc(cache), True, str(ex))
        built_in = _try_parse_file(FALLBACK) if os.path.isfile(FALLBACK) else None
        if built_in:
            return TrackerResult(built_in, _mtime_utc(FALLBACK), True, str(ex), True)
        return TrackerResult([], None, True, str(ex))


def _try_parse_file(path: str) -> Optional[List[Effort]]:
    try:
        with open(path, encoding="utf-8") as f:
            result = parse(f.read())
        return result or None
    except Exception:  # noqa: BLE001
        return None


def _obj(e, name):
    v = e.get(name) if isinstance(e, dict) else None
    return v if isinstance(v, dict) else {}


def _str(e, name) -> str:
    v = e.get(name) if isinstance(e, dict) else None
    return v if isinstance(v, str) else ""


def _num(e, name) -> float:
    v = e.get(name) if isinstance(e, dict) else None
    return float(v) if isinstance(v, (int, float)) and not isinstance(v, bool) else 0.0


def _val(e, name) -> float:
    """The ladder values are 0, 0.5, 1, true or false depending on the entry."""
    v = e.get(name) if isinstance(e, dict) else None
    if v is True:
        return 1.0
    if isinstance(v, (int, float)) and not isinstance(v, bool):
        return float(v)
    return 0.0


def _bool(e, name) -> bool:
    return isinstance(e, dict) and e.get(name) is True


def _strings(e, name) -> list:
    v = e.get(name) if isinstance(e, dict) else None
    if not isinstance(v, list):
        return []
    return [x for x in v if isinstance(x, str) and x]


def is_safe_id(pid: str) -> bool:
    """The id becomes a folder name under the workspace."""
    if not pid or not pid.strip() or pid in (".", ".."):
        return False
    bad = set('/\\\0<>:"|?*')
    return not any(c in bad or ord(c) < 32 for c in pid)


def parse(text: str) -> List[Effort]:
    result: List[Effort] = []
    doc = json.loads(text)
    efforts = doc.get("efforts") if isinstance(doc, dict) else None
    if not isinstance(efforts, list):
        return result

    for e in efforts:
        if not isinstance(e, dict):
            continue
        repo = _str(e, "repo")
        tier = _str(e, "tier").lower()
        stats = _obj(e, "stats")
        missing = _bool(stats, "missing")
        nuked = isinstance(e.get("nuked"), dict)
        if not repo.strip():
            continue
        if tier not in ("tracked", "watchlist"):
            continue
        if missing or nuked:
            continue

        pid = _str(e, "id")
        if not pid.strip():
            pid = _str(e, "name").lower().replace(" ", "-")
        if not is_safe_id(pid):
            continue

        effort = Effort(
            id=pid, name=_str(e, "name"), repo=repo, approach=_str(e, "approach"),
            target=_str(e, "target"), summary=_str(e, "summary"),
            gpu=_strings(e, "gpu"), highlights=_strings(e, "highlights"),
            blockers=_strings(e, "blockers"), based_on=_strings(e, "basedOn"),
            stars=int(_num(stats, "stars")), missing=missing, nuked=nuked)

        manual = e.get("manualScore")
        if isinstance(manual, (int, float)) and not isinstance(manual, bool):
            effort.manual_score = float(manual)

        gw = e.get("groundwork")
        if isinstance(gw, dict):
            effort.groundwork = GroundworkInfo(_num(gw, "loader"), _num(gw, "shaders"),
                                               _num(gw, "graphics"), _num(gw, "proven"))

        gta = _obj(e, "gta")
        effort.fps = _num(gta, "fps")
        effort.story = _num(gta, "story")
        effort.render = _num(gta, "render")
        effort.stability = _num(gta, "stability")
        effort.loads = _val(gta, "loads")
        effort.boots = _val(gta, "boots")
        effort.menu = _val(gta, "menu")
        effort.world = _val(gta, "world")
        effort.playable = _val(gta, "playable")

        effort.proof_url = _str(_obj(e, "proof"), "url")
        effort.percent = score.percent(effort)
        result.append(effort)

    # The site ranks by score; equal scores go to the project with more stars.
    result.sort(key=lambda x: (-x.percent, -x.stars))
    for i, x in enumerate(result):
        x.rank = i + 1
    return result
