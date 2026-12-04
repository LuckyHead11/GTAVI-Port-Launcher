/* Hardware: every sharing launcher's machine, the parts in them, and what those parts report. */

const API = new URLSearchParams(location.search).get("api") || "https://vice.kirbybirdies.com";

const STATE = { cards: { key: "machines", dir: -1 }, q: "" };
const FAMILY_TONE = { NVIDIA: "nvidia", AMD: "amd", Intel: "intel", Other: "other" };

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

function say(host, text) {
  host.replaceChildren(el("p", "note", text));
}

function meter(value, max, tone) {
  const wrap = el("span", "meter" + (tone ? " " + tone : ""));
  const fill = el("i");
  fill.style.width = Math.max(0, Math.min(100, Math.round((value / Math.max(1, max)) * 100))) + "%";
  wrap.append(fill);
  return wrap;
}

function num(value, suffix) {
  if (value === null || value === undefined || value === "") return "—";
  return String(value) + (suffix || "");
}

function verdictTone(value) {
  if (!value) return "";
  if (value >= 3.5) return "good";
  if (value >= 2) return "mid";
  return "low";
}

function sortRows(rows, key, dir) {
  return rows.slice().sort((a, b) => {
    const av = a[key];
    const bv = b[key];
    if (typeof av === "string" || typeof bv === "string") {
      return dir * String(av || "").localeCompare(String(bv || ""));
    }
    return dir * ((av || 0) - (bv || 0));
  });
}

/* ---------------------------------------------------------------- stats */

function renderStats(data) {
  const host = document.getElementById("hw-stats");
  const systems = data.os || {};
  const coverage = data.coverage || {};
  const tiles = [
    ["Launchers", data.machines ?? 0,
      `${systems.windows ?? 0} Windows · ${systems.linux ?? 0} Linux`],
    ["Distinct cards", data.gpus ?? 0, "one name per card"],
    ["Distinct processors", data.cpus ?? 0, "one name per CPU"],
    ["Ports covered", coverage.ports ?? 0,
      `of ${coverage.total ?? 0} on the board`],
    ["Median memory", (data.median_ram || 0) + " GB", "half the machines have less"],
    ["Reviews", data.reviews ?? 0, "with a verdict"],
  ];

  host.replaceChildren();
  for (const [label, value, sub] of tiles) {
    const tile = el("div", "hw-stat");
    tile.append(el("span", "k", label), el("span", "v", String(value)), el("span", "sub", sub));
    host.append(tile);
  }
}

function renderFamilies(data) {
  const split = document.getElementById("hw-split");
  const legend = document.getElementById("hw-families");
  split.replaceChildren();
  legend.replaceChildren();

  const rows = (data.families || []).filter((row) => row.machines > 0);
  const total = rows.reduce((sum, row) => sum + row.machines, 0);
  if (!total) {
    say(split, "No launcher has reported a card yet.");
    return;
  }

  for (const row of rows) {
    const part = el("i", FAMILY_TONE[row.name] || "other");
    part.style.width = (row.machines / total) * 100 + "%";
    part.title = `${row.name}: ${row.machines} launcher${row.machines === 1 ? "" : "s"}`;
    split.append(part);
  }

  for (const row of rows) {
    const line = el("div", "hw-legend-row");
    const dot = el("span", "dot " + (FAMILY_TONE[row.name] || "other"));
    const name = el("span", "name", row.name);
    const share = el("span", "num", Math.round((row.machines / total) * 100) + "%");
    const detail = el("span", "detail",
      `${row.machines} launcher${row.machines === 1 ? "" : "s"}`
      + (row.verdict ? ` · ${row.verdict.toFixed(1)}/5` : "")
      + (row.fps ? ` · ${row.fps} fps` : ""));
    line.append(dot, name, share, detail);
    legend.append(line);
  }
}

function renderInsights(data) {
  const host = document.getElementById("hw-insights");
  const rows = data.insights || [];
  host.replaceChildren();
  if (!rows.length) {
    say(host, "Not enough reviews yet to compare hardware.");
    return;
  }
  rows.forEach((text, index) => {
    const card = el("div", "insight");
    card.append(el("span", "insight-n", String(index + 1).padStart(2, "0")), el("p", "", text));
    host.append(card);
  });
}

