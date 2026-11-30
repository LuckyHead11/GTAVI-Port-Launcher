/* The board's only script: read the numbers, draw them, and stay out of the way. */

const API = new URLSearchParams(location.search).get("api") || "https://vice.kirbybirdies.com";

/* What these ports actually do: they run, but badly. Taken from their own issue trackers. */
const ISSUE_WORDS = {
  crash: "crashes", fps: "very low fps", stutter: "stutter", black: "black screen",
  missing: "missing faces", stretched: "stretched shapes", lighting: "lighting",
  audio: "audio", controller: "controller", loading: "stuck loading",
};
const REACHED_WORDS = {
  menu: "menu only", prologue: "prologue", ingame: "in-game", mission: "missions",
};
const VERDICT_WORDS = ["Broken", "Poor", "Playable", "Good", "Great"];
const SORTS = {
  playing: "most people in a port first",
  verdict: "best rated first",
  reviews: "most reviewed first",
  name: "by name",
};

function el(tag, cls, text) {
  const node = document.createElement(tag);
  if (cls) node.className = cls;
  if (text !== undefined) node.textContent = text;
  return node;
}

/* One frame, with a timer behind it: a throttled tab must never leave a bar at zero. */
function soon(fn) {
  requestAnimationFrame(fn);
  setTimeout(fn, 250);
}

async function get(path) {
  const stop = new AbortController();
  const timer = setTimeout(() => stop.abort(), 12000);
  try {
    const res = await fetch(API + path, { signal: stop.signal, mode: "cors" });
    if (!res.ok) throw new Error("HTTP " + res.status);
    return await res.json();
  } finally {
    clearTimeout(timer);
  }
}

function when(epoch) {
  const seconds = Math.max(0, Math.floor(Date.now() / 1000 - epoch));
  if (seconds < 90) return "just now";
  const minutes = Math.floor(seconds / 60);
  if (minutes < 60) return minutes + " min ago";
  const hours = Math.floor(minutes / 60);
  if (hours < 24) return hours + (hours === 1 ? " hour ago" : " hours ago");
  const days = Math.floor(hours / 24);
  return days + (days === 1 ? " day ago" : " days ago");
}

function gpuClass(gpu) {
  const upper = (gpu || "").toUpperCase();
  if (upper.startsWith("NV")) return "nv";
  if (upper.startsWith("AM")) return "amd";
  return "";
}

function gpuTag(gpu) {
  if (!gpu) return null;
  const upper = gpu.toUpperCase();
  const label = upper.startsWith("NVIDIA") ? "NVIDIA" : upper.startsWith("AMD") ? "AMD" : gpu;
  const tag = el("span", "gpu " + gpuClass(gpu));
  tag.textContent = label;
  return tag;
}

function verdictCell(verdict) {
  const wrap = el("div", "verdict");
  const bar = el("div", verdict ? "bar" : "bar none");
  if (verdict) {
    const fill = el("i");
    soon(() => { fill.style.width = Math.round((verdict / 5) * 100) + "%"; });
    bar.append(fill);
  }
  wrap.append(bar, el("span", "num" + (verdict ? "" : " zero"), verdict ? verdict.toFixed(1) : "—"));
  return wrap;
}

function say(host, text) {
  host.replaceChildren(el("p", "note", text));
}

/* ---------------------------------------------------------------- board page */

let lastBoard = null;
let currentSort = "playing";

function drawStatus(data) {
  document.getElementById("st-online").textContent = String(data.online ?? 0);
  document.getElementById("st-playing").textContent = String(data.playing ?? 0);
  document.getElementById("st-updated").textContent = "updated " + when(data.generated_at);
}

