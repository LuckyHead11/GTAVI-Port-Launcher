/* The board's only script: read the numbers, draw them. No dependencies. */

const API = new URLSearchParams(location.search).get("api") || "https://vice.kirbybirdies.com";

const ISSUE_WORDS = {
  crash: "crashes", stutter: "stutter", colours: "wrong colours", audio: "audio",
  controller: "controller", loading: "loading", camera: "camera", other: "other",
};
const VERDICT_WORDS = ["Broken", "Poor", "Playable", "Good", "Great"];

function el(tag, cls, text) {
  const node = document.createElement(tag);
  if (cls) node.className = cls;
  if (text !== undefined) node.textContent = text;
  return node;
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
  if (days < 31) return days + (days === 1 ? " day ago" : " days ago");
  return new Date(epoch * 1000).toLocaleDateString(undefined, { year: "numeric", month: "short", day: "numeric" });
}

function gpuTag(gpu) {
  if (!gpu) return null;
  const upper = gpu.toUpperCase();
  const tag = el("span", "gpu " + (upper.startsWith("NV") ? "nv" : upper.startsWith("AM") ? "amd" : ""));
  tag.textContent = upper.startsWith("NVIDIA") ? "NVIDIA" : upper.startsWith("AMD") ? "AMD" : gpu;
  return tag;
}

function verdictCell(port) {
  if (!port.verdict) return el("span", "num zero", "—");
  const wrap = el("div", "verdict");
  const bar = el("div", "bar");
  const fill = el("i");
  fill.style.width = Math.round((port.verdict / 5) * 100) + "%";
  bar.append(fill);
  wrap.append(bar, el("span", "num", port.verdict.toFixed(1)));
  return wrap;
}

function issueCell(port) {
  const wrap = el("div", "issues");
  const entries = Object.entries(port.issues || {}).sort((a, b) => b[1] - a[1]).slice(0, 3);
  if (!entries.length) return el("span", "num zero", "—");
  for (const [name, count] of entries) {
    const chip = el("span", "chip");
    chip.append(document.createTextNode((ISSUE_WORDS[name] || name) + " "), el("b", "", String(count)));
    wrap.append(chip);
  }
  return wrap;
}

/* ---------------------------------------------------------------- board page */

function drawBoard(data, sort) {
  const body = document.getElementById("rows");
  const rows = [...(data.ports || [])];
  rows.sort((a, b) => {
    if (sort === "reviews") return b.reviews - a.reviews || b.playing - a.playing;
    if (sort === "verdict") return (b.verdict || 0) - (a.verdict || 0) || b.reviews - a.reviews;
    if (sort === "name") return a.name.localeCompare(b.name);
    return b.playing - a.playing || b.online - a.online || b.reviews - a.reviews;
  });

  body.replaceChildren();
  if (!rows.length) {
    const empty = el("div", "empty", "No one has reported a port yet. The board fills as people who opted in run one.");
    body.append(empty);
    document.getElementById("count").textContent = "0 ports";
    return;
  }

  for (const port of rows) {
    const row = el("a", "row link");
    row.href = "port.html?id=" + encodeURIComponent(port.id);

    const name = el("div", "port-name");
    if (port.playing > 0) name.append(el("span", "live-dot"));
    name.append(el("span", "", port.name || port.id));
    const tag = gpuTag(port.gpu);
    if (tag) name.append(tag);

    const playing = el("span", "num" + (port.playing ? "" : " zero"), String(port.playing));
    const online = el("span", "num" + (port.online ? "" : " zero"), String(port.online));
    const reviews = el("span", "num" + (port.reviews ? "" : " zero"), String(port.reviews));

    row.append(name, playing, online, reviews, verdictCell(port), issueCell(port));
    row.lastChild.classList.add("col-issues");
    row.children[4].classList.add("col-verdict");
    row.children[3].classList.add("col-reviews");
    body.append(row);
  }

  document.getElementById("count").textContent = rows.length + (rows.length === 1 ? " port" : " ports");
}

