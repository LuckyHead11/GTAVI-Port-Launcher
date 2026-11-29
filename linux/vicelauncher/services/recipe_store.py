"""RecipeStore: reads the repository's own Recipes/*.json (shared with the Windows build)."""

from __future__ import annotations

import json
import os

from .. import resource
from ..model import Recipe, SourceSpec


def recipes_dir() -> str:
    return os.environ.get("VICELAUNCHER_RECIPES") or resource("Recipes")


def has_recipe(pid: str) -> bool:
    """True only when this build ships a recipe of its own, not the generic fallback."""
    from . import runners
    return runners.has(pid) or os.path.isfile(os.path.join(recipes_dir(), pid + ".json"))


def load(pid: str) -> Recipe:
    from . import runners
    runner = runners.recipe(pid)
    if runner is not None:
        return runner
    path = os.path.join(recipes_dir(), pid + ".json")
    if not os.path.isfile(path):
        generic = os.path.join(recipes_dir(), "_generic.json")
        if os.path.isfile(generic):
            g = _read(generic)
            g.id = pid
            return g
        return Recipe(id=pid, source=SourceSpec(type="manual"))
    return _read(path)


def _read(path: str) -> Recipe:
    with open(path, encoding="utf-8-sig") as f:
        recipe = Recipe.from_json(json.load(f))
    for flag in recipe.flags:
        flag.is_checked = flag.default == "1" or (flag.default or "").lower() == "true"
        flag.value = None if flag.kind == "Switch" else flag.default
    return recipe