function drawSide(data) {
  const online = data.online ?? 0;
  const playing = data.playing ?? 0;

  document.getElementById("online").textContent = String(online);

  const systems = data.systems || {};
  const win = systems.windows?.online ?? 0;
  const lin = systems.linux?.online ?? 0;
  const total = win + lin;
  document.getElementById("sys-win").textContent = String(win);
  document.getElementById("sys-lin").textContent = String(lin);
  document.getElementById("split-win").style.width = (total ? (win / total) * 100 : 0) + "%";
  document.getElementById("split-lin").style.width = (total ? (lin / total) * 100 : 0) + "%";

  const installs = data.installs ?? 0;
  const seen = document.getElementById("online-note");
  seen.textContent = total
    ? `${Math.round((win / total) * 100)}% Windows · ${Math.round((lin / total) * 100)}% Linux · ${installs} launcher${installs === 1 ? "" : "s"} seen in all`
    : "nobody has reported in ten minutes";

  const playingTotal = document.getElementById("playing");
  playingTotal.firstChild.textContent = String(playing);
  document.getElementById("playing-sub").textContent = online ? ` of ${online}` : "";
  document.getElementById("playing-note").textContent = playing === 0
    ? "nobody is in a port right now"
    : `${Math.round((playing / Math.max(1, online)) * 100)}% of the people online`;

  const reviews = data.reviews || {};
  const verdicts = reviews.verdict || {};
  const totalReviews = reviews.total ?? 0;
  const scored = Object.entries(verdicts).reduce((sum, [score, n]) => sum + Number(score) * n, 0);
  document.getElementById("reviews").firstChild.textContent = String(totalReviews);
  document.getElementById("reviews-sub").textContent = totalReviews
    ? ` mean ${(scored / totalReviews).toFixed(1)} of 5`
    : "";

  const host = document.getElementById("chart");
  host.replaceChildren();
  const days = reviews.days || [];
  if (!days.length) return;
  const most = Math.max(1, ...days.map((d) => d.count));
  days.forEach((day, index) => {
    const col = el("div", "col");
    const bar = el("div", "bar" + (day.count ? "" : " empty"));
    bar.title = `${day.day}: ${day.count} review${day.count === 1 ? "" : "s"}`;
    const height = day.count ? Math.max(0.06, day.count / most) : 0.03;
    soon(() => { bar.style.transform = `scaleY(${height})`; });
    const labelEveryOther = (days.length - 1 - index) % 2 === 0;
    col.append(bar, el("div", "day", labelEveryOther ? day.day.slice(8) : ""));
    host.append(col);
  });
  const caption = document.getElementById("chart-caption");
  if (caption) {
    caption.textContent = most > 1
      ? `last two weeks, ${most} in the busiest day`
      : "last two weeks, reviews per day";
  }
}

function drawRanks(reviews) {
  const fill = (hostId, rows) => {
    const host = document.getElementById(hostId);
    host.replaceChildren();
    if (!rows || !rows.length) {
      host.append(el("span", "note", "No reviews yet."));
      return;
    }
    const most = Math.max(...rows.map((r) => r.count));
    for (const row of rows.slice(0, 3)) {
      const line = el("div", "line");
      const bar = el("div", "bar");
      const inner = el("i");
      soon(() => { inner.style.width = Math.round((row.count / most) * 100) + "%"; });
      bar.append(inner);
      line.append(el("span", "label", row.name), bar, el("span", "num", String(row.count)));
      host.append(line);
    }
  };
  fill("rank-gpu", reviews?.gpu);
  fill("rank-cpu", reviews?.cpu);
}

function drawPorts(data) {
  const host = document.getElementById("ports");
  const ports = [...(data.ports || [])];
  ports.sort((a, b) => {
    if (currentSort === "reviews") return b.reviews - a.reviews || b.playing - a.playing;
    if (currentSort === "verdict") return (b.verdict || 0) - (a.verdict || 0) || b.reviews - a.reviews;
    if (currentSort === "name") return a.name.localeCompare(b.name);
    return b.playing - a.playing || b.online - a.online || b.reviews - a.reviews;
  });

  host.replaceChildren();
  document.getElementById("count").textContent = ports.length
    ? `${ports.length} port${ports.length === 1 ? "" : "s"}, ${SORTS[currentSort] || SORTS.playing}`
    : "nothing reported yet";

  if (!ports.length) {
    host.append(el("div", "empty", "No one has reported a port yet. The board fills as people who opted in run one."));
    return;
  }

  const head = el("div", "row head");
  head.append(el("span", "", "Port"), el("span", "col-num", "Playing"),
    el("span", "col-verdict", "Verdict"), el("span", "col-num col-reviews", "Reviews"));
  host.append(head);

  for (const port of ports) {
    const row = el("a", "row link");
    row.href = "port.html?id=" + encodeURIComponent(port.id);

    const name = el("div", "port-name");
    if (port.playing > 0) name.append(el("span", "dot"));
    name.append(el("span", "n", port.name || port.id));
    const tag = gpuTag(port.gpu);
    if (tag) name.append(tag);

    row.append(
      name,
      el("span", "num col-num" + (port.playing ? "" : " zero"), String(port.playing)),
      verdictCell(port.verdict),
      el("span", "num col-num col-reviews" + (port.reviews ? "" : " zero"), String(port.reviews)),
    );
    row.children[2].classList.add("col-verdict");
    host.append(row);
  }
}

