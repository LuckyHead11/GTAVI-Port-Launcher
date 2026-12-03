"""ViceLauncher board: the numbers behind the public site.

Standard library only, one SQLite file, one process. It answers four things:
a heartbeat, the board, one review, and the reviews of one port.

Nothing here stores or logs an address, a name, a path or a log line: the only
identifier is the random install id the launcher makes for itself.
"""
from __future__ import annotations

import json
import os
import re
import sqlite3
import sys
import urllib.request
import threading
import time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import parse_qs, urlparse

DB_PATH = os.environ.get("VICEBOARD_DB", "/var/lib/viceboard/board.db")
ADDR = os.environ.get("VICEBOARD_ADDR", "127.0.0.1")
PORT = int(os.environ.get("VICEBOARD_PORT", "8790"))
VERSION = "2.1.2"

ONLINE_WINDOW = 10 * 60      # seen in the last ten minutes
PLAYING_WINDOW = 5 * 60      # and named a port in the last five
BOARD_CACHE_SECONDS = 15
SNAPSHOT_STEP = 15 * 60      # one point every quarter of an hour
RETENTION = 30 * 86400       # a month of history, no more
MAX_HOURS = 24 * 30

# The ports ViceLauncher ships. They are always on the board, even with nobody in them, so a
# reader can see the rating before anyone is playing. Anything else (a runner the user made up)
# can report a heartbeat but can never be reviewed or listed as a port of ours.
PORTS_FILE = os.path.join(os.path.dirname(os.path.abspath(__file__)), "ports.json")
try:
    with open(PORTS_FILE, encoding="utf-8") as _f:
        SHIPPED = json.load(_f)
except (OSError, ValueError):
    SHIPPED = []
SHIPPED_IDS = {port["id"] for port in SHIPPED}

# The site's own scores, read live from buildwatch.online and cached for ten minutes. ports.json
# keeps the last copy, so this failing only means the numbers are a little older.
DOWNLOADS_BASE = "https://vice.kirbybirdies.com/downloads/whiplash/"
BUILDWATCH_URL = "https://buildwatch.online/builds.js"
BUILDWATCH_TTL = 600
_bw = {"at": 0.0, "scores": {}, "checked": 0.0}


def buildwatch_scores() -> dict:
    now = time.time()
    if _bw["scores"] and now - _bw["at"] < BUILDWATCH_TTL:
        return _bw["scores"]
    if now - _bw["checked"] < 60:          # a dead source must not cost every request
        return _bw["scores"]
    _bw["checked"] = now
    try:
        request = urllib.request.Request(BUILDWATCH_URL, headers={"User-Agent": "viceboard/1.2"})
        with urllib.request.urlopen(request, timeout=3) as response:
            text = response.read().decode("utf-8", "replace")
        start, end = text.find("{"), text.rfind("}")
        data = json.loads(text[start:(end + 1)])
        scores = {}
        for project in data.get("projects") or []:
            url = project.get("url") or ""
            if not url.startswith("https://github.com/"):
                continue
            parts = [part for part in url[len("https://github.com/"):].strip("/").split("/") if part]
            if len(parts) < 2:
                continue
            scores[(parts[0] + "/" + parts[1]).lower()] = {
                "score": project.get("score"),
                "verified": bool(project.get("verified")),
            }
        if scores:
            _bw["scores"] = scores
            _bw["at"] = now
    except Exception as ex:  # noqa: BLE001 - the snapshot in ports.json is the fallback
        sys.stderr.write("buildwatch: %r\n" % (ex,))
    return _bw["scores"]
MAX_BODY = 8 * 1024

# The things these ports actually do: they run, but badly. Taken from the ports' own
# issue trackers rather than invented.
ISSUES = {"crash", "fps", "stutter", "black", "missing", "stretched", "lighting", "audio",
          "controller", "loading"}
# How far a build got, in the trackers' own words.
REACHED = {"menu", "prologue", "ingame", "mission"}
OSES = {"windows", "linux"}

# The page lives on GitHub Pages; localhost is for working on it.
PAGES_ORIGIN = "https://luckyhead11.github.io"
LOCAL_ORIGIN = re.compile(r"^http://(localhost|127\.0\.0\.1)(:\d+)?$")