async function boardPage() {
  let sort = "playing";
  const setStats = (data) => {
    document.getElementById("online").textContent = String(data.online ?? 0);
    document.getElementById("playing").textContent = String(data.playing ?? 0);
    document.getElementById("installs").textContent = String(data.installs ?? 0);
    document.getElementById("updated").textContent = "updated " + when(data.generated_at);
  };
  const load = async () => {
    try {
      const data = await get("/api/board");
      setStats(data);
      drawBoard(data, sort);
      document.getElementById("offline").hidden = true;
    } catch {
      document.getElementById("offline").hidden = false;
      document.getElementById("count").textContent = "counts unavailable";
    }
  };

  for (const button of document.querySelectorAll("[data-sort]")) {
    button.addEventListener("click", () => {
      sort = button.dataset.sort;
      for (const other of document.querySelectorAll("[data-sort]")) {
        other.setAttribute("aria-pressed", String(other === button));
      }
      load();
    });
  }

  await load();
  setInterval(load, 30000);
}

/* ---------------------------------------------------------------- port page */

function drawDistribution(reviews) {
  const host = document.getElementById("dist");
  const counts = [0, 0, 0, 0, 0];
  for (const review of reviews) counts[review.verdict - 1]++;
  const most = Math.max(1, ...counts);
  host.replaceChildren();
  for (let score = 5; score >= 1; score--) {
    const line = el("div", "line");
    const bar = el("div", "bar");
    const fill = el("i");
    fill.style.width = Math.round((counts[score - 1] / most) * 100) + "%";
    bar.append(fill);
    line.append(el("span", "", VERDICT_WORDS[score - 1]), bar, el("span", "num", String(counts[score - 1])));
    host.append(line);
  }
}

function drawIssues(issues) {
  const host = document.getElementById("issue-list");
  const entries = Object.entries(issues || {}).sort((a, b) => b[1] - a[1]);
  host.replaceChildren();
  if (!entries.length) {
    host.append(el("span", "num zero", "none reported"));
    return;
  }
  for (const [name, count] of entries) {
    const chip = el("span", "chip");
    chip.append(document.createTextNode((ISSUE_WORDS[name] || name) + " "), el("b", "", String(count)));
    host.append(chip);
  }
}

function drawReviews(reviews) {
  const host = document.getElementById("reviews");
  host.replaceChildren();
  if (!reviews.length) {
    host.append(el("div", "empty", "No reviews yet for this port."));
    return;
  }
  for (const review of reviews) {
    const card = el("div", "review");
    const top = el("div", "top");
    top.append(
      el("span", "v", review.verdict + "/5"),
      el("span", "", VERDICT_WORDS[review.verdict - 1] || ""),
      el("span", "when", when(review.at)),
    );
    const rig = el("div", "rig");
    rig.textContent = [review.cpu, review.ram_gb ? review.ram_gb + " GB" : "", review.gpu]
      .filter(Boolean).join(" · ");
    card.append(top, rig);

    const facts = el("div", "facts");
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
    for (const issue of review.issues || []) {
      facts.append(el("span", "chip", ISSUE_WORDS[issue] || issue));
    }
    if (facts.childNodes.length) card.append(facts);
    host.append(card);
  }
}

async function portPage() {
  const id = new URLSearchParams(location.search).get("id");
  if (!id) {
    document.getElementById("port-title").textContent = "No port named";
    return;
  }
  document.title = id + " — ViceLauncher board";
  try {
    const data = await get("/api/board");
    const port = (data.ports || []).find((p) => p.id === id);
    if (port) {
      document.getElementById("port-title").textContent = port.name || port.id;
      document.getElementById("port-meta").textContent =
        [port.gpu ? port.gpu : "", port.playing + " playing", port.online + " online",
         port.reviews + (port.reviews === 1 ? " review" : " reviews")].filter(Boolean).join(" · ");
      drawIssues(port.issues);
    } else {
      document.getElementById("port-title").textContent = id;
      document.getElementById("port-meta").textContent = "The board has no numbers for this port yet.";
    }
  } catch {
    document.getElementById("port-meta").textContent = "Counts unavailable right now.";
  }
  try {
    const reviews = await get("/api/reviews?port=" + encodeURIComponent(id));
    drawDistribution(reviews.reviews || []);
    drawReviews(reviews.reviews || []);
  } catch {
    document.getElementById("reviews").replaceChildren(el("div", "empty", "Reviews unavailable right now."));
  }
}

/* ---------------------------------------------------------------- start */

if (document.getElementById("rows")) boardPage();
if (document.getElementById("port-title")) portPage();
