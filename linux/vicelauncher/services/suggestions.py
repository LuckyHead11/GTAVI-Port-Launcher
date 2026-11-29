"""Suggestions: the GitHub issue form, prefilled with a title, a description and the enhancement label."""

from __future__ import annotations

import urllib.parse

REPO = "LuckyHead11/ViceLauncher"
LABEL = "enhancement"
TITLE_PREFIX = "[Suggestion] "

# Browsers and GitHub both get unhappy with very long query strings.
BODY_LIMIT = 4000


def url(title: str, body: str, version: str, os_name: str) -> str:
    text = (body or "").strip()
    if len(text) > BODY_LIMIT:
        text = text[:BODY_LIMIT].rstrip() + "..."
    footer = f"\n\n---\nViceLauncher {version} on {os_name}"
    cleaned = (title or "").strip()
    if cleaned.lower().startswith(TITLE_PREFIX.strip().lower()):
        cleaned = cleaned[len(TITLE_PREFIX):].lstrip()
    return (f"https://github.com/{REPO}/issues/new?labels={LABEL}"
            "&title=" + urllib.parse.quote(TITLE_PREFIX + cleaned, safe="")
            + "&body=" + urllib.parse.quote(text + footer, safe=""))
