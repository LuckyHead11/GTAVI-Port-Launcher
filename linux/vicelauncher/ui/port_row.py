"""PortRow: one line of the ports table — the model state and the widgets that show it."""

from __future__ import annotations

import datetime as _dt
from typing import Optional

from gi.repository import Gtk

from ..model import READY_PHASES, Effort, PortState, fmt0, fmt1
from ..services import hails, recipe_store
from .widgets import box, chip, label

# rank, port, gpu, fit, speed, graphics, progress, version, size, dot
COLS = (34, -1, 84, 52, 74, 84, 76, 118, 72, 20)

UNKNOWN, CHECKING, CURRENT, AVAILABLE = "Unknown", "Checking", "Current", "Available"


def sized(w: Gtk.Widget, width: int) -> Gtk.Widget:
    if width > 0:
        w.set_size_request(width, -1)
    else:
        w.set_hexpand(True)
    return w


class PortRow:
    def __init__(self, effort: Effort, state: PortState, is_best: bool) -> None:
        self.effort = effort
        self.phase = state.phase
        self.is_best = is_best
        self.update_state = UNKNOWN
        self.checked_at: Optional[_dt.datetime] = None
        self.update_url: Optional[str] = None
        self.latest_ref: Optional[str] = None
        self.version_line = ""
        self.version_detail = ""
        self.rank = f"{effort.rank:02d}"
        self.size_text = "–"
        self.order = effort.rank
        self._build()
        self.refresh()

    # ---------------------------------------------------------------------------------- derived

    @property
    def name(self) -> str:
        return self.effort.name

    @property
    def needs_update(self) -> bool:
        return self.update_state == AVAILABLE

    @property
    def version_short(self) -> str:
        cut = self.version_line.find(" · ")
        return self.version_line[:cut] if cut > 0 else self.version_line

    @property
    def is_nvidia(self) -> bool:
        return any("nvidia" in g.lower() for g in self.effort.gpu)

    @property
    def is_amd(self) -> bool:
        return any("amd" in g.lower() or "radeon" in g.lower() for g in self.effort.gpu)

    @property
    def unsupported(self) -> bool:
        return not recipe_store.has_recipe(self.effort.id)

    @property
    def installed(self) -> bool:
        return self.phase in READY_PHASES

    def dot(self):
        if self.update_state == AVAILABLE and self.installed:
            return "warn", "Update available"
        if self.update_state == CHECKING:
            return "muted", "Checking for updates"
        return ("success", "Installed") if self.installed else ("danger", "Not installed")

    # ---------------------------------------------------------------------------------- widgets

    def _build(self) -> None:
        e = self.effort
        self.row = Gtk.ListBoxRow()
        self.row.port = self
        line = box(False, 0)
        line.set_size_request(-1, 36)
        rail = box(False, 0, "rail")
        rail.set_size_request(3, -1)
        line.append(rail)
        cells = box(False, 0)
        cells.set_hexpand(True)
        cells.set_margin_start(13)
        cells.set_margin_end(10)
        line.append(cells)
        self.row.set_child(line)

        self.rank_label = sized(label("", "mono", "muted", "tiny"), COLS[0])
        cells.append(self.rank_label)

        name_box = sized(box(False, 0), COLS[1])
        self.name_label = label(e.name, "semibold", ellipsize=True)
        name_box.append(self.name_label)
        self.best_chip = chip("RECOMMENDED", "accent-text")
        self.best_chip.set_margin_start(8)
        name_box.append(self.best_chip)
        self.update_chip = chip("UPDATE", "warn-text")
        self.update_chip.set_margin_start(6)
        name_box.append(self.update_chip)
        self.warn = label("▲", "warn-text", "small")
        self.warn.set_margin_start(7)
        self.warn.set_tooltip_text("This port is not supported by this launcher version yet")
        name_box.append(self.warn)
        cells.append(name_box)

        gpu_box = sized(box(False, 4), COLS[2])
        self.nv_chip = chip("NVIDIA", "nvidia-text")
        self.amd_chip = chip("AMD", "amd-text")
        gpu_box.append(self.nv_chip)
        gpu_box.append(self.amd_chip)
        cells.append(gpu_box)

        self.fit_label = sized(label("", "mono12", xalign=1), COLS[3])
        self.fps_label = sized(label("", "mono12", xalign=1), COLS[4])
        self.gfx_label = sized(label("", "mono12", xalign=1), COLS[5])
        self.pct_label = sized(label("", "mono12", "muted", xalign=1), COLS[6])
        for w in (self.fit_label, self.fps_label, self.gfx_label, self.pct_label):
            cells.append(w)
        self.version_label = sized(label("", "mono", "muted", ellipsize=True), COLS[7])
        self.version_label.set_margin_start(10)
        self.version_label.set_size_request(COLS[7] - 10, -1)
        cells.append(self.version_label)
        self.size_label = sized(label("", "mono", "muted", "tiny", xalign=1), COLS[8])
        cells.append(self.size_label)
        dot_host = sized(box(False, 0), COLS[9])
        self.dot_widget = box(False, 0, "dot")
        self.dot_widget.set_valign(Gtk.Align.CENTER)
        self.dot_widget.set_margin_start((COLS[9] - 6) // 2)
        dot_host.append(self.dot_widget)
        cells.append(dot_host)

    def refresh(self) -> None:
        e = self.effort
        # A hails row has no measurements of its own; the ladder score stands in for the fit and
        # its milestones for the graphics column, and the tooltip says so.
        runs = e.fps > 0 or e.playable >= 1 or e.from_hails
        self.rank_label.set_text(self.rank)
        self.best_chip.set_visible(self.is_best)
        self.update_chip.set_visible(self.needs_update)
        # Only the untested ladder carries a warning; Build Watch and the tracker are measured.
        self.warn.set_visible(self.effort.from_hails)
        self.warn.set_tooltip_text(hails.WARNING if self.effort.from_hails
                                   else "This port is not supported by this launcher version yet")
        self.nv_chip.set_visible(self.is_nvidia)
        self.amd_chip.set_visible(self.is_amd)
        self.fit_label.set_text(str(e.fit) if runs else "–")
        self.fps_label.set_text(f"{fmt0(e.fps)} fps" if e.fps > 0 else "–")
        self.gfx_label.set_text(f"{fmt0(e.render * 100)}%" if e.render > 0 and (e.fps > 0 or e.from_hails) else "–")
        self.pct_label.set_text(f"{fmt1(e.percent)}%")
        self.version_label.set_text(self.version_short)
        self.version_label.set_tooltip_text(self.version_detail or None)
        self.size_label.set_text(self.size_text)
        cls, tip = self.dot()
        for c in ("success", "danger", "warn", "muted"):
            self.dot_widget.remove_css_class(c)
        self.dot_widget.add_css_class(cls)
        self.dot_widget.set_tooltip_text(tip)

        # A port that is not installed keeps its name a shade greyer; there is no chip for it.
        if self.installed:
            self.name_label.remove_css_class("muted")
            self.name_label.set_tooltip_text(None)
        else:
            self.name_label.add_css_class("muted")
            self.name_label.set_tooltip_text("Not installed: the card below has Install")

    # ---------------------------------------------------------------------------------- updates

    def set_size(self, n: int) -> None:
        if n < 0:
            self.size_text = "–"
        elif n >= 1024 ** 3:
            self.size_text = f"{n / 1024 ** 3:.1f} GB"
        elif n >= 10 * 1024 ** 2:
            self.size_text = f"{fmt0(n / 1024 ** 2)} MB"
        else:
            self.size_text = f"{max(1, n // 1024)} KB"
        self.refresh()

    def set_rank(self, rank: int) -> None:
        self.rank = f"{rank:02d}"
        self.refresh()

    def set_checking(self) -> None:
        self.update_state = CHECKING
        self.checked_at = None
        self.version_line = self.version_detail = ""
        self.refresh()

    def set_update(self, needs: bool, url, latest, line: str, detail: str) -> None:
        self.update_state = AVAILABLE if needs else CURRENT
        self.checked_at = _dt.datetime.now(_dt.timezone.utc)
        self.update_url, self.latest_ref = url, latest
        self.version_line, self.version_detail = line, detail
        self.refresh()

    def set_unknown(self) -> None:
        self.update_state = UNKNOWN
        self.checked_at = _dt.datetime.now(_dt.timezone.utc)
        self.version_line = self.version_detail = ""
        self.refresh()

    def set_phase(self, phase: str) -> None:
        self.phase = phase
        self.refresh()

    def update(self, state: PortState) -> None:
        self.phase = state.phase
        self.refresh()
