"""SystemMonitor: CPU, RAM, GPU and VRAM once a second, never blocking the caller.

CPU comes from /proc/stat deltas and RAM from /proc/meminfo. NVIDIA numbers come from nvidia-smi,
which can take a few hundred milliseconds, so it runs on a background thread and sample() returns
the latest finished reading. AMD numbers come straight from amdgpu's sysfs files.
"""

from __future__ import annotations

import os
import shutil
import subprocess
import threading
import time
from dataclasses import dataclass
from typing import Optional

from .system_info import drm_cards, meminfo


@dataclass
class Metrics:
    cpu_percent: float
    ram_used_gb: float
    ram_total_gb: float
    gpu_percent: float
    vram_used_gb: float
    vram_total_gb: float


def _read_int(path: str) -> Optional[int]:
    try:
        with open(path) as f:
            return int(f.read().strip())
    except (OSError, ValueError):
        return None


class SystemMonitor:
    def __init__(self, vram_total_gb: float = 0) -> None:
        self._vram_total_gb = float(vram_total_gb or 0)
        self._prev: Optional[tuple] = None
        self._nvidia_smi = shutil.which("nvidia-smi")
        self._gpu = (0.0, 0.0, 0.0)  # percent, used GB, total GB
        self._gpu_busy = False
        self._gpu_lock = threading.Lock()
        self._amd = None
        if self._nvidia_smi is None:
            amd = [c for c in drm_cards() if c["vendor"] == "AMD"]
            if amd:
                self._amd = max(amd, key=lambda c: c["vram"])["device"]
        self._closed = False

    # ---------------------------------------------------------------------------------- cpu / ram

    def _cpu_percent(self) -> float:
        try:
            with open("/proc/stat") as f:
                parts = f.readline().split()
        except OSError:
            return 0.0
        if not parts or parts[0] != "cpu":
            return 0.0
        vals = [int(x) for x in parts[1:]]
        idle = vals[3] + (vals[4] if len(vals) > 4 else 0)      # idle + iowait
        total = sum(vals[:8])                                     # guest time is already in user
        prev, self._prev = self._prev, (idle, total)
        if prev is None:
            return 0.0
        d_total = total - prev[1]
        if d_total <= 0:
            return 0.0
        return max(0.0, min(100.0, 100.0 * (1.0 - (idle - prev[0]) / d_total)))

    # ---------------------------------------------------------------------------------- gpu

    def _refresh_nvidia(self) -> None:
        try:
            p = subprocess.run([self._nvidia_smi, "--query-gpu=utilization.gpu,memory.used,memory.total",
                                "--format=csv,noheader,nounits"], stdin=subprocess.DEVNULL,
                               stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, timeout=3)
            best = None
            for line in p.stdout.decode("utf-8", errors="replace").strip().splitlines():
                cells = [c.strip() for c in line.split(",")]
                if len(cells) < 3:
                    continue
                try:
                    util, used, total = float(cells[0]), float(cells[1]), float(cells[2])
                except ValueError:
                    continue
                if best is None or total > best[2]:
                    best = (util, used / 1024, total / 1024)
            if best is not None:
                with self._gpu_lock:
                    self._gpu = best
        except (OSError, subprocess.TimeoutExpired):
            pass
        finally:
            self._gpu_busy = False

    def _gpu_sample(self) -> tuple:
        if self._nvidia_smi is not None:
            if not self._gpu_busy and not self._closed:
                self._gpu_busy = True
                threading.Thread(target=self._refresh_nvidia, daemon=True).start()
            with self._gpu_lock:
                return self._gpu
        if self._amd is not None:
            busy = _read_int(os.path.join(self._amd, "gpu_busy_percent")) or 0
            used = (_read_int(os.path.join(self._amd, "mem_info_vram_used")) or 0) / 1024 ** 3
            total = (_read_int(os.path.join(self._amd, "mem_info_vram_total")) or 0) / 1024 ** 3
            return float(busy), used, total
        return 0.0, 0.0, 0.0

    def sample(self) -> Metrics:
        cpu = self._cpu_percent()
        mem = meminfo()
        total = mem.get("MemTotal", 0)
        avail = mem.get("MemAvailable", mem.get("MemFree", 0))
        gpu, vram_used, vram_total = self._gpu_sample()
        return Metrics(cpu, (total - avail) / 1024 ** 3, total / 1024 ** 3, max(0.0, min(100.0, gpu)),
                       vram_used, vram_total or self._vram_total_gb)

    def wait_for_gpu(self, timeout: float = 3.0) -> None:
        """Blocks until the first background GPU reading lands (self-test and CLI only)."""
        deadline = time.monotonic() + timeout
        self._gpu_sample()
        while self._gpu_busy and time.monotonic() < deadline:
            time.sleep(0.05)

    def dispose(self) -> None:
        self._closed = True
