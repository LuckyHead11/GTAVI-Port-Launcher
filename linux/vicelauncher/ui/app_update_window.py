"""AppUpdateWindow: release notes for a newer ViceLauncher. On Linux it never self-installs: it opens the
release page, and for a git checkout shows (and copies) the one command that updates it."""

from __future__ import annotations

from typing import Optional

from gi.repository import Gtk

from .. import VERSION
from ..services import app_updater
from .widgets import PrimaryButton, box, button, copy_text, label, margins, open_uri, scrolled, style_window, text_view


class AppUpdateWindow(Gtk.Window):
    def __init__(self, parent: Optional[Gtk.Window], release: app_updater.AppRelease) -> None:
        super().__init__(title="Update ViceLauncher")
        style_window(self)
        if parent is not None:
            self.set_transient_for(parent)
            self.set_application(parent.get_application())
        self.set_modal(True)
        self.set_default_size(600, 520)
        self.release = release
        self.updated = False

        root = margins(box(True, 0), 22, 24, 18, 24)
        root.append(label(f"ViceLauncher {release.tag} is available", "h-big", wrap=True))
        root.append(margins(label(f"You have {VERSION} · {release.name or release.tag}", "meta"), top=4, bottom=14))
        root.append(margins(label("WHAT CHANGED", "h2"), bottom=8))
        tv = text_view("notes", wrap=True)
        tv.get_buffer().set_text(release.notes.strip() or "No release notes were published.")
        sw = scrolled(tv)
        sw.set_vexpand(True)
        sw.add_css_class("logframe")
        root.append(sw)

        hint = app_updater.update_hint()
        self.hint = hint
        root.append(margins(label("This Linux build updates from its source folder:" if app_updater.is_git_checkout()
                                  else "Releases ship no Linux package yet:", "meta", wrap=True), top=12))
        root.append(margins(label(hint, "mono", wrap=True, selectable=True), top=4))

        self.status = margins(label(release.asset_name or "", "meta"), top=8)
        root.append(self.status)

        row = box(False, 8)
        row.set_halign(Gtk.Align.END)
        margins(row, top=12)
        row.append(button("Later", "ghost", self.close))
        if app_updater.is_git_checkout():
            row.append(button("Copy command", "secondary", self._copy))
        self.open = PrimaryButton("Open release page", self._open)
        row.append(self.open.widget)
        root.append(row)
        self.set_child(root)

    def _copy(self) -> None:
        self.status.set_text("Command copied. Run it, then restart ViceLauncher." if copy_text(self, self.hint)
                             else "Could not copy.")

    def _open(self) -> None:
        open_uri(self, self.release.html_url)
        self.status.set_text("Opened the release page in your browser.")