/* ---------------------------------------------------------------- tables */

function tableHead(columns, sortKey, sortDir, onSort) {
  const head = el("thead");
  const row = el("tr");
  for (const column of columns) {
    const cell = el("th", column.num ? "num" : "");
    if (column.key) {
      cell.classList.add("sortable");
      cell.dataset.key = column.key;
      cell.setAttribute("role", "button");
      cell.tabIndex = 0;
      cell.setAttribute("aria-sort",
        sortKey === column.key ? (sortDir < 0 ? "descending" : "ascending") : "none");
      cell.append(el("span", "", column.label));
      const arrow = el("span", "arrow",
        sortKey === column.key ? (sortDir < 0 ? "▾" : "▴") : "");
      cell.append(arrow);
      const activate = () => onSort(column.key);
      cell.addEventListener("click", activate);
      cell.addEventListener("keydown", (event) => {
        if (event.key === "Enter" || event.key === " ") {
          event.preventDefault();
          activate();
        }
      });
    } else {
      cell.textContent = column.label;
    }
    row.append(cell);
  }
  head.append(row);
  return head;
}

function emptyRow(columns, text) {
  const body = el("tbody");
  const row = el("tr");
  const cell = el("td", "note", text);
  cell.colSpan = columns.length;
  row.append(cell);
  body.append(row);
  return body;
}

function renderCards(rows) {
  const host = document.getElementById("hw-cards");
  const columns = [
    { label: "#" },
    { label: "Card", key: "name" },
    { label: "Launchers", key: "machines", num: true },
    { label: "Ports", key: "ports", num: true },
    { label: "Verdict", key: "verdict", num: true },
    { label: "FPS", key: "fps", num: true },
  ];
  const query = STATE.q.trim().toLowerCase();
  const filtered = (rows || []).filter((row) =>
    !query || row.name.toLowerCase().includes(query));
  const list = sortRows(filtered, STATE.cards.key, STATE.cards.dir);

  host.replaceChildren();
  host.append(tableHead(columns, STATE.cards.key, STATE.cards.dir, (key) => {
    STATE.cards.dir = STATE.cards.key === key ? -STATE.cards.dir : -1;
    STATE.cards.key = key;
    renderCards(rows);
  }));

  if (!list.length) {
    host.append(emptyRow(columns, query
      ? `No card matches “${STATE.q}”.`
      : "No launcher has reported a card yet."));
    return;
  }

  const mostMachines = Math.max(1, ...list.map((row) => row.machines || 0));
  const body = el("tbody");
  list.forEach((row, index) => {
    const line = el("tr", index === 0 && !query ? "top" : "");
    line.append(el("td", "num rank", String(index + 1).padStart(2, "0")));
    const name = el("td", "name");
    name.append(el("span", "", row.name), meter(row.machines, mostMachines));
    const verdict = el("td", "num verdict " + verdictTone(row.verdict),
      row.verdict ? row.verdict.toFixed(1) : "—");
    line.append(name,
      el("td", "num", String(row.machines || 0)),
      el("td", "num", String(row.ports || 0)),
      verdict,
      el("td", "num strong", row.fps ? String(row.fps) : "—"));
    body.append(line);
  });
  host.append(body);
}

function renderCpus(rows) {
  const host = document.getElementById("hw-cpus");
  const columns = [
    { label: "Processor" },
    { label: "Launchers", num: true },
    { label: "Ports", num: true },
    { label: "Verdict", num: true },
  ];
  host.replaceChildren();
  host.append(tableHead(columns, "", 0, () => {}));
  const list = (rows || []).slice(0, 12);
  if (!list.length) {
    host.append(emptyRow(columns, "No launcher has reported a processor yet."));
    return;
  }
  const most = Math.max(1, ...list.map((row) => row.machines || 0));
  const body = el("tbody");
  for (const row of list) {
    const line = el("tr");
    const name = el("td", "name");
    name.append(el("span", "", row.name), meter(row.machines, most));
    line.append(name,
      el("td", "num", String(row.machines || 0)),
      el("td", "num", String(row.ports || 0)),
      el("td", "num verdict " + verdictTone(row.verdict),
        row.verdict ? row.verdict.toFixed(1) : "—"));
    body.append(line);
  }
  host.append(body);
}