SCHEMA = """
CREATE TABLE IF NOT EXISTS install (
  id            TEXT PRIMARY KEY,
  created_at    INTEGER NOT NULL,
  last_seen     INTEGER NOT NULL,
  os            TEXT NOT NULL,
  app_version   TEXT NOT NULL,
  playing_port  TEXT,
  playing_since INTEGER
);
CREATE INDEX IF NOT EXISTS install_seen ON install(last_seen);

CREATE TABLE IF NOT EXISTS port (
  id         TEXT PRIMARY KEY,
  name       TEXT NOT NULL,
  gpu        TEXT NOT NULL DEFAULT '',
  first_seen INTEGER NOT NULL
);

CREATE TABLE IF NOT EXISTS review (
  id          INTEGER PRIMARY KEY,
  install_id  TEXT NOT NULL,
  port        TEXT NOT NULL,
  day         TEXT NOT NULL,
  verdict     INTEGER NOT NULL,
  fps         INTEGER,
  resolution  TEXT,
  issues      TEXT NOT NULL DEFAULT '',
  cpu         TEXT NOT NULL,
  ram_gb      INTEGER NOT NULL,
  gpu         TEXT NOT NULL,
  os          TEXT NOT NULL,
  app_version TEXT NOT NULL,
  build       TEXT,
  reached     TEXT,
  created_at  INTEGER NOT NULL,
  UNIQUE (install_id, port, day)
);
CREATE INDEX IF NOT EXISTS review_port ON review(port, created_at DESC);

CREATE TABLE IF NOT EXISTS snapshot (
  at       INTEGER PRIMARY KEY,
  online   INTEGER NOT NULL,
  playing  INTEGER NOT NULL,
  windows  INTEGER NOT NULL DEFAULT 0,
  linux    INTEGER NOT NULL DEFAULT 0
);

CREATE TABLE IF NOT EXISTS port_distro (
  install_id TEXT NOT NULL,
  port       TEXT NOT NULL,
  distro     TEXT NOT NULL,
  first_seen INTEGER NOT NULL,
  PRIMARY KEY (install_id, port)
);
CREATE INDEX IF NOT EXISTS port_distro_port ON port_distro(port, distro);

CREATE TABLE IF NOT EXISTS port_snapshot (
  at      INTEGER NOT NULL,
  port    TEXT NOT NULL,
  playing INTEGER NOT NULL,
  PRIMARY KEY (at, port)
);
CREATE INDEX IF NOT EXISTS port_snapshot_port ON port_snapshot(port, at);
"""


class Bad(Exception):
    """A request the server refuses, with the status and message the client gets."""

    def __init__(self, status: int, message: str, extra: dict | None = None):
        super().__init__(message)
        self.status = status
        self.message = message
        self.extra = extra or {}


# ---------------------------------------------------------------- storage

def connect(path: str | None = None) -> sqlite3.Connection:
    conn = sqlite3.connect(path or DB_PATH, timeout=5)
    conn.row_factory = sqlite3.Row
    conn.execute("PRAGMA journal_mode=WAL")
    conn.execute("PRAGMA busy_timeout=5000")
    return conn


def init_db(path: str) -> None:
    parent = os.path.dirname(path)
    if parent:
        os.makedirs(parent, exist_ok=True)
    with connect(path) as conn:
        conn.executescript(SCHEMA)
        columns = {row[1] for row in conn.execute("PRAGMA table_info(review)")}
        if "reached" not in columns:
            conn.execute("ALTER TABLE review ADD COLUMN reached TEXT")


# ---------------------------------------------------------------- validation

def text(value, limit: int, field: str) -> str:
    if value is None:
        return ""
    if not isinstance(value, str):
        raise Bad(400, f"{field} must be a string")
    cleaned = "".join(ch for ch in value if ch.isprintable()).strip()
    return cleaned[:limit]


def ident(value, field: str, limit: int = 64) -> str:
    got = text(value, limit, field)
    if not re.fullmatch(r"[A-Za-z0-9._-]{6,%d}" % limit, got):
        raise Bad(400, f"{field} is not a valid id")
    return got


def number(value, field: str, low: int, high: int) -> int:
    try:
        got = int(value)
    except (TypeError, ValueError):
        raise Bad(400, f"{field} must be a number") from None
    if not low <= got <= high:
        raise Bad(400, f"{field} must be between {low} and {high}")
    return got


def day_of(epoch: int) -> str:
    return time.strftime("%Y-%m-%d", time.gmtime(epoch))


_prune_lock = threading.Lock()
_last_prune = 0
PRUNE_AFTER = 90 * 86400  # installs not seen for 90 days are dropped, as the privacy page says


def prune(conn: sqlite3.Connection, now: int) -> None:
    """Forget installs nobody has seen in a while. At most once an hour."""
    global _last_prune
    with _prune_lock:
        if now - _last_prune < 3600:
            return
        _last_prune = now
    conn.execute("DELETE FROM install WHERE last_seen < ?", (now - PRUNE_AFTER,))
    conn.execute("DELETE FROM port_distro WHERE install_id NOT IN (SELECT id FROM install)")
    conn.commit()


