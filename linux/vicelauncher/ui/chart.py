"""ChartSurface: a small live line chart — last N samples, a soft area under the line, two hairlines."""

from __future__ import annotations

import math
from collections import deque

from gi.repository import Gdk, Gtk


def _rgb(hex_color: str):
    rgba = Gdk.RGBA()
    rgba.parse(hex_color)
    return rgba.red, rgba.green, rgba.blue


class ChartSurface(Gtk.DrawingArea):
    def __init__(self, stroke: str = "#7B5CFF", grid: str = "#2A2F36", capacity: int = 90, maximum: float = 100,
                 height: int = 56) -> None:
        super().__init__()
        self.capacity = capacity
        self.maximum = maximum
        self.stroke = stroke
        self.grid = grid
        self._values: deque = deque(maxlen=capacity)
        self.set_content_height(height)
        self.set_hexpand(True)
        self.set_draw_func(self._draw)

    def add(self, value: float) -> None:
        v = value if isinstance(value, (int, float)) and math.isfinite(value) else 0.0
        self._values.append(max(0.0, min(self.maximum, v)))
        self.queue_draw()

    def clear(self) -> None:
        self._values.clear()
        self.queue_draw()

    def set_grid(self, grid: str) -> None:
        self.grid = grid
        self.queue_draw()

    def _draw(self, _area, cr, width: int, height: int) -> None:
        if width <= 1 or height <= 1:
            return
        gr, gg, gb = _rgb(self.grid)
        cr.set_source_rgb(gr, gg, gb)
        cr.set_line_width(1)
        cr.move_to(0, math.floor(height * 0.5) + 0.5)
        cr.line_to(width, math.floor(height * 0.5) + 0.5)
        cr.move_to(0, height - 0.5)
        cr.line_to(width, height - 0.5)
        cr.stroke()

        values = list(self._values)
        if len(values) < 2:
            return
        step = width / max(1, self.capacity - 1)
        offset = width - (len(values) - 1) * step
        pts = [(offset + i * step, height - v / self.maximum * height) for i, v in enumerate(values)]

        r, g, b = _rgb(self.stroke)
        cr.move_to(pts[0][0], height)
        for x, y in pts:
            cr.line_to(x, y)
        cr.line_to(pts[-1][0], height)
        cr.close_path()
        cr.set_source_rgba(r, g, b, 38 / 255)
        cr.fill()

        cr.move_to(*pts[0])
        for x, y in pts[1:]:
            cr.line_to(x, y)
        cr.set_source_rgb(r, g, b)
        cr.set_line_width(1.6)
        cr.set_line_join(1)  # round
        cr.stroke()
