"""Reports: one small file per launch, so a slow session can be looked at afterwards."""

from __future__ import annotations

import datetime as _dt
import json
import os
from typing import Optional

from ..model import Effort, Recipe, Settings
from . import paths


def write_run(s: Settings, effort: Effort, recipe: Recipe, exit_code: Optional[int], elapsed: float,
              output_tail: str, runtime: str) -> Optional[str]:
    try:
        d = paths.reports_dir(s)
        os.makedirs(d, exist_ok=True)
        now = _dt.datetime.now()
        path = os.path.join(d, f"{now:%Y%m%d-%H%M%S}-{effort.id}.json")
        data = {
            "port": effort.id,
            "name": effort.name,
            "repo": effort.repo,
            "startedUtc": (now - _dt.timedelta(seconds=elapsed)).astimezone(_dt.timezone.utc).isoformat(),
            "seconds": round(elapsed, 1),
            "exitCode": exit_code,
            "runtime": runtime,
            "fps": effort.fps,
            "fit": effort.fit,
            "gameFolder": s.game_folder,
            "log": output_tail[-4000:],
        }
        with open(path, "w", encoding="utf-8") as f:
            json.dump(data, f, indent=2, ensure_ascii=False)
        return path
    except (OSError, ValueError):
        return None
