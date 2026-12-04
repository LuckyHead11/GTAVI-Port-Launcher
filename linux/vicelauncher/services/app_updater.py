"""AppUpdater: checks this repository's releases.

The Windows build downloads and runs an installer. Releases ship no Linux package, so on Linux
an update is a *notification*: the dialog shows the notes and opens the release page. When the
launcher runs from a git checkout, the dialog also shows the exact command that updates it; it
never rewrites the checkout by itself.
"""

from __future__ import annotations

import json
import os
import re
from dataclasses import dataclass
from typing import Optional

from .. import REPO_ROOT, VERSION
from . import http
from .launcher import run_capture

REPO = "LuckyHead11/ViceLauncher"


def parse_version(text: str) -> tuple:
    nums = re.findall(r"\d+", (text or "").lstrip("vV"))
    return tuple(int(n) for n in nums[:4]) or (0,)


def current() -> tuple:
    return parse_version(VERSION)


@dataclass
class AppRelease:
    tag: str
    name: str
    notes: str
    asset_name: str
    asset_url: str
    size: int
    digest: Optional[str]
    html_url: str

    @property
    def version(self) -> tuple:
        return parse_version(self.tag)


def latest() -> Optional[AppRelease]:
    status, _h, raw = http.request(f"https://api.github.com/repos/{REPO}/releases/latest",
                                   {"Accept": "application/vnd.github+json"}, timeout=20)
    if status != 200:
        return None
    root = json.loads(raw.decode("utf-8", errors="replace"))
    tag = root.get("tag_name") or ""
    if not tag:
        return None
    assets = [a for a in (root.get("assets") or []) if isinstance(a, dict)]
    in_appimage = bool(os.environ.get("APPIMAGE"))
    preferred = (".appimage", ".tar.gz", ".zip") if in_appimage else (".tar.gz", ".appimage", ".zip")
    pick = None
    for ext in preferred:
        pick = next((a for a in assets if (a.get("name") or "").lower().endswith(ext)
                     and "linux" in (a.get("name") or "").lower()), None)
        if pick is not None:
            break
    if pick is None:
        pick = assets[0] if assets else {}
    rel = AppRelease(tag, root.get("name") or "", root.get("body") or "", pick.get("name") or "",
                     pick.get("browser_download_url") or "", int(pick.get("size") or 0),
                     pick.get("digest") or None, root.get("html_url") or f"https://github.com/{REPO}/releases")
    return rel if _newer(rel.version, current()) else None


def _newer(a: tuple, b: tuple) -> bool:
    n = max(len(a), len(b))
    return tuple(list(a) + [0] * (n - len(a))) > tuple(list(b) + [0] * (n - len(b)))


def is_git_checkout() -> bool:
    return os.path.isdir(os.path.join(REPO_ROOT, ".git"))


def update_hint() -> str:
    if os.environ.get("APPIMAGE"):
        return "Download the new Linux AppImage from GitHub Releases and replace this file."
    if is_git_checkout():
        return f"cd {REPO_ROOT} && git pull --ff-only"
    return "Download the new Linux release archive from GitHub Releases and replace this folder."


def can_self_update() -> bool:
    """Only the AppImage can replace itself in place; packages need root and a package manager."""
    return bool(os.environ.get("APPIMAGE")) and os.access(os.environ["APPIMAGE"], os.W_OK)


def install_appimage(release: AppRelease) -> tuple:
    """Download, verify and swap the running AppImage. The old file is only replaced on success."""
    target = os.environ.get("APPIMAGE") or ""
    if not target or not release.asset_url:
        return False, "this build cannot update itself"
    if not (release.asset_name or "").lower().endswith(".appimage"):
        return False, "the release has no AppImage asset"
    digest = (release.digest or "").strip().lower()
    if not digest.startswith("sha256:") or len(digest) != 71:
        return False, "the release has no sha256 digest to check against"

    import hashlib
    import tempfile
    import urllib.request

    expected = digest[len("sha256:"):]
    folder = os.path.dirname(os.path.abspath(target))
    fd, temp = tempfile.mkstemp(prefix=".vicelauncher-", suffix=".AppImage", dir=folder)
    try:
        with os.fdopen(fd, "wb") as out:
            request = urllib.request.Request(release.asset_url, headers={"User-Agent": f"ViceLauncher/{VERSION}"})
            with urllib.request.urlopen(request, timeout=120) as res:
                while True:
                    chunk = res.read(1 << 20)
                    if not chunk:
                        break
                    out.write(chunk)
        got = hashlib.sha256(open(temp, "rb").read()).hexdigest()
        if got != expected:
            os.unlink(temp)
            return False, "the downloaded file did not match its sha256"
        os.chmod(temp, 0o755)
        os.replace(temp, target)
        return True, "installed; it takes effect the next time you open the launcher"
    except Exception as ex:  # noqa: BLE001
        try:
            if os.path.exists(temp):
                os.unlink(temp)
        except OSError:
            pass
        return False, str(ex)


def checkout_clean() -> bool:
    out = run_capture(["git", "status", "--porcelain"], REPO_ROOT)
    return out is not None and out.strip() == ""
