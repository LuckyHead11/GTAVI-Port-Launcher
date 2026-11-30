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
  if (!verdict) {
    wrap.append(el("span", "num zero", "—"));
    return wrap;
  }
  const bar = el("div", "bar");
  const fill = el("i");
  soon(() => { fill.style.width = Math.round((verdict / 5) * 100) + "%"; });
  bar.append(fill);
  wrap.append(bar, el("span", "num", verdict.toFixed(1)));
  return wrap;
}

/* ---------------------------------------------------------------- board page */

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
  document.getElementById("split-win").style.width = (total ? (win / total) * 100 : 50) + "%";
  document.getElementById("split-lin").style.width = (total ? (lin / total) * 100 : 50) + "%";
  document.getElementById("online-note").textContent = total
    ? `${Math.round((win / total) * 100)}% Windows · ${Math.round((lin / total) * 100)}% Linux`
    : "launchers seen in the last ten minutes";

  document.getElementById("playing").firstChild.textContent = String(playing);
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
    ? ` mean ${(scored / totalReviews).toFixed(1)}`
    : "";

  const host = document.getElementById("chart");
  host.replaceChildren();
  const days = reviews.days || [];
  const most = Math.max(1, ...days.map((d) => d.count));
  days.forEach((day, index) => {
    const col = el("div", "col");
    const bar = el("div", "bar" + (day.count ? "" : " empty"));
    bar.title = `${day.day}: ${day.count} review${day.count === 1 ? "" : "s"}`;
    const height = day.count ? Math.max(0.06, day.count / most) : 0.03;
    soon(() => { bar.style.transform = `scaleY(${height})`; });
    col.append(bar, el("div", "day", index % 2 === 0 ? day.day.slice(8) : ""));
    host.append(col);
  });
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

function drawPorts(data, sort) {
  const host = document.getElementById("ports");
  const ports = [...(data.ports || [])];
  ports.sort((a, b) => {
    if (sort === "reviews") return b.reviews - a.reviews || b.playing - a.playing;
    if (sort === "verdict") return (b.verdict || 0) - (a.verdict || 0) || b.reviews - a.reviews;
    if (sort === "name") return a.name.localeCompare(b.name);
    return b.playing - a.playing || b.online - a.online || b.reviews - a.reviews;
  });

  host.replaceChildren();
  document.getElementById("count").textContent = ports.length
    ? `${ports.length} port${ports.length === 1 ? "" : "s"}, newest activity first`
    : "nothing reported yet";

  if (!ports.length) {
    host.append(el("div", "empty", "No one has reported a port yet. The board fills as people who opted in run one."));
    return;
  }

  const head = el("div", "row head");
  head.append(el("span", "", "Port"), el("span", "col-num", "Playing"), el("span", "col-num", "Online"),
    el("span", "h-verdict", "Verdict"), el("span", "col-num", "Reviews"));
  host.append(head);

  for (const port of ports) {
    const row = el("a", "row link");
    row.href = "port.html?id=" + encodeURIComponent(port.id);

    const name = el("div", "port-name");
    if (port.playing > 0) name.append(el("span", "dot"));
    name.append(el("span", "n", port.name || port.id));
    const tag = gpuTag(port.gpu);
    if (tag) name.append(tag);

    const verdict = verdictCell(port.verdict);
    verdict.classList.add("col-verdict");

    row.append(
      name,
      el("span", "num col-num" + (port.playing ? "" : " zero"), String(port.playing)),
      el("span", "num col-num" + (port.online ? "" : " zero"), String(port.online)),
      verdict,
      el("span", "num col-num" + (port.reviews ? "" : " zero"), String(port.reviews)),
    );
    host.append(row);
  }
}

function drawRecent(reviews) {
  const host = document.getElementById("recent");
  host.replaceChildren();
  if (!reviews || !reviews.length) {
    host.append(el("p", "note", "No reviews yet."));
    return;
  }
  for (const review of reviews) {
    const row = el("div", "review");
    const top = el("div", "top");
    const link = el("a", "", review.name);
    link.href = "port.html?id=" + encodeURIComponent(review.port);
    link.style.color = "#C7BFFF";
    top.append(link, el("span", "v", review.verdict + "/5"),
      el("span", "", VERDICT_WORDS[review.verdict - 1] || ""),
      el("span", "when", when(review.at)));
    const rig = el("div", "rig");
    rig.textContent = [review.cpu, review.ram_gb ? review.ram_gb + " GB" : "", review.gpu].filter(Boolean).join(" · ");
    row.append(top, rig);
    if (review.fps || review.reached || (review.issues || []).length) {
      const facts = el("div", "facts");
      if (review.reached) facts.append(el("span", "chip", REACHED_WORDS[review.reached] || review.reached));
      if (review.fps) {
        const fps = el("span");
        fps.append(document.createTextNode("fps "), el("b", "", String(review.fps)));
        facts.append(fps);
      }
      for (const issue of review.issues || []) facts.append(el("span", "chip", ISSUE_WORDS[issue] || issue));
      row.append(facts);
    }
    host.append(row);
  }
}

async function boardPage() {
  let sort = "playing";

  const load = async () => {
    try {
      const data = await get("/api/board");
      drawStatus(data);
      drawSide(data);
      drawRanks(data.reviews);
      drawPorts(data, sort);
      drawRecent(data.recent);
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
    host.append(el("p", "note", "No reviews yet for this port."));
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
    title.textContent = "No port named";
    return;
  }
  document.title = id + " — ViceLauncher board";

  try {
    const data = await get("/api/board");
    const port = (data.ports || []).find((p) => p.id === id);
    if (port) {
      title.textContent = port.name || port.id;
      const tag = gpuTag(port.gpu);
      if (tag) document.getElementById("port-gpu").append(tag);
      document.getElementById("port-meta").textContent =
        [`${port.playing} playing`, `${port.online} online`,
         `${port.reviews} review${port.reviews === 1 ? "" : "s"}`].join(" · ");

      const ringHost = document.getElementById("port-ring");
      ringHost.replaceChildren(el("span", "num", port.verdict ? port.verdict.toFixed(1) : "—"));
      ringHost.title = port.verdict ? `${port.verdict.toFixed(1)} of 5` : "no reviews yet";

      const chips = document.getElementById("issue-list");
      chips.replaceChildren();
      const entries = Object.entries(port.issues || {}).sort((a, b) => b[1] - a[1]);
      if (!entries.length) chips.append(el("span", "note", "none reported"));
      for (const [name, count] of entries) {
        const chip = el("span", "chip");
        chip.append(document.createTextNode((ISSUE_WORDS[name] || name) + " "), el("b", "", String(count)));
        chips.append(chip);
      }
    } else {
      title.textContent = id;
      document.getElementById("port-meta").textContent = "The board has no numbers for this port yet.";
    }
  } catch {
    document.getElementById("port-meta").textContent = "Counts unavailable right now.";
  }

  try {
    const reviews = await get("/api/reviews?port=" + encodeURIComponent(id));
    drawDistribution(reviews.reviews || []);
    drawReviewList(reviews.reviews || []);
  } catch {
    document.getElementById("reviews").replaceChildren(el("p", "note", "Reviews unavailable right now."));
  }
}

/* ---------------------------------------------------------------- start */

if (document.getElementById("ports")) boardPage();
if (document.getElementById("port-title")) portPage();