function drawRecent(reviews) {
  const host = document.getElementById("recent");
  host.replaceChildren();
  if (!reviews || !reviews.length) {
    say(host, "No reviews yet.");
    return;
  }
  for (const review of reviews) {
    const row = el("div", "review");
    const top = el("div", "top");
    const link = el("a", "", review.name);
    link.href = "port.html?id=" + encodeURIComponent(review.port);
    link.style.color = "#A78BFF";
    top.append(link, el("span", "v", review.verdict + "/5"),
      el("span", "", VERDICT_WORDS[review.verdict - 1] || ""),
      el("span", "when", when(review.at)));
    const rig = el("div", "rig");
    rig.textContent = [review.cpu, review.ram_gb ? review.ram_gb + " GB" : "", review.gpu].filter(Boolean).join(" · ");
    row.append(top, rig);

    const facts = el("div", "facts");
    if (review.reached) facts.append(el("span", "chip", REACHED_WORDS[review.reached] || review.reached));
    if (review.fps) {
      const fps = el("span");
      fps.append(document.createTextNode("fps "), el("b", "", String(review.fps)));
      facts.append(fps);
    }
    for (const issue of review.issues || []) facts.append(el("span", "chip", ISSUE_WORDS[issue] || issue));
    if (facts.childNodes.length) row.append(facts);
    host.append(row);
  }
}

function offline() {
  document.getElementById("offline").hidden = false;
  document.getElementById("count").textContent = "counts unavailable";
  document.getElementById("st-updated").textContent = "the board cannot be reached";
  document.getElementById("playing").firstChild.textContent = "—";
  document.getElementById("playing-sub").textContent = "";
  document.getElementById("reviews").firstChild.textContent = "—";
  document.getElementById("reviews-sub").textContent = "";
  document.getElementById("split-win").style.width = "0%";
  document.getElementById("split-lin").style.width = "0%";
  ["sys-win", "sys-lin", "online"].forEach((id) => { document.getElementById(id).textContent = "—"; });
  say(document.getElementById("ports"), "The board cannot be reached right now.");
  say(document.getElementById("recent"), "The board cannot be reached right now.");
  drawRanks(null);
  document.getElementById("chart").replaceChildren();
}

async function boardPage() {
  const load = async () => {
    try {
      lastBoard = await get("/api/board");
      drawStatus(lastBoard);
      drawSide(lastBoard);
      drawRanks(lastBoard.reviews);
      drawPorts(lastBoard);
      drawRecent(lastBoard.recent);
      document.getElementById("offline").hidden = true;
    } catch {
      offline();
    }
  };

  for (const button of document.querySelectorAll("[data-sort]")) {
    button.addEventListener("click", () => {
      currentSort = button.dataset.sort;
      for (const other of document.querySelectorAll("[data-sort]")) {
        other.setAttribute("aria-pressed", String(other === button));
      }
      if (lastBoard) drawPorts(lastBoard);
      else load();
    });
  }

  await load();
  setInterval(load, 30000);
}

/* ---------------------------------------------------------------- port page */

function drawDistribution(reviews) {
  const host = document.getElementById("dist");
  host.replaceChildren();
  const counts = [0, 0, 0, 0, 0];
  for (const review of reviews) counts[review.verdict - 1]++;
  const most = Math.max(1, ...counts);
  for (let score = 5; score >= 1; score--) {
    const line = el("div", "line");
    const bar = el("div", "bar");
    const fill = el("i");
    soon(() => { fill.style.width = Math.round((counts[score - 1] / most) * 100) + "%"; });
    bar.append(fill);
    line.append(el("span", "label", VERDICT_WORDS[score - 1]), bar, el("span", "num", String(counts[score - 1])));
    host.append(line);
  }
}

