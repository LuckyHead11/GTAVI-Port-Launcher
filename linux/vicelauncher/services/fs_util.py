"""FsUtil: deletes a tree without ever following a link out of it.

A port folder holds hardlinks and (as a fallback) symlinks into the user's game, and a Wine prefix
holds dosdevices/z: -> /. shutil.rmtree never follows symlinks and unlinking a hardlink leaves the
other name intact, so the game is safe. File modes are never changed: a hardlinked file shares its
inode with the game, so chmod here would change the user's file.
"""

from __future__ import annotations

import hashlib
import os
import shutil
import stat


def _onexc(func, path, exc):
    # On Linux a delete fails on the parent's mode, not the file's: open the folder and retry once.
    parent = os.path.dirname(path)
    try:
        st = os.lstat(parent)
        os.chmod(parent, stat.S_IMODE(st.st_mode) | stat.S_IWUSR | stat.S_IXUSR | stat.S_IRUSR)
    except OSError:
        raise exc
    try:
        if func in (os.rmdir, os.unlink, os.remove):
            func(path)
        elif os.path.isdir(path) and not os.path.islink(path):
            shutil.rmtree(path)
        else:
            os.unlink(path)
    except FileNotFoundError:
        pass


def delete_tree(path: str) -> None:
    if os.path.islink(path):
        os.unlink(path)
    elif os.path.isdir(path):
        shutil.rmtree(path, onexc=_onexc)
    elif os.path.lexists(path):
        os.unlink(path)


def sha256_file(path: str) -> str:
    """Hex SHA-256 of a file, read in chunks so a large archive does not land in memory."""
    digest = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def dir_size(path: str) -> int:
    """Bytes in regular files under path, not following symlinks."""
    total = 0
    for root, _dirs, files in os.walk(path, followlinks=False):
        for name in files:
            try:
                st = os.lstat(os.path.join(root, name))
                if stat.S_ISREG(st.st_mode):
                    total += st.st_size
            except OSError:
                pass
    return total


def write_atomic(path: str, text: str) -> None:
    """Writes beside the target and swaps, so a crash mid-write cannot truncate the file."""
    tmp = path + ".tmp"
    with open(tmp, "w", encoding="utf-8") as f:
        f.write(text)
        f.flush()
        os.fsync(f.fileno())
    if os.path.exists(path):
        try:
            shutil.copy2(path, path + ".bak")
        except OSError:
            pass
    os.replace(tmp, path)
