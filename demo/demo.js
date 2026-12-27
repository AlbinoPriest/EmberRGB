(() => {
  const root = document.getElementById("er-preview"),
    q = (s) => root.querySelector(s),
    all = (s) => [...root.querySelectorAll(s)],
    demo = q(".demo"),
    main = q("main"),
    rail = q(".rail");
  const paths = [
      "M 3,3 L 3,21 L 24,21 M 7,15 L 11,11 L 15,14 L 22,6",
      "M 3,6 L 25,6 L 25,18 L 3,18 Z M 1,4 L 1,21 M 7,18 L 7,21 M 11,18 L 11,21 M 15,18 L 15,21 M 6,9 L 8,9 M 6,12 L 8,12 M 6,15 L 8,15 M 16,8 A 4,4 0 1 0 16,16 A 4,4 0 1 0 16,8",
      "M 11,17 C 11,13 7,13 7,8 C 7,0 21,0 21,8 C 21,13 17,13 17,17 Z M 11,20 L 17,20 M 13,23 L 15,23",
      "M 7,6 L 21,6 Q 22,6 22,7 L 22,17 Q 22,18 21,18 L 7,18 Q 6,18 6,17 L 6,7 Q 6,6 7,6 Z M 14,18 L 14,22 M 10,22 L 18,22 M 2,16 L 2,5 Q 2,2 5,2 L 23,2 Q 26,2 26,5 L 26,16",
      "M 7,8 C 7,-1 21,-1 21,8 L 21,15 C 21,24 7,24 7,15 Z M 14,3 L 14,8",
      "M 3,5 L 25,5 M 3,12 L 25,12 M 3,19 L 25,19",
      "M 3,3 L 25,3 L 25,18 L 3,18 Z M 14,18 L 14,22 M 9,22 L 19,22",
      "M 3,11 L 14,2 L 25,11 M 6,9 L 6,22 L 22,22 L 22,9 M 11,22 L 11,15 L 17,15 L 17,22",
      "M 3,7 L 14,2 L 25,7 L 14,12 Z M 3,12 L 14,17 L 25,12 M 3,17 L 14,22 L 25,17",
      "M3 6H25M3 12H25M3 18H25",
    ],
    names = [
      "Monitoring",
      "System specs",
      "Device lighting",
      "Ambient lighting",
      "Mouse",
      "Preferences",
      "Displays",
      "Home Assistant",
      "Scenes",
    ],
    icon = (i) =>
      `<svg width="20" height="18" viewBox="0 0 28 24" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round"><path d="${paths[i]}"/>${i === 5 ? '<g fill="var(--rail)"><circle cx="10" cy="5" r="2.5"/><circle cx="18" cy="12" r="2.5"/><circle cx="10" cy="19" r="2.5"/></g>' : ""}</svg>`;
  // Same colour roles and sidebar artwork as the WPF app.
  const palettes = [
    [
      "Original",
      "#17191C",
      "#1D1F23",
      "#202328",
      "#F1EDE8",
      "#F39485",
      "#B2B0B0",
      "#413236",
      "#363A41",
    ],
    [
      "Copper Clay",
      "#201D1B",
      "#292522",
      "#302A26",
      "#F8EDE3",
      "#EEA17F",
      "#C6B2A3",
      "#493329",
      "#4D4038",
    ],
    [
      "Juniper",
      "#171E1B",
      "#202925",
      "#25302B",
      "#EDF6F0",
      "#97D8B8",
      "#A9BFB4",
      "#2D493E",
      "#35483F",
    ],
    [
      "Glacier",
      "#171E29",
      "#212936",
      "#242F3F",
      "#EDF4FE",
      "#A2C8FF",
      "#AABDD4",
      "#304662",
      "#394C63",
    ],
    [
      "Mulberry",
      "#1E1923",
      "#2B2330",
      "#302637",
      "#FAEEF8",
      "#DFABE5",
      "#C9AEC7",
      "#4B3451",
      "#4F3C57",
    ],
    [
      "Honeycomb",
      "#1C1C17",
      "#2A2820",
      "#2F2D23",
      "#F6F1DF",
      "#E8CB79",
      "#C8BFA2",
      "#483D26",
      "#4B4635",
    ],
  ];
  const state = {
    page: 0,
    expanded: false,
    theme: 0,
    light: ["#f49786", "#f49786", "#f49786", "#f49786"],
    sel: [true, true, true, true],
    bright: 75,
    levels: [75, 75, 75, 75],
    dpi: 1200,
    hz: 1000,
    rate: 360,
    hdr: false,
    mode: 0,
    ambient: 80,
    smooth: 45,
    fps: 40,
    colour: "#f4ad80",
    remote: false,
    slot: 0,
    scene: 0,
    work: 0,
  };
  let detail = "",
    sort = 1,
    desc = true,
    paused = matchMedia("(prefers-reduced-motion: reduce)").matches,
    t = 0,
    hist = [],
    v,
    hover = null;
  const devices = ["Keyboard", "Memory 1", "Memory 2", "Motherboard"],
    models = ["GMMK Pro ISO", "G.Skill DDR5", "G.Skill DDR5", "Polymo & ARGB"],
    themes = ["#f49786", "#ffd79f", "#a3c0a3", "#96c0d8", "#b9a2d8"],
    labels = ["Coral", "Candlelight", "Sage", "Mist", "Lavender"];
  const units = {
    CPU: "%",
    GPU: "%",
    Memory: "%",
    Temperature: " °C",
    Hotspot: " °C",
    "P-core": " MHz",
    "E-core": " MHz",
    Fan: " RPM",
    "CPU power": " W",
    "GPU power": " W",
    Clock: " MHz",
    "Memory clock": " MHz",
    Download: " KiB/s",
    Upload: " KiB/s",
    PSU: " W",
    Coolant: " °C",
    VRAM: " GiB",
    Used: " GiB",
    Read: " MB/s",
    Write: " MB/s",
  };
  function sample() {
    t++;
    let w = state.work,
      r = (n) => Math.random() * n,
      cpu = Math.round([9, 33, 83][w] + 5 * Math.sin(t / 4) + r(10)),
      gpu = Math.round([5, 86, 52][w] + 4 * Math.cos(t / 7) + r(9)),
      mem = Math.round([49, 69, 76][w] + 2 * Math.sin(t / 6) + r(2)),
      p = 20 + cpu * 2,
      g = 18 + gpu * 3,
      gt = Math.round(27 + gpu * 0.43 + r(2));
    v = {
      CPU: cpu,
      GPU: gpu,
      Memory: mem,
      Temperature: Math.round(34 + cpu * 0.56 + r(4)),
      Hotspot: gt + 9,
      "GPU temp": gt,
      "P-core": cpu > 17 ? 5300 : 4700 + 100 * Math.floor(r(7)),
      "E-core": 3600 + 100 * Math.floor(r(7)),
      Fan: Math.round(750 + cpu * 11 + r(60)),
      "CPU power": p,
      "GPU power": g,
      Clock: gpu > 20 ? 2655 : 210 + 15 * Math.floor(r(45)),
      "Memory clock": gpu > 20 ? 1430 : 625,
      Download: Math.round(25 + r(220) + w * 180),
      Upload: Math.round(8 + r(32) + w * 90),
      PSU: 65 + p + g,
      Coolant: Math.round(221 + (gpu + cpu) * 0.7) / 10,
      VRAM: Math.round(20 + gpu * 1.1) / 10,
      Used: Math.round(mem * 3.2) / 10,
      Read: Math.round(r(32) + w * 75),
      Write: Math.round(r(14) + w * 25),
    };
    hist.push(v);
    if (hist.length > 60) hist.shift();
  }
  units["GPU temp"] = " °C";
  for (let i = 0; i < 60; i++) sample();
  const value = (k) => v[k] + units[k],
    live = (k) => `<span data-val="${k}">${value(k)}</span>`,
    bar = (n, max = 100) =>
      `<div class="bar"><i ${typeof n == "string" ? `data-meter="${n}" data-max="${max}"` : ""} style="width:${(100 * (typeof n == "string" ? v[n] : n)) / max}%"></i></div>`;
  const row = (x, y) => `<div class="row"><small>${x}</small>${y}</div>`,
    gauge = (k) =>
      `<div class="gauge"><svg viewBox="0 0 100 90"><g transform="rotate(135 50 50)" fill="none" stroke-width="8" stroke-linecap="round"><circle cx="50" cy="50" r="43" pathLength="100" stroke="var(--line)" stroke-dasharray="75 100"/><circle cx="50" cy="50" r="43" pathLength="100" stroke="var(--coral)" data-arc="${k}"/></g></svg><b>${live(k)}</b></div>`;
  const button = (txt, act, on = false) =>
      `<button data-act="${act}" class="${on ? "on" : ""}">${txt}</button>`,
    tile = (k, body, sub = "") =>
      `<button data-detail="${k}" class="tile stack"><div class="row"><div class="wrap"><h3>${k}</h3>${sub}</div><small>${["CPU", "GPU"].includes(k) ? live(k + " power") + "　" : ""}↗</small></div>${body}</button>`;
  const specs = [
    ["CPU", "Intel Core i7-13700K"],
    ["GPU", "NVIDIA GeForce RTX 4080"],
    ["Motherboard", "ROG Maximus Z690 Hero"],
    ["Memory", "32 GiB · G.Skill DDR5 · 6800 MT/s"],
    ["Storage", "WD_BLACK SN850X · 2 TB"],
    ["Network", "Ethernet · 2.5 Gbps"],
    ["Monitor", "3440 × 1440"],
    ["Mouse", "Razer Viper V3 Pro"],
  ];
  const metrics = {
    CPU: ["CPU", "Temperature", "P-core", "E-core", "Fan", "CPU power"],
    GPU: [
      "GPU",
      "GPU temp",
      "Hotspot",
      "Clock",
      "Memory clock",
      "VRAM",
      "GPU power",
    ],
    Memory: ["Memory", "Used"],
    Network: ["Download", "Upload"],
    Storage: ["Read", "Write"],
  };
  function processor(k, i) {
    return tile(
      k,
      `<div class="core"><div class="center">${gauge(k)}${i ? `<small>VRAM <span data-vram></span> / 16 GiB</small>` : ""}</div><div>${metrics[
        k
      ]
        .slice(1, 5)
        .map(
          (m, j) =>
            row(
              [
                [
                  "Temperature",
                  "Fastest P-core",
                  "Fastest E-core",
                  "CPU header fan",
                ],
                ["Temperature", "Hotspot", "Core clock", "Memory clock"],
              ][i][j],
              live(m),
            ) +
            bar(
              m,
              [
                [100, 5600, 4500, 2500],
                [100, 100, 3000, 1600],
              ][i][j],
            ),
        )
        .join("")}</div></div><div data-lead="${i + 1}"></div>`,
      `<small>${specs[i][1]}</small>`,
    );
  }
  const table = () =>
    `<table><thead><tr>${["App", "CPU", "GPU", "RAM", "↓ Down", "↑ Up"].map((h, i) => `<th>${button(h + (sort == i ? (desc ? " ↓" : " ↑") : ""), "sort:" + i, sort == i)}</th>`).join("")}</tr></thead><tbody></tbody></table>`;
  function dashboard() {
    return `<div class="tiles">${processor("CPU", 0)}${processor("GPU", 1)}</div><div class="tiles">${[state.slot ? "CPU power" : "PSU", "Coolant"].map((k, i) => `<button class="tile mini" data-act="${i ? "water" : "slot"}">${row(i ? "Coolant · water in ↗" : (state.slot ? "CPU package" : "PSU output") + " ⌄", live(k))}</button>`).join("")}</div><div class="tiles three">${tile("Memory", `<div class="center">${gauge("Memory")}<small>${live("Used")} / 32 GiB<br>Speed　6800 MT/s</small></div><div data-lead="3"></div>`)}${tile("Network", `<small><svg style="vertical-align:middle" width="16" height="16" fill="none" stroke="currentColor" stroke-width="1.25"><path d="M 2.5,3.5 L 13.5,3.5 L 13.5,11.5 L 10.5,11.5 L 10.5,14 L 5.5,14 L 5.5,11.5 L 2.5,11.5 Z M 5,4 L 5,7 M 8,4 L 8,7 M 11,4 L 11,7"/></svg> Ethernet · 2.5 Gbps link</small>${row("↓ Download", `<h3>${live("Download")}</h3>`)}${row("↑ Upload", `<h3>${live("Upload")}</h3>`)}<div data-lead="4"></div>`)}${tile(
      "Storage",
      [
        ["C", 70, "1.4 / 2.0 TiB"],
        ["D", 47, "928 / 2,048 GiB"],
        ["E", 82, "1.6 / 2.0 TiB"],
      ]
        .map(([d, n, s]) => `<div>${row(d + ":", s)}${bar(n)}</div>`)
        .join(""),
    )}</div><section class="tile">${button("Top apps　›", "apps")}${table()}</section>`;
  }
  function apps() {
    const data = [
      "Firefox",
      "Discord",
      "Steam",
      "EmberRGB",
      "Explorer",
      "System",
      "Spotify",
      state.work === 1
        ? "Deadlock"
        : state.work === 2
          ? "Blender"
          : "Desktop Window Manager",
    ].map((n, i) => [
      n,
      +(
        (i === 7 ? 0.64 : [0.12, 0.06, 0.02, 0.005, 0.01, 0.03, 0.01][i]) *
        v.CPU
      ).toFixed(1),
      +((i === 7 ? 0.79 : i === 0 ? 0.12 : 0.009) * v.GPU).toFixed(1),
      [1470, 416, 350, 51, 162, 94, 208, [130, 5840, 8220][state.work]][i],
      Math.round(
        v.Download * [0.55, 0.09, 0.16, 0.01, 0.01, 0.01, 0.03, 0.14][i],
      ),
      Math.round(
        v.Upload * [0.28, 0.32, 0.05, 0.01, 0.01, 0.01, 0.03, 0.29][i],
      ),
    ]);
    function fmt(x, i) {
      return i == 0
        ? x
        : i < 3
          ? x + "%"
          : i == 3
            ? x > 1024
              ? (x / 1024).toFixed(1) + " GiB"
              : x + " MiB"
            : x + " KiB/s";
    }
    all("[data-lead]").forEach((e) => {
      let i = +e.dataset.lead,
        a = data.reduce((a, b) => (a[i] > b[i] ? a : b));
      e.innerHTML = row(a[0], fmt(a[i], i));
    });
    const body = main.querySelector("tbody");
    if (body)
      body.innerHTML = data
        .sort(
          (a, b) =>
            (sort ? a[sort] - b[sort] : a[0].localeCompare(b[0])) *
            (desc ? -1 : 1),
        )
        .slice(0, detail ? 8 : 4)
        .map(
          (r) =>
            "<tr>" +
            r.map((x, i) => "<td>" + fmt(x, i) + "</td>").join("") +
            "</tr>",
        )
        .join("");
  }
  function graph(e) {
    const k = e.dataset.plot,
      arr = hist.map((a) => a[k]),
      max = units[k] == "%" ? 100 : Math.max(...arr) * 1.13;
    const xy = (i) => (i * 100) / 59 + "," + (99 - (arr[i] * 96) / max);
    e.innerHTML = `<svg viewBox="0 0 100 100" preserveAspectRatio="none"><polyline points="${arr.map((_, i) => xy(i)).join(" ")}" fill="none" stroke="var(--coral)" stroke-width="2" vector-effect="non-scaling-stroke"/></svg>`;
    if (hover && hover.el === e) {
      let i = hover.i;
      e.innerHTML += `<div style="position:absolute;inset:0 auto 0 ${(i * 100) / 59}%;border-left:1px dashed var(--muted)"></div><output style="${i > 29 ? "right" : "left"}:${(Math.min(i, 59 - i) * 100) / 59}%">${59 - i}s ago · ${arr[i]}${units[k]}</output>`;
    }
  }
  function drill() {
    return (
      button("‹ Monitoring", "back") +
      `<h2 style="margin-top:16px">${detail}</h2>` +
      (detail === "Top apps"
        ? table()
        : `<div class="tiles">${(metrics[detail] || [detail]).map((k) => `<div class="tile">${row(k, `<h3>${live(k)}</h3>`)}<div class="plot" data-plot="${k}"></div>${row("−59 s", "Now")}</div>`).join("")}</div>`)
    );
  }
  const range = (key, label, min, max, step = 1, unit = "%") =>
    `<label>${row(label, `<span><output id="out-${key}">${state[key]}</output>${unit}</span>`)}<input type="range" min="${min}" max="${max}" step="${step}" value="${state[key]}" data-range="${key}"></label>`;
  const panel = (title, body) =>
    `<section class="tile stack"><h3>${title}</h3>${body}</section>`;
  const choices = (key, values) =>
    `<div class="wrap">${values.map((v, i) => button(v, key + ":" + i, state[key] === i)).join("")}</div>`;
  const scenes = ["Everyday", "Gaming", "Evening"],
    rates = [60, 144, 240, 360],
    poll = [125, 500, 1000, 2000, 4000, 8000];
  function page() {
    let s = state;
    switch (s.page) {
      case 0:
        return detail ? drill() : dashboard();
      case 1:
        return panel(
          "Hardware inventory",
          specs
            .map(
              ([n, x]) =>
                `<div style="border-bottom:1px solid var(--line);padding:11px 0">${row(n, x)}</div>`,
            )
            .join(""),
        );
      case 2:
        return `<div class="tiles">${panel("Devices", `<div class="wrap">${button("All", "all")}${button("Clear", "clear")}</div>` + devices.map((d, i) => `<button data-act="dev:${i}" aria-pressed="${s.sel[i]}"><div class="row"><div><b>${d}</b><br><small>${models[i]}</small></div><div class="wrap"><i data-bulb="${i}" class="bulb"></i>${s.sel[i] ? "✓" : "○"}</div></div></button>`).join(""))}${panel("Colour", `<div class="wheel"><i></i></div><div class="row"><output id="hex"></output><input aria-label="Custom device colour" type="color" data-col="light" value="${s.light[Math.max(0, s.sel.indexOf(true))]}" class="miniColor"></div><div class="wrap">${themes.map((c, i) => button(`<i class="bulb" style="background:${c}"></i> ${labels[i]}`, "swatch:" + i)).join("")}</div>${range("bright", "Brightness", 0, 100)}<small>${s.sel.some(Boolean) ? s.sel.filter(Boolean).length + " of 4 selected · Changes preview instantly" : "Select a device to preview colours"}</small>`)}</div>`;
      case 3:
        return panel(
          "Monitor strip",
          choices("mode", ["Screen sync", "Static colour", "Off"]) +
            `<div class="monitor"></div>${s.mode === 1 ? `<label>Strip colour　<input type="color" data-col="colour" value="${s.colour}"></label>` : ""}${s.mode === 2 ? "" : range("ambient", "Brightness", 0, 100)}${s.mode === 0 ? `<div class="tiles">${range("smooth", "Smoothing", 0, 100)}${range("fps", "Refresh rate", 10, 60, 5, " fps")}</div>` : ""}`,
        );
      case 4:
        return panel(
          "Viper V3 Pro · Wireless",
          `<div class="row"><h3>84% battery</h3><small>Connected</small></div>${bar(84)}<div class="art">${icon(4)}</div>${range("dpi", "Sensitivity", 100, 6400, 100, " DPI")}<small>Polling rate</small><div class="wrap">${poll.map((x) => button(x + " Hz", "hz:" + x, s.hz === x)).join("")}</div>`,
        );
      case 5:
        return panel(
          "Appearance",
          `<div class="wrap">${palettes.map(([name, , , , , accent], i) => button(`<i class="bulb" style="background:${accent}"></i> ${name}`, "theme:" + i, i === s.theme)).join("")}</div><small>Dashboard metric</small><div class="wrap">${button("PSU output", "metric:0", !s.slot)}${button("CPU package", "metric:1", s.slot)}</div>${button("View dashboard　›", "go:0")}`,
        );
      case 6:
        return panel(
          "Main display",
          `<div class="monitor" style="filter:${s.hdr ? "saturate(1.6) brightness(1.18)" : "none"};display:grid;place-items:center"><b>3440 × 1440 · ${s.rate} Hz</b></div><small>Refresh rate</small><div class="wrap">${rates.map((x) => button(x + " Hz", "rate:" + x, s.rate === x)).join("")}</div>${button(s.hdr ? "HDR enabled" : "HDR disabled", "hdr", s.hdr)}<small>Preview only · Your display settings stay unchanged.</small>`,
        );
      case 7:
        return panel(
          "Home Assistant",
          `<small>Sample connection · Desktop PC</small>${row("Computer", s.asleep ? "Asleep" : "Online")}${row("RustDesk", s.remote ? "Running" : "Stopped")}<div class="wrap">${button(s.asleep ? "Simulate wake" : "Simulate shutdown", "power")}${s.asleep ? "" : button(s.remote ? "Stop simulated session" : "Simulate RustDesk launch", "remote")}</div><small>No commands are sent to a device.</small>`,
        );
      case 8:
        return panel(
          "Lighting scenes",
          scenes
            .map(
              (n, i) =>
                `<button data-act="scene:${i}" aria-pressed="${s.scene === i}" style="padding:18px"><div class="row"><div><b>${n}</b><br><small>${["Coral · Screen sync · 75%", "Lavender · Screen sync · 100%", "Candlelight · Static · 35%"][i]}</small></div><div class="wrap">${s.scene === i ? "Active" : ""}<i class="bulb" style="background:${themes[[0, 4, 1][i]]}"></i></div></div></button>`,
            )
            .join("") +
            `<div class="wrap">${button("Device lighting　›", "go:2")}${button("Ambient lighting　›", "go:3")}</div>`,
        );
    }
  }
  function refresh() {
    const wheel = q(".wheel");
    if (wheel) {
      const c = state.light[Math.max(0, state.sel.indexOf(true))];
      const input = q("[data-col=light]");
      input.disabled = !state.sel.some(Boolean);
      q('[data-range="bright"]').disabled = input.disabled;
      input.value = c;
      q("#hex").textContent = input.disabled ? "No selection" : c.toUpperCase();
      let [r, g, b] = c.slice(1).match(/../g).map((x) => parseInt(x, 16)),
        m = Math.max(r, g, b),
        delta = m - Math.min(r, g, b);
      let a = delta
        ? ((m === r
            ? (g - b) / delta
            : m === g
              ? 2 + (b - r) / delta
              : 4 + (r - g) / delta) *
            Math.PI) /
          3
        : 0;
      let radius = m ? (48 * delta) / m : 0;
      wheel.firstChild.style.left = 50 + radius * Math.cos(a) + "%";
      wheel.firstChild.style.top = 50 + radius * Math.sin(a) + "%";
      wheel.onpointerdown = (e) => {
        wheel.setPointerCapture(e.pointerId);
        pick(e);
      };
      wheel.onpointermove = (e) => {
        if (wheel.hasPointerCapture(e.pointerId)) pick(e);
      };
    }
    all("[data-vram]").forEach((e) => (e.textContent = v.VRAM.toFixed(1)));
    all("[data-val]").forEach((e) => (e.textContent = value(e.dataset.val)));
    all("[data-arc]").forEach((e) =>
      e.setAttribute("stroke-dasharray", 0.75 * v[e.dataset.arc] + " 100"),
    );
    all("[data-meter]").forEach(
      (e) => (e.style.width = (100 * v[e.dataset.meter]) / e.dataset.max + "%"),
    );
    all("[data-plot]").forEach(graph);
    if (state.page === 0) apps();

    all("[data-bulb]").forEach((e) => {
      e.style.background = state.light[e.dataset.bulb];
      e.style.opacity = state.levels[e.dataset.bulb] / 100;
    });
    let monitor = main.querySelector(".monitor");
    if (monitor && state.page === 3) {
      let color =
        state.mode === 1 ? state.colour : `hsl(${(t * 9) % 360} 80% 70%)`;
      monitor.style.background =
        state.mode === 0
          ? `linear-gradient(115deg,${color},#503769,#141526)`
          : "";
      monitor.style.boxShadow =
        state.mode === 2
          ? "none"
          : `0 0 ${state.ambient * 0.5}px ${state.ambient * 0.08}px color-mix(in srgb,${color} ${state.ambient}%,transparent)`;
      monitor.style.transition = "box-shadow " + state.smooth / 100 + "s";
    }
  }
  function render() {
    [
      "base",
      "rail",
      "panel",
      "text",
      "coral",
      "muted",
      "active",
      "line",
    ].forEach((k, i) =>
      demo.style.setProperty("--" + k, palettes[state.theme][i + 1]),
    );
    rail.classList.toggle("open", state.expanded);
    rail.innerHTML = [9, 0, 1, 6, -1, 2, 3, 4, 8, -1, 7, 5]
      .map((i) =>
        i < 0
          ? "<hr>"
          : `<button aria-label="${names[i] || "Toggle sidebar"}" title="${names[i] || "Toggle sidebar"}" data-act="go:${i}" class="${state.page === i ? "on" : ""}">${icon(i)}<span>${names[i] || "Menu"}</span></button>`,
      )
      .join("");
    q(".crumb").textContent = "›　" + names[state.page];
    hover = null;
    main.innerHTML =
      (state.page ? `<h2>${names[state.page]}</h2>` : "") + page();
    refresh();
  }
  if (paused) q("#pause").textContent = "Resume";
  q("#pause").onclick = (e) => {
    paused = !paused;
    e.currentTarget.textContent = paused ? "Resume" : "Pause";
  };
  q("#workload").onchange = (e) => {
    state.work = e.target.selectedIndex;
    sample();
    refresh();
  };
  q("#battery").dataset.act = "go:4";
  demo.addEventListener("click", (e) => {
    const b = e.target.closest("button");
    if (!b) return;
    if (b.dataset.detail) {
      detail = b.dataset.detail;
      render();
      return;
    }
    if (!b.dataset.act) return;
    let [a, num] = b.dataset.act.split(":"),
      i = Number(num),
      s = state;
    if (a === "go") {
      if (i === 9) s.expanded = !s.expanded;
      else {
        s.page = i;
        detail = "";
      }
    }
    if (a === "sort") {
      desc = sort === i ? !desc : i !== 0;
      sort = i;
    }
    if (a === "apps") detail = "Top apps";
    if (a === "back") detail = "";
    if (a === "slot") s.slot = 1 - s.slot;
    if (a === "water") detail = "Coolant";
    if (a === "theme") s.theme = i;
    if (a === "mode") s.scene = -1;
    if (a === "metric") s.slot = i;
    if (a === "power") {
      s.asleep = !s.asleep;
      s.remote = false;
    }
    if (a === "hdr" || a === "remote") s[a] = !s[a];
    if (["hz", "rate", "mode"].includes(a)) s[a] = i;
    if (a === "dev") s.sel[i] = !s.sel[i];
    if (a === "all" || a === "clear") s.sel.fill(a === "all");
    if (s.sel.some(Boolean)) s.bright = s.levels[s.sel.indexOf(true)];
    if (a === "swatch") colour(themes[i]);
    if (a === "scene") {
      s.scene = i;
      s.light.fill(themes[[0, 4, 1][i]]);
      s.ambient = s.bright = [75, 100, 35][i];
      s.levels.fill(s.bright);
      s.mode = +(i === 2);
      s.colour = s.light[0];
    }
    render();
    if (e.detail === 0) q('[data-act="' + b.dataset.act + '"]')?.focus();
  });
  // Convert pointer position to hue and saturation at full value.
  function pick(e) {
    const box = e.currentTarget.getBoundingClientRect(),
      x = ((e.clientX - box.left) * 2) / box.width - 1,
      y = ((e.clientY - box.top) * 2) / box.height - 1;
    const a = ((Math.atan2(y, x) + 2 * Math.PI) * 3) / Math.PI,
      s = Math.min(1, Math.hypot(x, y));
    const channel = (n) => {
      const k = (n + a) % 6;
      return Math.round(255 * (1 - s * Math.max(0, Math.min(k, 4 - k, 1))))
        .toString(16)
        .padStart(2, "0");
    };
    colour("#" + channel(5) + channel(3) + channel(1));
    refresh();
  }
  function colour(c) {
    state.sel.forEach((on, i) => {
      if (on) state.light[i] = c;
    });
    if (state.sel.some(Boolean)) state.scene = -1;
  }
  main.oninput = (e) => {
    const b = e.target,
      k = b.dataset.range;
    if (k) {
      state[k] = +b.value;
      if (k === "bright")
        state.sel.forEach((on, i) => {
          if (on) state.levels[i] = state.bright;
        });
      q("#out-" + k).textContent = b.value;
      if (["bright", "ambient"].includes(k)) state.scene = -1;
    }
    if (b.dataset.col === "light") colour(b.value);
    if (b.dataset.col === "colour") {
      state.colour = b.value;
      state.scene = -1;
    }
    refresh();
  };

  main.onpointermove = (e) => {
    const el = e.target.closest(".plot");
    if (hover && hover.el !== el) {
      let old = hover.el;
      hover = null;
      graph(old);
    }
    if (el) {
      const box = el.getBoundingClientRect();
      hover = {
        el,
        i: Math.max(
          0,
          Math.min(59, Math.round(((e.clientX - box.left) * 59) / box.width)),
        ),
      };
      graph(el);
    }
  };
  main.onpointerleave = () => {
    hover = null;
    all("[data-plot]").forEach(graph);
  };
  render();
  const sections = {
    "#lighting": 2,
    "#ambient": 3,
    "#mouse": 4,
    "#preferences": 5,
    "#displays": 6,
    "#scenes": 8,
  };
  if (sections[location.hash]) {
    state.page = sections[location.hash];
    render();
  }
  if (location.hash === "#gaming") {
    q("#workload").selectedIndex = 1;
    q("#workload").dispatchEvent(new Event("change"));
  }
  setInterval(() => {
    if (!paused && !document.hidden) {
      sample();
      refresh();
    }
  }, 1000);
})();
