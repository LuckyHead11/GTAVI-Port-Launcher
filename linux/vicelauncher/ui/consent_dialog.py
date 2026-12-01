"""ConsentDialog: the one question about sharing anonymous counts, in two steps.

Step two exists only for the people who said no: it answers the doubt that made them say it,
and a second no is final — the launcher never asks again, including after an update.
"""

from __future__ import annotations

from typing import Callable, Optional

from gi.repository import GLib, Gtk

from .. import VERSION
from ..services import board, port_store
from .widgets import PrimaryButton, box, button, label, margins, open_uri, style_window

HEAD_ONE = "Help make the ports' progress public?"
BODY_ONE = (
    "ViceLauncher can send a small report now and then: the CPU, RAM and GPU of this PC, on "
    "Linux the name of your distribution, which port you have open, and how well it ran. It appears on the board with everyone else's, so "
    "people can see which ports are worth trying.\n\n"
    "Never sent: your name or account, your game folder, your saves, your logs. Your IP address "
    "is never recorded — the board keeps no access log."
)

HEAD_TWO = "All of it is public"
BODY_TWO = (
    "Every field the launcher would send is published on the board, and you can read the whole "
    "list — with an example — before you decide.\n\n"
    "Nothing in it is tied to your name, your account, or a machine beyond its CPU, RAM and GPU. "
    "There is no way to trace a report back to a person."
)


class ConsentDialog(Gtk.Window):
    def __init__(self, app: Gtk.Application, settings, on_done: Optional[Callable[[], None]] = None):
        super().__init__(application=app, title="Anonymous data")
        style_window(self)
        self.set_default_size(580, -1)
        self.set_resizable(False)

        self._settings = settings
        self._on_done = on_done
        self._answered = False

        self._stack = Gtk.Stack()
        self._stack.add_named(self._page_one(), "one")
        self._stack.add_named(self._page_two(), "two")
        self.set_child(margins(self._stack, 24, 28, 22, 28))
        self.connect("close-request", self._on_close)

    # ---------------------------------------------------------------- pages

    def _page_one(self) -> Gtk.Widget:
        page = box(True, 0)
        page.append(label(HEAD_ONE, "h-big", wrap=True))
        page.append(margins(label(BODY_ONE, wrap=True, max_chars=72), top=12))

        row = box(False, 8)
        row.set_halign(Gtk.Align.END)
        row.append(button("Not now", "ghost", self._later))
        row.append(button("No thanks", "secondary", self._show_second))
        share = PrimaryButton("Share anonymously", self._share)
        share.widget.set_size_request(160, -1)
        row.append(share.widget)
        page.append(margins(row, top=22))
        return page

    def _page_two(self) -> Gtk.Widget:
        page = box(True, 0)
        page.append(label(HEAD_TWO, "h-big", wrap=True))
        page.append(margins(label(BODY_TWO, wrap=True, max_chars=72), top=12))

        link = Gtk.LinkButton(uri=board.base_url(self._settings) + "/privacy",
                              label="Every field, before you answer")
        link.set_halign(Gtk.Align.START)
        page.append(margins(link, top=14))

        row = box(False, 8)
        row.set_halign(Gtk.Align.END)
        row.append(button("Back", "ghost", self._show_first))
        row.append(button("No, don't ask again", "secondary", self._refuse))
        change = PrimaryButton("Change my mind", self._share)
        change.widget.set_size_request(160, -1)
        row.append(change.widget)
        page.append(margins(row, top=22))
        return page

    # ---------------------------------------------------------------- answers

    def _show_second(self) -> None:
        self._stack.set_visible_child_name("two")

    def _show_first(self) -> None:
        self._stack.set_visible_child_name("one")

    def _share(self) -> None:
        self._finish(True)

    def _refuse(self) -> None:
        self._finish(False)

    def _later(self) -> None:
        self._finish(None)

    def _finish(self, answer: Optional[bool]) -> None:
        self._answered = True
        self._settings.share_asked_version = VERSION
        if answer is not None:
            self._settings.share_data = answer
            if answer:
                board.install_id(self._settings)
        port_store.save_settings(self._settings)
        if answer is True:
            board.start(self._settings)
        self.close()

    def _on_close(self, *_):
        if not self._answered:
            # The window's own close button means "ask me later", not a decision.
            self._settings.share_asked_version = VERSION
            port_store.save_settings(self._settings)
        if self._on_done is not None:
            done, self._on_done = self._on_done, None
            GLib.idle_add(lambda: (done(), False)[1])
        return False