function drawReviewList(reviews) {
  const host = document.getElementById("reviews");
  host.replaceChildren();
  if (!reviews.length) {
    say(host, "No reviews yet for this port.");
    return;
  }
  for (const review of reviews) {
    const card = el("div", "review");
    const top = el("div", "top");
    top.append(el("span", "v", review.verdict + "/5"),
      el("span", "", VERDICT_WORDS[review.verdict - 1] || ""),
      el("span", "when", when(review.at)));
    const rig = el("div", "rig");
    rig.textContent = [review.cpu, review.ram_gb ? review.ram_gb + " GB" : "", review.gpu].filter(Boolean).join(" · ");
    card.append(top, rig);

    const facts = el("div", "facts");
    if (review.reached) facts.append(el("span", "chip", REACHED_WORDS[review.reached] || review.reached));
    if (review.fps) {
      const fps = el("span");
      fps.append(document.createTextNode("fps "), el("b", "", String(review.fps)));
      facts.append(fps);
    }
    if (review.resolution) {
      const res = el("span");
      res.append(document.createTextNode("at "), el("b", "", review.resolution));
      facts.append(res);
    }
    if (review.version) {
      const version = el("span");
      version.append(document.createTextNode("launcher "), el("b", "", review.version));
      facts.append(version);
    }
    for (const issue of review.issues || []) facts.append(el("span", "chip", ISSUE_WORDS[issue] || issue));
    if (facts.childNodes.length) card.append(facts);
    host.append(card);
  }
}

async function portPage() {
  const id = new URLSearchParams(location.search).get("id");
  const title = document.getElementById("port-title");
  if (!id) {
    document.title = "No port named — ViceLauncher board";
    title.textContent = "No port named";
    document.getElementById("port-meta").textContent = "A port page needs a port: open one from the board.";
    say(document.getElementById("reviews"), "Nothing to show.");
    say(document.getElementById("dist"), "Nothing to show.");
    return;
  }
  document.title = id + " — ViceLauncher board";

  const readBoard = async () => {
    try {
      const data = await get("/api/board");
      const port = (data.ports || []).find((p) => p.id === id);
      if (!port) {
        title.textContent = id;
        document.getElementById("port-meta").textContent =
          "The board has no numbers for this port. It may have been renamed, or nobody has run it yet.";
        say(document.getElementById("dist"), "No reviews yet.");
        document.getElementById("issue-list").replaceChildren(el("span", "note", "nothing reported"));
        document.getElementById("port-ring").textContent = "—";
        return;
      }
      title.textContent = port.name || port.id;
      const tag = gpuTag(port.gpu);
      const gpuHost = document.getElementById("port-gpu");
      gpuHost.replaceChildren();
      if (tag) gpuHost.append(tag);
      document.getElementById("port-meta").textContent =
        [`${port.playing} playing`, `${port.online} online`,
         `${port.reviews} review${port.reviews === 1 ? "" : "s"}`].join(" · ");

      const ring = document.getElementById("port-ring");
      ring.textContent = port.verdict ? port.verdict.toFixed(1) + " / 5" : "no reviews";
      ring.title = port.verdict ? `${port.verdict.toFixed(1)} of 5 on average` : "no reviews yet";

      const chips = document.getElementById("issue-list");
      chips.replaceChildren();
      const entries = Object.entries(port.issues || {}).sort((a, b) => b[1] - a[1]);
      if (!entries.length) chips.append(el("span", "note", "none reported"));
      for (const [name, count] of entries) {
        const chip = el("span", "chip");
        chip.append(document.createTextNode((ISSUE_WORDS[name] || name) + " "), el("b", "", String(count)));
        chips.append(chip);
      }
    } catch {
      title.textContent = "Port " + id;
      document.getElementById("port-meta").textContent = "Counts unavailable right now.";
      document.getElementById("issue-list").replaceChildren(el("span", "note", "unavailable right now"));
    }
  };

  const readReviews = async () => {
    try {
      const reviews = await get("/api/reviews?port=" + encodeURIComponent(id));
      drawDistribution(reviews.reviews || []);
      drawReviewList(reviews.reviews || []);
    } catch {
      say(document.getElementById("reviews"), "Reviews unavailable right now.");
      say(document.getElementById("dist"), "Unavailable right now.");
    }
  };

  await Promise.all([readBoard(), readReviews()]);
  setInterval(() => { readBoard(); readReviews(); }, 30000);
}

/* ---------------------------------------------------------------- start */

if (document.getElementById("ports")) boardPage();
if (document.getElementById("port-title")) portPage();
