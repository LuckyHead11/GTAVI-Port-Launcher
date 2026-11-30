"""Self-test for the board's rules. No network, no real database.

    python board/selftest.py
"""
from __future__ import annotations

import os
import sys
import tempfile
import time

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import server  # noqa: E402

FAILS = 0


def check(name: str, condition: bool, detail: str = "") -> None:
    global FAILS
    if condition:
        print(f"PASS  {name}" + (f"  :: {detail}" if detail else ""))
    else:
        FAILS += 1
        print(f"FAIL  {name}" + (f"  :: {detail}" if detail else ""))


def raises(fn, status: int) -> str:
    try:
        fn()
    except server.Bad as bad:
        return "" if bad.status == status else f"status {bad.status}, wanted {status}"
    return "no error raised"


def fresh() -> "server.sqlite3.Connection":
    path = os.path.join(tempfile.mkdtemp(), "board.db")
    server.init_db(path)
    return server.connect(path)


def beat(conn, now, install="install-aaaaaa", port=None, name=None, gpu=None, os_name="windows"):
    body = {"install": install, "version": "1.2.0", "os": os_name}
    if port:
        body.update({"port": port, "name": name or port, "gpu": gpu or ""})
    server.heartbeat(conn, body, now)


def main() -> int:
    now = 1_764_460_800  # a fixed clock: 2025-11-30T00:00:00Z

    conn = fresh()
    check("an empty board is zero everywhere",
          server.board(conn, now)["online"] == 0 and server.board(conn, now)["ports"] == [])

    beat(conn, now)
    got = server.board(conn, now)
    check("one heartbeat is one online install", got["online"] == 1 and got["installs"] == 1)

    beat(conn, now + 5 * 60, port="victory-nvidia", name="VIctory-NVIDIA", gpu="NVIDIA")
    got = server.board(conn, now + 5 * 60)
    check("a playing install is counted as playing", got["playing"] == 1, str(got["playing"]))
    row = got["ports"][0]
    check("the port carries its name and family", row["name"] == "VIctory-NVIDIA" and row["gpu"] == "NVIDIA")
    check("the port's playing count follows", row["playing"] == 1 and row["online"] == 1)

    beat(conn, now + 6 * 60, port="victory-nvidia", name="Renamed By A Stranger", gpu="AMD")
    row = server.board(conn, now + 6 * 60)["ports"][0]
    check("the first name wins", row["name"] == "VIctory-NVIDIA", row["name"])
    check("so does the first family", row["gpu"] == "NVIDIA", row["gpu"])

    systems = server.board(conn, now + 6 * 60)["systems"]
    check("windows and linux are counted apart",
          systems["windows"]["online"] == 1 and systems["linux"]["online"] == 0, str(systems))
    beat(conn, now + 6 * 60, install="install-bbbbbb", os_name="linux")
    systems = server.board(conn, now + 6 * 60)["systems"]
    check("a linux install lands on the linux side", systems["linux"]["online"] == 1, str(systems))
    check("and the two sides add up",
          systems["windows"]["online"] + systems["linux"]["online"] == 2, str(systems))

    later = now + 17 * 60  # eleven minutes after the last heartbeat, which was at +6
    got = server.board(conn, later)
    check("a heartbeat older than ten minutes is offline", got["online"] == 0)
    check("and no longer playing", got["playing"] == 0)
    check("the installs still count as known", got["installs"] == 2)

    # --- reviews ---
    body = {"install": "install-aaaaaa", "port": "victory-nvidia", "verdict": 4,
            "fps": 58, "resolution": "1920x1080", "issues": "stutter,crash,banana",
            "cpu": "Ryzen 7 5800X", "ram_gb": 32, "gpu": "RTX 3070", "os": "windows",
            "version": "1.2.0", "build": "abc123", "reached": "ingame"}
    answer = server.review(conn, body, now + 7 * 60)
    check("a review is accepted", "next_allowed" in answer)
    check("the next one waits for tomorrow",
          answer["next_allowed"] == server.next_day_epoch(now + 7 * 60),
          str(answer["next_allowed"]))

    got = server.board(conn, now + 7 * 60)["ports"][0]
    check("the review counts on the port", got["reviews"] == 1)
    check("the mean verdict is one decimal", got["verdict"] == 4.0, str(got["verdict"]))
    check("only known issues are tallied",
          got["issues"] == {"stutter": 1, "crash": 1}, str(got["issues"]))

    problem = raises(lambda: server.review(conn, body, now + 8 * 60), 409)
    check("a second review the same day is refused with 409", problem == "", problem)

    tomorrow = now + 24 * 60 * 60
    server.review(conn, body, tomorrow)
    check("tomorrow it is allowed again", True)

    problem = raises(lambda: server.review(conn, {**body, "verdict": 9}, tomorrow + 60), 400)
    check("a verdict outside 1..5 is refused", problem == "", problem)

    problem = raises(lambda: server.review(conn, {**body, "reached": "orbit"}, tomorrow + 60), 400)
    check("an unknown stage is refused", problem == "", problem)

    problem = raises(lambda: server.review(conn, {**body, "port": "never-seen"}, tomorrow + 60), 422)
    check("a review of an unknown port is refused", problem == "", problem)

    problem = raises(lambda: server.review(conn, {**body, "install": "install-zzzzzz"}, tomorrow + 60), 422)
    check("a review from an unknown install is refused", problem == "", problem)

    problem = raises(lambda: server.heartbeat(conn, {"install": "x", "os": "windows"}, now), 400)
    check("a too-short install id is refused", problem == "", problem)

    problem = raises(lambda: server.heartbeat(
        conn, {"install": "install-aaaaaa", "os": "amiga"}, now), 400)
    check("an unknown os is refused", problem == "", problem)

    got = server.reviews(conn, "victory-nvidia")
    check("reviews come back newest first",
          [r["at"] for r in got["reviews"]] == sorted((r["at"] for r in got["reviews"]), reverse=True))
    check("a review never carries the install id",
          "install" not in got["reviews"][0] and "install_id" not in got["reviews"][0])
    check("the review keeps the machine that sent it",
          got["reviews"][0]["cpu"] == "Ryzen 7 5800X" and got["reviews"][0]["gpu"] == "RTX 3070")
    check("and says how far the build got", got["reviews"][0]["reached"] == "ingame",
          str(got["reviews"][0]["reached"]))

    # --- text handling ---
    check("control characters are stripped", server.text("a\x00b\nc", 10, "x") == "abc")
    check("text is capped", len(server.text("x" * 500, 120, "x")) == 120)
    check("the day is UTC", server.day_of(0) == "1970-01-01", server.day_of(0))

    print()
    print("ALL PASS" if FAILS == 0 else f"{FAILS} FAILED")
    return 1 if FAILS else 0


if __name__ == "__main__":
    raise SystemExit(main())
