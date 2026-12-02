/* Hardware: the machines behind the reviews, and which of them run the most ports. */

const API = new URLSearchParams(location.search).get("api") || "https://vice.kirbybirdies.com";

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
  host.replaceChildren(el("span", "note", text));
}

function fillRanks(hostId, rows, value, suffix, tip) {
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
    const bar = el("div", "bar");
    const inner = el("i");
    inner.style.width = Math.round((row[value] / most) * 100) + "%";
    bar.append(inner);
    const label = el("span", "label", String(row.name) + suffix);
    label.title = tip(row);
    line.append(label, bar, el("span", "num", String(row[value])));
    host.append(line);
  }
}

function detail(row) {
  const bits = [];
  bits.push(row.reviews + (row.reviews === 1 ? " review" : " reviews"));
  bits.push(row.ports + (row.ports === 1 ? " port" : " ports"));
  if (row.verdict) bits.push("mean " + row.verdict.toFixed(1) + "/5");
  if (row.fps) bits.push("mean " + row.fps + " fps");
  return bits.join(" · ");
}

function fillPorts(rows) {
  const host = document.getElementById("hw-ports");
  if (!host) return;
  host.replaceChildren();
  if (!rows || !rows.length) {
    host.append(el("p", "note", "No port has a review with hardware in it yet."));
    return;
  }
  const head = el("div", "hw-row hw-head");
  for (const text of ["Port", "Reviews", "Most common GPU", "Most common CPU", "Mean FPS"]) {
    head.append(el("span", "", text));
  }
  host.append(head);
  for (const row of rows) {
    const line = el("div", "hw-row");
    const port = el("a", "", row.name || row.id);
    port.href = "port.html?id=" + encodeURIComponent(row.id);
    line.append(port,
                el("span", "num", String(row.reviews)),
                el("span", "mono", row.gpu || "—"),
                el("span", "mono", row.cpu || "—"),
                el("span", "num", row.fps ? String(row.fps) : "—"));
    host.append(line);
  }
}

async function main() {
  let data;
  try {
    data = await get("/api/hardware");
  } catch {
    for (const id of ["hw-reviews", "hw-gpus", "hw-cpus", "hw-ram-top"]) {
      document.getElementById(id).textContent = "—";
    }
    say(document.getElementById("hw-ports"), "The board cannot be reached right now.");
    return;
  }

  document.getElementById("hw-reviews").textContent = String(data.reviews ?? 0);
  document.getElementById("hw-gpus").textContent = String(data.gpus ?? 0);
  document.getElementById("hw-cpus").textContent = String(data.cpus ?? 0);
  const ram = data.ram || [];
  document.getElementById("hw-ram-top").textContent = ram.length
    ? ram[0].name + " GB"
    : "—";

  fillRanks("hw-gpu", (data.gpu || []).slice(0, 10), "reviews", "", detail);
  fillRanks("hw-cpu", (data.cpu || []).slice(0, 10), "reviews", "", detail);
  fillRanks("hw-gpu-ports", data.gpu_ports || [], "ports", "", detail);
  fillRanks("hw-cpu-ports", data.cpu_ports || [], "ports", "", detail);
  fillRanks("hw-ram", (data.ram || []).slice(0, 8), "count", " GB", (row) => row.count + " reviews");
  fillPorts(data.ports || []);
}

main();
