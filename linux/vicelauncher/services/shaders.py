"""ShaderPrep: run a port's documented shader warm-up, with Stop, Pause/Resume and a memory guard.

Linux can pause a process where Windows needs NtSuspendProcess: SIGSTOP freezes the whole process
group and SIGCONT resumes it. The guard freezes the warm-up when the PC runs out of memory and
resumes it once the pressure passes, which is the same 1 GB / 1.2 GB rule as the Windows build.
"""

from __future__ import annotations

import os
import shlex
import signal
import threading
import time
from typing import Callable, Optional

from ..model import Recipe, Settings
from . import launcher, paths, prefs
from .cancel import CancelToken

MEM_FLOOR_GB = 1.0
MEM_RESUME_GB = 1.2


def mem_available_gb() -> float:
    try:
        with open("/proc/meminfo", encoding="utf-8") as f:
            for line in f:
                if line.startswith("MemAvailable:"):
                    return int(line.split()[1]) / 1024 / 1024
    except (OSError, ValueError, IndexError):
        pass
    return -1.0


def build_argv(s: Settings, pid: str, recipe: Recipe) -> list:
    exe, args, _label = prefs.shader_command(s, pid, recipe)
    if not exe.strip():
        return []
    exe = os.path.expanduser(exe.strip().replace("\\", "/"))
    port = paths.port_dir(s, pid)
    subs = {"{game}": s.game_folder or "", "{gameExe}": "", "{port}": port}
    if not os.path.isabs(exe):
        exe = os.path.normpath(os.path.join(port, exe))
    text = args or ""
    for key, value in subs.items():
        text = text.replace(key, value)
    try:
        rest = shlex.split(text, posix=True)
    except ValueError:
        rest = text.split()
    return [exe, *rest]


def available(s: Settings, pid: str, recipe: Recipe) -> bool:
    return bool(build_argv(s, pid, recipe))


class ShaderPrep:
    """One warm-up run. `on_line` streams output, `on_status` gets the state line."""

    def __init__(self, s: Settings, pid: str, recipe: Recipe,
                 on_line: Callable[[str], None], on_status: Callable[[str], None]) -> None:
        self.settings = s
        self.pid = pid
        self.recipe = recipe
        self.on_line = on_line
        self.on_status = on_status
        self.cancel = CancelToken()
        self.runner: Optional[launcher.Runner] = None
        self.started = 0.0
        self.paused = False
        self.paused_by_memory = False
        self.finished = False
        self.exit_code: Optional[int] = None
        self._ticker: Optional[threading.Thread] = None
        self._lock = threading.Lock()

    # ------------------------------------------------------------------ control

    def start(self) -> None:
        argv = build_argv(self.settings, self.pid, self.recipe)
        if not argv:
            raise RuntimeError("This port has no warm-up command.")
        if not os.path.isfile(argv[0]):
            raise RuntimeError("The warm-up program is not there yet: " + argv[0])

        self.on_line("Shader warm-up: " + " ".join(shlex.quote(a) for a in argv))
        self.runner = launcher.Runner(argv, paths.port_dir(self.settings, self.pid))
        self.started = time.monotonic()
        self.runner.start()
        self.on_status("Warming shaders · 0:00")
        self._ticker = threading.Thread(target=self._tick, daemon=True)
        self._ticker.start()

        def work():
            try:
                code = self.runner.wait(self.on_line, self.cancel)
            except Exception as ex:  # noqa: BLE001 - reported through the status line
                if isinstance(ex, launcher.OperationCancelled):
                    self.on_line("Shader warm-up stopped.")
                    self.on_status("Shader warm-up stopped.")
                else:
                    self.on_line("Shader warm-up failed: " + str(ex))
                    self.on_status("Shader warm-up failed: " + str(ex))
                code = None
            finally:
                self.finished = True
            self.exit_code = code
            if code is not None:
                self.on_line(f"Shader warm-up exited with {code}.")
                self.on_status("Shader warm-up finished." if code == 0
                               else f"Shader warm-up exited with {code}.")

        threading.Thread(target=work, daemon=True).start()

    def stop(self) -> None:
        self.cancel.cancel()

    def toggle_pause(self) -> None:
        proc = self.runner.proc if self.runner is not None else None
        if proc is None or self.finished:
            return
        with self._lock:
            if self.paused:
                self._signal(signal.SIGCONT)
                self.paused = False
                self.paused_by_memory = False
                self.on_status("Resumed.")
            else:
                self._signal(signal.SIGSTOP)
                self.paused = True
                self.paused_by_memory = False
                self.on_status("Paused.")

    # ------------------------------------------------------------------ internals

    def _signal(self, sig: int) -> None:
        proc = self.runner.proc if self.runner is not None else None
        if proc is None:
            return
        try:
            os.killpg(os.getpgid(proc.pid), sig)
        except OSError:
            try:
                proc.send_signal(sig)
            except OSError:
                pass

    def _tick(self) -> None:
        while not self.finished:
            time.sleep(1.0)
            if self.finished:
                return
            self._guard_memory()
            if not self.paused:
                span = time.monotonic() - self.started
                self.on_status(f"Warming shaders · {int(span // 60)}:{int(span % 60):02d}")

    def _guard_memory(self) -> None:
        if self.finished:
            return
        free = mem_available_gb()
        if free < 0:
            return
        with self._lock:
            if free < MEM_FLOOR_GB and not self.paused:
                self._signal(signal.SIGSTOP)
                self.paused = True
                self.paused_by_memory = True
                self.on_status("Paused: under 1 GB of free memory.")
            elif free > MEM_RESUME_GB and self.paused and self.paused_by_memory:
                self._signal(signal.SIGCONT)
                self.paused = False
                self.paused_by_memory = False
                self.on_status("Resumed with memory free again.")
