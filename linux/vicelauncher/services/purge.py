"""--purge: removes what the launcher created (ports and its data folder), never the game.

A user-chosen ports folder on Linux may be a shared place such as ~/Games, so only subfolders that
are recognisably ports (they hold a state.json) are deleted, and the folder itself only when empty.
"""

from __future__ import annotations

import os

from . import paths, port_store
from .fs_util import delete_tree


def purge_workspace(ws: str) -> None:
    if not os.path.isdir(ws):
        return
    for name in os.listdir(ws):
        d = os.path.join(ws, name)
        if os.path.isdir(d) and not os.path.islink(d) and os.path.isfile(os.path.join(d, "state.json")):
            try:
                delete_tree(d)
            except OSError:
                pass
    try:
        os.rmdir(ws)
    except OSError:
        pass


def purge() -> int:
    settings = port_store.load_settings()
    purge_workspace(paths.workspace(settings))
    try:
        delete_tree(paths.local_root())
    except OSError:
        pass
    return 0