function renderFastest(rows) {
  const host = document.getElementById("hw-fast");
  const columns = [
    { label: "Card" },
    { label: "Processor" },
    { label: "FPS", num: true },
    { label: "Reviews", num: true },
  ];
  host.replaceChildren();
  host.append(tableHead(columns, "", 0, () => {}));
  const list = rows || [];
  if (!list.length) {
    host.append(emptyRow(columns, "No review has carried a frame rate yet."));
    return;
  }
  const body = el("tbody");
  for (const row of list) {
    const line = el("tr");
    line.append(el("td", "name", row.gpu),
      el("td", "mono small", row.cpu),
      el("td", "num strong", String(row.fps)),
      el("td", "num", String(row.reviews)));
    body.append(line);
  }
  host.append(body);
}

function renderPorts(rows) {
  const host = document.getElementById("hw-ports");
  const columns = [
    { label: "Port" },
    { label: "Launchers", num: true },
    { label: "Most common card" },
    { label: "Most common CPU" },
    { label: "Mean FPS", num: true },
  ];
  host.replaceChildren();
  host.append(tableHead(columns, "", 0, () => {}));
  const list = rows || [];
  if (!list.length) {
    host.append(emptyRow(columns, "No launcher has reported its hardware for a port yet."));
    return;
  }
  const most = Math.max(1, ...list.map((row) => row.machines || 0));
  const body = el("tbody");
  for (const row of list) {
    const line = el("tr");
    const port = el("td", "name");
    const link = el("a", "", row.name || row.id);
    link.href = "port.html?id=" + encodeURIComponent(row.id);
    port.append(link, meter(row.machines, most));
    line.append(port,
      el("td", "num", String(row.machines || 0)),
      el("td", "mono small", row.gpu || "—"),
      el("td", "mono small", row.cpu || "—"),
      el("td", "num", row.fps ? String(row.fps) : "—"));
    body.append(line);
  }
  host.append(body);
}

function fillRank(hostId, rows, value, suffix, tip) {
  const host = document.getElementById(hostId);
  if (!host) return;
  host.replaceChildren();
  if (!rows || !rows.length) {
    say(host, "Nothing reported yet.");
    return;
  }
  const most = Math.max(1, ...rows.map((row) => row[value]));
  for (const row of rows) {
    const line = el("div", "line");
    const label = el("span", "label", String(row.name) + (suffix || ""));
    if (tip) label.title = tip(row);
    line.append(label, meter(row[value], most), el("span", "num", String(row[value])));
    host.append(line);
  }
}

function renderDistros(rows) {
  const panel = document.getElementById("hw-distros-panel");
  if (!panel) return;
  if (!rows || !rows.length) {
    panel.hidden = true;
    return;
  }
  panel.hidden = false;
  fillRank("hw-distros", rows.slice(0, 8), "machines", "", (row) => row.machines + " launchers");
}

/* ---------------------------------------------------------------- page */

async function main() {
  const search = document.getElementById("hw-search");
  if (search) {
    search.addEventListener("input", () => {
      STATE.q = search.value;
      if (window.__hwCards) renderCards(window.__hwCards);
    });
  }

  let data;
  try {
    data = await get("/api/hardware");
  } catch {
    for (const tile of document.querySelectorAll("#hw-stats .v")) tile.textContent = "—";
    say(document.getElementById("hw-split"), "The board cannot be reached right now.");
    for (const id of ["hw-cards", "hw-cpus", "hw-fast", "hw-ports"]) {
      say(document.getElementById(id), "The board cannot be reached right now.");
    }
    return;
  }

  window.__hwCards = data.gpu || [];
  renderStats(data);
  renderFamilies(data);
  renderInsights(data);
  renderCards(window.__hwCards);
  renderCpus(data.cpu || []);
  renderFastest(data.fastest || []);
  renderPorts(data.ports || []);
  fillRank("hw-ram", (data.ram || []).slice(0, 8), "count", " GB",
    (row) => row.count + " launchers");
  fillRank("hw-res", (data.resolutions || []).slice(0, 8), "reviews", "",
    (row) => row.fps ? row.fps + " fps on average" : "no frame rate given");
  renderDistros(data.distros || []);
}

main();