def next_day_epoch(epoch: int) -> int:
    return (epoch // 86400 + 1) * 86400


# ---------------------------------------------------------------- operations

def heartbeat(conn: sqlite3.Connection, body: dict, now: int) -> None:
    install = ident(body.get("install"), "install")
    os_name = text(body.get("os"), 12, "os").lower()
    if os_name not in OSES:
        raise Bad(400, "os must be windows or linux")
    version = text(body.get("version"), 20, "version")
    # Linux only: which distribution ran it. Windows sends nothing here, and nothing is invented.
    distro = text(body.get("distro"), 40, "distro")

    port = body.get("port")
    port_id = ident(port, "port") if port else None
    playing_since = now if port_id else None

    if port_id:
        # First name and family win, so a stranger cannot rename someone's port.
        conn.execute(
            "INSERT OR IGNORE INTO port (id, name, gpu, first_seen) VALUES (?, ?, ?, ?)",
            (port_id, text(body.get("name"), 80, "name") or port_id,
             text(body.get("gpu"), 16, "gpu"), now),
        )
        if distro:
            # One machine counts once per port, on the distribution it reported from.
            conn.execute(
                "INSERT OR IGNORE INTO port_distro (install_id, port, distro, first_seen)"
                " VALUES (?, ?, ?, ?)", (install, port_id, distro, now))

    row = conn.execute("SELECT playing_port FROM install WHERE id = ?", (install,)).fetchone()
    if row is None:
        conn.execute(
            "INSERT INTO install (id, created_at, last_seen, os, app_version, playing_port, playing_since)"
            " VALUES (?, ?, ?, ?, ?, ?, ?)",
            (install, now, now, os_name, version, port_id, playing_since),
        )
    else:
        keep_since = playing_since
        if port_id and row["playing_port"] == port_id:
            keep_since = conn.execute(
                "SELECT playing_since FROM install WHERE id = ?", (install,)
            ).fetchone()[0]
        conn.execute(
            "UPDATE install SET last_seen = ?, os = ?, app_version = ?,"
            " playing_port = ?, playing_since = ? WHERE id = ?",
            (now, os_name, version, port_id, keep_since, install),
        )
    conn.commit()
    prune(conn, now)
    snapshot(conn, now)


def board(conn: sqlite3.Connection, now: int) -> dict:
    online_since = now - ONLINE_WINDOW
    playing_since = now - PLAYING_WINDOW

    online = conn.execute(
        "SELECT count(*) FROM install WHERE last_seen >= ?", (online_since,)
    ).fetchone()[0]
    installs = conn.execute("SELECT count(*) FROM install").fetchone()[0]
    playing = conn.execute(
        "SELECT count(*) FROM install WHERE last_seen >= ? AND playing_port IS NOT NULL",
        (playing_since,),
    ).fetchone()[0]

    # Windows and Linux, counted apart: the board says which one it is looking at.
    os_online = {row["os"]: row["n"] for row in conn.execute(
        "SELECT os, count(*) AS n FROM install WHERE last_seen >= ? GROUP BY os", (online_since,))}
    os_installs = {row["os"]: row["n"] for row in conn.execute(
        "SELECT os, count(*) AS n FROM install GROUP BY os")}
    systems = {
        name: {"online": os_online.get(name, 0), "installs": os_installs.get(name, 0)}
        for name in ("windows", "linux")
    }

    rows = conn.execute(
        """
        SELECT p.id, p.name, p.gpu,
               (SELECT count(*) FROM install i
                 WHERE i.playing_port = p.id AND i.last_seen >= :playing) AS playing,
               (SELECT count(*) FROM install i
                 WHERE i.playing_port = p.id AND i.last_seen >= :online) AS online,
               (SELECT count(*) FROM review r WHERE r.port = p.id) AS reviews,
               (SELECT avg(r.verdict) FROM review r
                 WHERE r.port = p.id AND r.created_at >= :cut) AS recent_verdict,
               (SELECT avg(r.verdict) FROM review r WHERE r.port = p.id) AS verdict
          FROM port p
        """,
        {"playing": playing_since, "online": online_since, "cut": now - 15 * 86400},
    ).fetchall()

    issues: dict[str, dict[str, int]] = {}
    for row in conn.execute("SELECT port, issues FROM review WHERE issues <> ''"):
        tally = issues.setdefault(row["port"], {})
        for name in row["issues"].split(","):
            if name:
                tally[name] = tally.get(name, 0) + 1

    found = {row["id"]: row for row in rows}

    last_review = {row["port"]: row["last"] for row in conn.execute(
        "SELECT port, max(created_at) AS last FROM review GROUP BY port")}
    avg_fps = {row["port"]: row["fps"] for row in conn.execute(
        "SELECT port, avg(fps) AS fps FROM review WHERE fps IS NOT NULL GROUP BY port")}
    stages: dict[str, dict[str, int]] = {}
    for row in conn.execute(
            "SELECT port, reached, count(*) AS n FROM review WHERE reached IS NOT NULL"
            " GROUP BY port, reached"):
        stages.setdefault(row["port"], {})[row["reached"]] = row["n"]
    distros: dict[str, list[dict]] = {}
    for row in conn.execute(
            "SELECT port, distro, count(*) AS n FROM port_distro GROUP BY port, distro"
            " ORDER BY n DESC"):
        distros.setdefault(row["port"], []).append({"name": row["distro"], "count": row["n"]})

    # Per port: the machines that reviewed it, who is in it now, and its own two-week history.
    def top_by_port(column: str) -> dict[str, list[dict]]:
        found: dict[str, list[dict]] = {}
        for row in conn.execute(
                f"SELECT port, {column} AS value, count(*) AS n FROM review"
                f" WHERE {column} <> '' GROUP BY port, {column} ORDER BY n DESC, {column}"):
            found.setdefault(row["port"], []).append({"name": row["value"], "count": row["n"]})
        return {key: rows[:3] for key, rows in found.items()}

    hardware_gpu = top_by_port("gpu")
    hardware_cpu = top_by_port("cpu")
    hardware_ram = top_by_port("ram_gb")

    players: dict[str, dict[str, int]] = {}
    for row in conn.execute(
            "SELECT playing_port AS port, os, count(*) AS n FROM install"
            " WHERE playing_port IS NOT NULL AND last_seen >= ? GROUP BY playing_port, os",
            (playing_since,)):
        players.setdefault(row["port"], {})[row["os"]] = row["n"]

    day_counts: dict[str, dict[str, int]] = {}
    for row in conn.execute(
            "SELECT port, day, count(*) AS n FROM review GROUP BY port, day"):
        day_counts.setdefault(row["port"], {})[row["day"]] = row["n"]
    today = now // 86400
    port_days: dict[str, list[dict]] = {}
    for port_id, counts in day_counts.items():
        port_days[port_id] = [
            {"day": time.strftime("%Y-%m-%d", time.gmtime((today - offset) * 86400)),
             "count": counts.get(time.strftime("%Y-%m-%d", time.gmtime((today - offset) * 86400)), 0)}
            for offset in range(13, -1, -1)
        ]

    scores = buildwatch_scores()

    def entry(port_id: str, name: str, gpu: str) -> dict:
        shipped = next((p for p in SHIPPED if p["id"] == port_id), {})
        downloads = [
            {"label": item.get("label") or item.get("file"),
             "url": DOWNLOADS_BASE + item["file"],
             "bytes": item.get("bytes") or 0,
             "sha256": item.get("sha256") or ""}
            for item in (shipped.get("downloads") or [])
        ]
        live = scores.get((shipped.get("repo") or "").lower(), {})
        score = live.get("score", shipped.get("score"))
        verified = bool(live.get("verified", shipped.get("verified")))
        row = found.get(port_id)
        if row is None:
            return {"id": port_id, "name": name, "gpu": gpu, "online": 0, "playing": 0,
                    "reviews": 0, "verdict": None, "issues": {}, "shipped": True,
                    "score": score, "verified": verified, "last_review": None,
                    "avg_fps": None, "stages": stages.get(port_id, {}), "downloads": downloads,
                    "source": shipped.get("source") or "", "distros": distros.get(port_id, []),
                    "hardware": {"gpu": hardware_gpu.get(port_id, []),
                                 "cpu": hardware_cpu.get(port_id, []),
                                 "ram": hardware_ram.get(port_id, [])},
                    "players": {"windows": players.get(port_id, {}).get("windows", 0),
                                "linux": players.get(port_id, {}).get("linux", 0)},
                    "days": port_days.get(port_id, [])}
        return {
            "id": row["id"],
            "name": row["name"],
            "gpu": row["gpu"],
            "online": row["online"],
            "playing": row["playing"],
            "reviews": row["reviews"],
            "verdict": round(row["recent_verdict"] if row["recent_verdict"] is not None
                             else row["verdict"], 1)
            if (row["recent_verdict"] is not None or row["verdict"] is not None) else None,
            "issues": issues.get(row["id"], {}),
            "shipped": row["id"] in SHIPPED_IDS,
            "score": score,
            "verified": verified,
            "last_review": last_review.get(row["id"]),
            "avg_fps": round(avg_fps[row["id"]], 1) if row["id"] in avg_fps else None,
            "stages": stages.get(row["id"], {}),
            "downloads": downloads,
            "source": shipped.get("source") or "",
            "distros": distros.get(row["id"], []),
            "hardware": {"gpu": hardware_gpu.get(row["id"], []),
                         "cpu": hardware_cpu.get(row["id"], []),
                         "ram": hardware_ram.get(row["id"], [])},
            "players": {"windows": players.get(row["id"], {}).get("windows", 0),
                        "linux": players.get(row["id"], {}).get("linux", 0)},
            "days": port_days.get(row["id"], []),
        }

    # Only the ports the launcher ships, in the order it ships them. A runner somebody made up
    # is counted while it runs, but it is not a port of ours: it is not listed, and it cannot be
    # reviewed. Its name is the user's own text, and this page is public.
    ports = [entry(port["id"], port["name"], port.get("gpu", "")) for port in SHIPPED]

    return {
        "generated_at": now,
        "online": online,
        "installs": installs,
        "playing": playing,
        "systems": systems,
        "reviews": reviews_summary(conn, now),
        "recent": recent_reviews(conn, 6),
        "ports": ports,
    }


def recent_reviews(conn: sqlite3.Connection, limit: int) -> list[dict]:
    """The newest reviews anywhere, so the page has something to read besides counts."""
    return [
        {
            "port": row["port"],
            "name": row["name"] or row["port"],
            "verdict": row["verdict"],
            "cpu": row["cpu"],
            "ram_gb": row["ram_gb"],
            "gpu": row["gpu"],
            "os": row["os"],
            "fps": row["fps"],
            "resolution": row["resolution"],
            "issues": [name for name in (row["issues"] or "").split(",") if name],
            "reached": row["reached"],
            "at": row["created_at"],
        }
        for row in conn.execute(
            """
            SELECT r.port, p.name, r.verdict, r.cpu, r.ram_gb, r.gpu, r.os, r.fps, r.resolution,
                   r.issues, r.reached, r.created_at
              FROM review r LEFT JOIN port p ON p.id = r.port
             ORDER BY r.created_at DESC LIMIT ?
            """,
            (limit,),
        )
    ]


def hardware(conn: sqlite3.Connection) -> dict:
    """The machines behind the reviews: which GPU and CPU run the most ports, and how they did."""
    rows = conn.execute(
        "SELECT port, gpu, cpu, ram_gb, verdict, fps FROM review").fetchall()
    total = len(rows)

    def aggregate(field: str) -> list[dict]:
        found: dict[str, dict] = {}
        for row in rows:
            name = (row[field] or "").strip()
            if not name:
                continue
            item = found.setdefault(name, {"name": name, "reviews": 0, "ports": set(),
                                           "verdict": 0, "fps": []})
            item["reviews"] += 1
            item["ports"].add(row["port"])
            item["verdict"] += row["verdict"] or 0
            if row["fps"]:
                item["fps"].append(row["fps"])
        out = []
        for item in found.values():
            out.append({
                "name": item["name"],
                "reviews": item["reviews"],
                "ports": len(item["ports"]),
                "verdict": round(item["verdict"] / item["reviews"], 1),
                "fps": round(sum(item["fps"]) / len(item["fps"]), 1) if item["fps"] else None,
            })
        return sorted(out, key=lambda x: (-x["reviews"], -x["ports"], x["name"]))

    gpus = aggregate("gpu")
    cpus = aggregate("cpu")

    ram_counts: dict[int, int] = {}
    for row in rows:
        if row["ram_gb"]:
            ram_counts[row["ram_gb"]] = ram_counts.get(row["ram_gb"], 0) + 1
    ram = [{"name": gb, "count": n}
           for gb, n in sorted(ram_counts.items(), key=lambda kv: (-kv[1], kv[0]))]

    names = {row["id"]: row["name"] for row in conn.execute("SELECT id, name FROM port")}
    per_port: dict[str, list] = {}
    for row in rows:
        per_port.setdefault(row["port"], []).append(row)

    def top_of(items: list, field: str) -> str:
        counts: dict[str, int] = {}
        for item in items:
            name = (item[field] or "").strip()
            if name:
                counts[name] = counts.get(name, 0) + 1
        return max(counts, key=counts.get) if counts else ""

    ports = []
    for port_id, items in per_port.items():
        fps = [item["fps"] for item in items if item["fps"]]
        ports.append({
            "id": port_id,
            "name": names.get(port_id, port_id),
            "reviews": len(items),
            "gpu": top_of(items, "gpu"),
            "cpu": top_of(items, "cpu"),
            "fps": round(sum(fps) / len(fps), 1) if fps else None,
        })
    ports.sort(key=lambda x: (-x["reviews"], x["name"]))

    return {
        "reviews": total,
        "gpus": len(gpus),
        "cpus": len(cpus),
        "gpu": gpus[:20],
        "cpu": cpus[:20],
        "gpu_ports": sorted(gpus, key=lambda x: (-x["ports"], -x["reviews"], x["name"]))[:10],
        "cpu_ports": sorted(cpus, key=lambda x: (-x["ports"], -x["reviews"], x["name"]))[:10],
        "ram": ram,
        "ports": ports,
    }


def reviews_summary(conn: sqlite3.Connection, now: int) -> dict:
    """Everything the page shows about reviews: how many, how they land, and what ran them."""
    total = conn.execute("SELECT count(*) FROM review").fetchone()[0]

    verdict = {str(score): 0 for score in range(1, 6)}
    for row in conn.execute("SELECT verdict, count(*) AS n FROM review GROUP BY verdict"):
        verdict[str(row["verdict"])] = row["n"]

    today = now // 86400
    counts = {row["day"]: row["n"] for row in conn.execute(
        "SELECT day, count(*) AS n FROM review GROUP BY day")}
    days = []
    for offset in range(13, -1, -1):
        day = time.strftime("%Y-%m-%d", time.gmtime((today - offset) * 86400))
        days.append({"day": day, "count": counts.get(day, 0)})

    def top(column: str) -> list[dict]:
        return [
            {"name": row[column], "count": row["n"]}
            for row in conn.execute(
                f"SELECT {column}, count(*) AS n FROM review WHERE {column} <> '' "
                f"GROUP BY {column} ORDER BY n DESC, {column} LIMIT 5")
        ]

    return {
        "total": total,
        "verdict": verdict,
        "days": days,
        "cpu": top("cpu"),
        "gpu": top("gpu"),
        "ram": top("ram_gb"),
    }


def review(conn: sqlite3.Connection, body: dict, now: int) -> dict:
    install = ident(body.get("install"), "install")
    port = ident(body.get("port"), "port")

    seen = conn.execute("SELECT 1 FROM install WHERE id = ?", (install,)).fetchone()
    if seen is None:
        raise Bad(422, "the board has not seen this launcher yet")
    if port not in SHIPPED_IDS:
        raise Bad(422, "the board only carries ViceLauncher's own ports")
    known = conn.execute("SELECT 1 FROM port WHERE id = ?", (port,)).fetchone()
    if known is None:
        raise Bad(422, "the board has not seen this port yet")

    verdict = number(body.get("verdict"), "verdict", 1, 5)
    fps = body.get("fps")
    fps = number(fps, "fps", 1, 2000) if fps not in (None, "") else None
    resolution = text(body.get("resolution"), 20, "resolution") or None
    if resolution is not None and not re.fullmatch(r"\d{3,5}x\d{3,5}", resolution):
        raise Bad(400, "resolution must look like 1920x1080")
    issues = sorted({
        name for name in text(body.get("issues"), 200, "issues").split(",")
        if name in ISSUES
    })

    day = day_of(now)
    row = {
        "install": install, "port": port, "day": day, "verdict": verdict,
        "fps": fps, "resolution": resolution, "issues": ",".join(issues),
        "cpu": text(body.get("cpu"), 120, "cpu") or "Unknown CPU",
        "ram_gb": number(body.get("ram_gb") or 0, "ram_gb", 0, 4096),
        "gpu": text(body.get("gpu"), 120, "gpu") or "Unknown GPU",
        "os": text(body.get("os"), 12, "os").lower(),
        "app_version": text(body.get("version"), 20, "version"),
        "build": text(body.get("build"), 60, "build") or None,
        "reached": text(body.get("reached"), 12, "reached") or None,
        "created_at": now,
    }
    if row["os"] not in OSES:
        raise Bad(400, "os must be windows or linux")
    if row["reached"] is not None and row["reached"] not in REACHED:
        raise Bad(400, "reached is not one of the known stages")

    try:
        conn.execute(
            "INSERT INTO review (install_id, port, day, verdict, fps, resolution, issues,"
            " cpu, ram_gb, gpu, os, app_version, build, reached, created_at)"
            " VALUES (:install, :port, :day, :verdict, :fps, :resolution, :issues,"
            " :cpu, :ram_gb, :gpu, :os, :app_version, :build, :reached, :created_at)",
            row,
        )
        conn.commit()
    except sqlite3.IntegrityError:
        raise Bad(409, "this port was already reviewed today",
                  {"next_allowed": next_day_epoch(now)}) from None
    return {"next_allowed": next_day_epoch(now)}


def reviews(conn: sqlite3.Connection, port: str, limit: int = 50) -> dict:
    if port not in SHIPPED_IDS:
        return {"port": port, "reviews": []}
    rows = conn.execute(
        "SELECT port, verdict, fps, resolution, issues, cpu, ram_gb, gpu, os,"
        " app_version, build, reached, created_at FROM review WHERE port = ?"
        " ORDER BY created_at DESC LIMIT ?",
        (port, limit),
    ).fetchall()
    return {
        "port": port,
        "reviews": [
            {
                "verdict": row["verdict"],
                "fps": row["fps"],
                "resolution": row["resolution"],
                "issues": [name for name in row["issues"].split(",") if name],
                "cpu": row["cpu"],
                "ram_gb": row["ram_gb"],
                "gpu": row["gpu"],
                "os": row["os"],
                "version": row["app_version"],
                "build": row["build"],
                "reached": row["reached"],
                "at": row["created_at"],
            }
            for row in rows
        ],
    }


# ---------------------------------------------------------------- history

def snapshot(conn: sqlite3.Connection, now: int) -> bool:
    """One point for this quarter hour. Called by the timer, and by the first heartbeat of a slot."""
    at = now - (now % SNAPSHOT_STEP)
    if conn.execute("SELECT 1 FROM snapshot WHERE at = ?", (at,)).fetchone():
        return False

    online_since = now - ONLINE_WINDOW
    playing_since = now - PLAYING_WINDOW
    online = conn.execute(
        "SELECT count(*) FROM install WHERE last_seen >= ?", (online_since,)).fetchone()[0]
    playing = conn.execute(
        "SELECT count(*) FROM install WHERE last_seen >= ? AND playing_port IS NOT NULL",
        (playing_since,)).fetchone()[0]
    by_os = {row["os"]: row["n"] for row in conn.execute(
        "SELECT os, count(*) AS n FROM install WHERE last_seen >= ? GROUP BY os", (online_since,))}

    conn.execute(
        "INSERT INTO snapshot (at, online, playing, windows, linux) VALUES (?, ?, ?, ?, ?)",
        (at, online, playing, by_os.get("windows", 0), by_os.get("linux", 0)))

    for row in conn.execute(
            "SELECT playing_port, count(*) AS n FROM install"
            " WHERE last_seen >= ? AND playing_port IS NOT NULL GROUP BY playing_port",
            (playing_since,)):
        conn.execute("INSERT OR REPLACE INTO port_snapshot (at, port, playing) VALUES (?, ?, ?)",
                     (at, row["playing_port"], row["n"]))

    conn.execute("DELETE FROM snapshot WHERE at < ?", (now - RETENTION,))
    conn.execute("DELETE FROM port_snapshot WHERE at < ?", (now - RETENTION,))
    conn.commit()
    return True


def history(conn: sqlite3.Connection, now: int, hours: int) -> dict:
    """The last few hours as a dense grid: one slot per quarter hour, null where nothing was recorded."""
    hours = max(1, min(hours, MAX_HOURS))
    end = now - (now % SNAPSHOT_STEP)
    start = end - (hours * 3600)
    slots = [start + i * SNAPSHOT_STEP for i in range(int(hours * 3600 / SNAPSHOT_STEP) + 1)]
    index = {at: i for i, at in enumerate(slots)}

    online = [None] * len(slots)
    windows = [None] * len(slots)
    linux = [None] * len(slots)
    playing = [None] * len(slots)
    for row in conn.execute(
            "SELECT at, online, playing, windows, linux FROM snapshot WHERE at >= ? AND at <= ?",
            (start, end)):
        i = index.get(row["at"])
        if i is None:
            continue
        online[i] = row["online"]
        playing[i] = row["playing"]
        windows[i] = row["windows"]
        linux[i] = row["linux"]

    known = {row["id"]: row for row in conn.execute("SELECT id, name, gpu FROM port")}
    series: dict[str, list[int | None]] = {}
    for row in conn.execute(
            "SELECT at, port, playing FROM port_snapshot WHERE at >= ? AND at <= ?", (start, end)):
        i = index.get(row["at"])
        if i is None:
            continue
        series.setdefault(row["port"], [None] * len(slots))[i] = row["playing"]

    # A port with nobody in it is a zero, not a gap — but only in the slots the board actually
    # recorded. Missing slots stay null so the chart can show its own downtime.
    for port_id in known:
        series.setdefault(port_id, [None] * len(slots))
    for values in series.values():
        for i, value in enumerate(values):
            if value is None and online[i] is not None:
                values[i] = 0

    ports = []
    for port_id, values in series.items():
        meta = known.get(port_id)
        recorded = [values[i] for i in range(len(slots)) if online[i] is not None]
        up = sum(1 for v in recorded if v and v > 0)
        ports.append({
            "id": port_id,
            "name": meta["name"] if meta else port_id,
            "gpu": meta["gpu"] if meta else "",
            "playing": values,
            "uptime": round(up / len(recorded), 3) if recorded else None,
        })
    # the busiest ports first, so the small multiples read in order of interest
    ports.sort(key=lambda p: (-sum(v or 0 for v in p["playing"]), p["name"].lower()))

    return {
        "step": SNAPSHOT_STEP,
        "hours": hours,
        "from": start,
        "to": end,
        "at": slots,
        "online": online,
        "playing": playing,
        "windows": windows,
        "linux": linux,
        "ports": ports,
    }


# ---------------------------------------------------------------- http

_cache_lock = threading.Lock()
_cache: dict[str, object] = {"at": 0, "body": None}
_hw_cache: dict[str, object] = {"at": 0, "body": None}


class Handler(BaseHTTPRequestHandler):
    server_version = "viceboard"
    protocol_version = "HTTP/1.1"

    # No access log, and therefore no addresses on disk.
    def log_message(self, fmt, *args):
        return

    def log_error(self, fmt, *args):
        sys.stderr.write("%s %s\n" % (time.strftime("%Y-%m-%dT%H:%M:%SZ"), fmt % args))

    def origin(self) -> str | None:
        got = self.headers.get("Origin", "")
        if got == PAGES_ORIGIN or LOCAL_ORIGIN.match(got):
            return got
        return None

    def send(self, status: int, body: dict | None = None, extra: dict | None = None):
        payload = b"" if body is None else json.dumps(body, separators=(",", ":")).encode()
        self.send_response(status)
        if body is not None:
            self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(payload)))
        self.send_header("Cache-Control", "no-store")
        self.send_header("X-Content-Type-Options", "nosniff")
        allowed = self.origin()
        if allowed:
            self.send_header("Access-Control-Allow-Origin", allowed)
            self.send_header("Vary", "Origin")
        for key, value in (extra or {}).items():
            self.send_header(key, value)
        self.end_headers()
        if payload:
            self.wfile.write(payload)

    def body(self) -> dict:
        length = int(self.headers.get("Content-Length") or 0)
        if length <= 0:
            return {}
        if length > MAX_BODY:
            raise Bad(413, "body too large")
        raw = self.rfile.read(length)
        try:
            got = json.loads(raw.decode("utf-8"))
        except (UnicodeDecodeError, json.JSONDecodeError):
            raise Bad(400, "body must be JSON") from None
        if not isinstance(got, dict):
            raise Bad(400, "body must be a JSON object")
        return got

    def do_OPTIONS(self):
        self.send(204, None, {
            "Access-Control-Allow-Methods": "GET, POST, OPTIONS",
            "Access-Control-Allow-Headers": "Content-Type",
            "Access-Control-Max-Age": "86400",
        })

    def do_GET(self):
        url = urlparse(self.path)
        try:
            with connect() as conn:
                if url.path == "/api/health":
                    return self.send(200, {"ok": True, "version": VERSION})
                if url.path == "/api/board":
                    return self.send(200, self.board_cached(conn))
                if url.path == "/api/hardware":
                    return self.send(200, self.hardware_cached(conn))
                if url.path == "/api/history":
                    query = parse_qs(url.query)
                    try:
                        hours = int((query.get("hours") or ["24"])[0])
                    except ValueError:
                        hours = 24
                    return self.send(200, history(conn, int(time.time()), hours))
                if url.path == "/api/reviews":
                    port = ident((parse_qs(url.query).get("port") or [""])[0], "port")
                    return self.send(200, reviews(conn, port))
            self.send(404, {"error": "no such endpoint"})
        except Bad as bad:
            self.send(bad.status, {"error": bad.message, **bad.extra})
        except Exception as ex:  # a bug must not take the board down
            self.log_error("GET %s failed: %r", url.path, ex)
            self.send(500, {"error": "internal error"})

    def do_POST(self):
        url = urlparse(self.path)
        try:
            body = self.body()
            with connect() as conn:
                now = int(time.time())
                if url.path == "/api/heartbeat":
                    heartbeat(conn, body, now)
                    return self.send(204)
                if url.path == "/api/review":
                    answer = review(conn, body, now)
                    return self.send(201, answer)
            self.send(404, {"error": "no such endpoint"})
        except Bad as bad:
            self.send(bad.status, {"error": bad.message, **bad.extra})
        except Exception as ex:
            self.log_error("POST %s failed: %r", url.path, ex)
            self.send(500, {"error": "internal error"})

    def hardware_cached(self, conn: sqlite3.Connection) -> dict:
        now = int(time.time())
        with _cache_lock:
            if _hw_cache["body"] is not None and now - int(_hw_cache["at"]) < BOARD_CACHE_SECONDS:
                return _hw_cache["body"]  # type: ignore[return-value]
        body = hardware(conn)
        with _cache_lock:
            _hw_cache["at"] = now
            _hw_cache["body"] = body
        return body

    def board_cached(self, conn: sqlite3.Connection) -> dict:
        now = int(time.time())
        with _cache_lock:
            if _cache["body"] is not None and now - int(_cache["at"]) < BOARD_CACHE_SECONDS:
                return _cache["body"]  # type: ignore[return-value]
        body = board(conn, now)
        with _cache_lock:
            _cache["at"] = now
            _cache["body"] = body
        return body


def serve(db_path: str = DB_PATH, addr: str = ADDR, port: int = PORT) -> None:
    init_db(db_path)
    os.environ["VICEBOARD_DB"] = db_path
    server = ThreadingHTTPServer((addr, port), Handler)
    server.daemon_threads = True
    sys.stderr.write(f"viceboard {VERSION} on {addr}:{port}, database {db_path}\n")
    server.serve_forever()


if __name__ == "__main__":
    if len(sys.argv) > 1 and sys.argv[1] == "--snapshot":
        with connect() as _conn:
            made = snapshot(_conn, int(time.time()))
        sys.stderr.write("snapshot: " + ("written" if made else "already had this slot") + "\n")
    else:
        serve(*(sys.argv[1:] or []))
