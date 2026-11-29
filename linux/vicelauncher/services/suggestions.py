"""Suggestions: the GitHub issue form, prefilled with a title, a description and the suggestion label."""

from __future__ import annotations

import urllib.parse

REPO = "LuckyHead11/ViceLauncher"
LABEL = "suggestion"


def url(title: str, body: str, version: str, os_name: str) -> str:
    text = (body or "").strip()
    footer = f"\n\n---\nViceLauncher {version} on {os_name}"
    return (f"https://github.com/{REPO}/issues/new?labels={LABEL}"
            "&title=" + urllib.parse.quote((title or "").strip(), safe="")
            + "&body=" + urllib.parse.quote(text + footer, safe=""))
