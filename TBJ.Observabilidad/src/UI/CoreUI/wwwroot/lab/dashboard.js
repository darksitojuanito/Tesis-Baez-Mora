import { network } from "./network.js";
const sessions = new Map();
const num = (n, d = 1) =>
  n == null
    ? "—"
    : Number(n).toLocaleString("es-EC", { maximumFractionDigits: d });
const date = (s) =>
  new Date(s).toLocaleString("es-EC", { timeZone: "America/Guayaquil" });
function el(tag, text, cls) {
  const node = document.createElement(tag);
  if (text != null) node.textContent = text;
  if (cls) node.className = cls;
  return node;
}
function drawBars(parent, items, unit) {
  const max = Math.max(1, ...items.map((i) => i[1] || 0));
  for (const [label, value] of items) {
    const row = el("div", null, "lab-bar");
    const meter = el("meter");
    meter.min = 0;
    meter.max = max;
    meter.value = value || 0;
    row.append(el("span", label), meter, el("b", num(value) + " " + unit));
    parent.append(row);
  }
}
function trend(parent, title, series, read) {
  const data = series.map((rows) =>
    rows.map(({ sample }) => [sample.elapsed, read(sample)]),
  );
  const flat = data.flat().filter(([, y]) => Number.isFinite(y));
  if (!flat.length) return;
  const width = 720,
    height = 158;
  const maxTime = flat.reduce((m, p) => Math.max(m, p[0]), 1);
  const maxValue = flat.reduce((m, p) => Math.max(m, p[1]), 1);
  const canvas = el("canvas");
  canvas.width = width * 2;
  canvas.height = height * 2;
  canvas.style.width = "100%";
  canvas.setAttribute(
    "aria-label",
    title + ". Detalle en las tablas de evolución.",
  );
  canvas.setAttribute("role", "img");
  const ctx = canvas.getContext("2d");
  ctx.scale(2, 2);
  ctx.font = "12px Segoe UI";
  ctx.fillStyle = "#42546b";
  for (const f of [0, 0.5, 1]) {
    const y = 130 - 112 * f;
    ctx.fillText(num(maxValue * f, 2), 2, y + 4);
    ctx.fillRect(64, y, 634, 0.4);
    ctx.fillText(num(maxTime * f) + " s", 60 + 603 * f, 150);
  }
  data.forEach((points, i) => {
    ctx.strokeStyle = ctx.fillStyle = i ? "#ae510d" : "#116689";
    ctx.lineWidth = 2;
    if (series.length > 1) ctx.fillText(i ? "B" : "A", 605 + i * 35, 12);
    ctx.beginPath();
    let gap = true;
    for (const [t, v] of points) {
      if (!Number.isFinite(v)) {
        gap = true;
        continue;
      }
      const x = 64 + (634 * t) / maxTime,
        y = 130 - (112 * v) / maxValue;
      if (gap) ctx.moveTo(x, y);
      else ctx.lineTo(x, y);
      ctx.fillRect(x - 2, y - 2, 4, 4);
      gap = false;
    }
    ctx.stroke();
  });
  parent.append(el("h3", title), canvas);
}
function table(parent, headers, rows) {
  const t = el("table", null, "data-table");
  for (const [i, row] of [headers, ...rows].entries()) {
    const tr = el("tr");
    for (const cell of row) tr.append(el(i ? "td" : "th", cell));
    t.append(tr);
  }
  const scroll = el("div", null, "data-table-scroll");
  scroll.append(t);
  parent.append(scroll);
}
function select(label, options, parent) {
  const field = el("label", label),
    node = el("select");
  for (const [value, text] of options) node.add(new Option(text, value));
  field.append(node);
  parent.append(field);
  return node;
}
function number(label, value, min, max, parent) {
  const field = el("label", label),
    input = el("input");
  Object.assign(input, { type: "number", value, min, max });
  field.append(input);
  parent.append(field);
  return input;
}

export function mount(id, root, bridge, generator) {
  const host = root.querySelector(".lab-content"),
    forms = el("div", null, "lab-form"),
    body = el("div");
  const notice = el("p", null, "lab-notice");
  notice.setAttribute("role", "status");
  const tabs = el("div", null, "lab-tabs");
  host.append(tabs, forms, notice, body);
  const state = {
    disposed: false,
    active: null,
    tab: "Actividad",
    map: null,
    version: 0,
  };
  sessions.set(id, state);
  async function api(route, query = "", data = null) {
    const raw = await bridge.invokeMethodAsync(
      "Request",
      route,
      query,
      data === null ? null : JSON.stringify(data),
    );
    const value = JSON.parse(raw);
    if (value?.error) throw Error(value.error);
    return value;
  }
  function action(parent, label, fn) {
    const btn = el("button", label, "button button-outline button-small");
    btn.type = "button";
    parent.append(btn);
    btn.onclick = async () => {
      btn.disabled = true;
      try {
        notice.textContent = "";
        await fn();
      } catch (e) {
        notice.textContent = e.message;
      } finally {
        btn.disabled = false;
      }
    };
    return btn;
  }
  let update, status, startButton, stopButton;
  if (generator) {
    const mode = select(
      "Perfil",
      [
        ["constant", "Constante"],
        ["stepped", "Escalonado"],
      ],
      forms,
    );
    const duration = select(
      "Duración",
      [
        [1, "1 minuto"],
        [5, "5 minutos"],
        [0, "Hasta detener"],
      ],
      forms,
    );
    const rate = number("Tasa inicial (eventos/s)", 5, 1, 100, forms);
    const step = number("Incremento por etapa", 5, 1, 100, forms),
      stage = number("Segundos por etapa", 15, 1, 300, forms),
      ceiling = number("Tasa máxima", 50, 1, 100, forms);
    mode.onchange = () =>
      [step, stage, ceiling].forEach(
        (n) => (n.parentElement.hidden = mode.value === "constant"),
      );
    mode.onchange();
    const rules = el("details");
    rules.append(el("summary", "Umbrales de alerta"));
    forms.append(rules);
    const resource = number("CPU o RAM (% del límite)", 85, 1, 100, rules),
      lag = number("Eventos pendientes", 100, 1, 1000000, rules),
      latency = number("Demora p95 (ms)", 2000, 1, 1000000, rules);
    startButton = action(forms, "Iniciar generación automática", async () => {
      await api("start", "", {
        mode: mode.value,
        minutes: +duration.value,
        rate: +rate.value,
        step: +step.value,
        stage: +stage.value,
        ceiling: +ceiling.value,
        thresholds: {
          resource: +resource.value,
          lag: +lag.value,
          latency: +latency.value,
        },
      });
      await refresh();
    });
    stopButton = action(forms, "Detener", async () => {
      await api("stop", "", { id: state.active });
      await refresh();
    });
    update = async () => {
      body.replaceChildren(
        el(
          "p",
          status.active
            ? "Ejecución " +
                status.active.slice(0, 8) +
                " · " +
                status.runs[0]?.state
            : "Listo para iniciar · " + status.mode,
        ),
      );
      startButton.hidden = !!status.active;
      stopButton.hidden = !status.active;
    };
  } else {
    for (const tab of [
      "Actividad",
      "Datos",
      "Recursos",
      "Zonas",
      "Privacidad",
      "Comparar",
    ]) {
      const btn = action(tabs, tab, async () => {
        state.tab = tab;
        setTab();
        await refresh();
      });
      btn.dataset.tab = tab;
    }
    function setTab() {
      state.version++;
      if (state.map) {
        state.map.remove();
        state.map = null;
      }
      forms.replaceChildren();
      body.replaceChildren();
      notice.textContent = "";
      for (const btn of tabs.children)
        btn.setAttribute("aria-pressed", btn.dataset.tab === state.tab);
      if (state.tab === "Actividad") {
        update = async () => {
          const r = status.runs[0];
          body.replaceChildren();
          if (!r) {
            body.append(
              el(
                "p",
                "Inicia una ejecución para comparar carga y persistencia.",
              ),
            );
            return;
          }
          const samples = await api("samples", "id=" + r.id);
          if (state.tab !== "Actividad") return;
          const s = samples.at(-1)?.sample;
          if (!s) {
            body.append(el("p", "Esperando la primera muestra…"));
            return;
          }
          const prev = samples.at(-2)?.sample || {},
            dt = s.elapsed - (prev.elapsed || 0);
          const flow = el("div", null, "lab-flow");
          for (const [label, k] of [
            ["Generador → Gateway", "attempted"],
            ["Gateway → Kafka", "accepted"],
            ["Monitoreo → PostGIS", "stored"],
          ]) {
            const delta = s[k] - (prev[k] || 0);
            flow.append(
              el(
                "div",
                label + " · " + num(dt > 0 ? delta / dt : null) + " eventos/s",
              ),
            );
          }
          body.append(
            el("h3", "Última ejecución · " + r.state + " · " + date(r.started)),
            flow,
            el(
              "p",
              "Kafka pendientes: " +
                num(s.lag) +
                " · consumidores asignados: " +
                num(s.consumers) +
                " · demora p95: " +
                num(s.p95) +
                " ms",
            ),
          );
          for (const a of s.alerts)
            body.append(el("p", "Alerta · " + a, "lab-warning"));
          drawBars(
            body,
            [
              ["Intentados", s.attempted],
              ["Confirmados", s.accepted],
              ["Persistidos", s.stored],
            ],
            "eventos",
          );
        };
      } else if (state.tab === "Recursos") {
        const service = select(
          "Servicio",
          [
            "auth-api",
            "generador-api",
            "mensajesgateway-api",
            "monitoreo-api",
            "graficador-api",
            "coreui",
          ].map((s) => [s, s]),
          forms,
        );
        const cpu = select(
          "CPU (núcleos)",
          [0.25, 0.5, 1, 2, 4].map((n) => [n, n]),
          forms,
        );
        cpu.value = "1";
        const ram = select(
          "RAM (MiB)",
          [128, 256, 512, 1024, 2048].map((n) => [n, n]),
          forms,
        );
        ram.value = "512";
        const copies = select(
          "Réplicas",
          [1, 2, 3, 4].map((n) => [n, n]),
          forms,
        );
        service.onchange = () => {
          copies.disabled = !["mensajesgateway-api", "monitoreo-api"].includes(
            service.value,
          );
          if (copies.disabled) copies.value = "1";
        };
        service.onchange();
        const apply = action(forms, "Aplicar configuración", async () => {
          await api("configure", "", {
            service: service.value,
            cpu: +cpu.value,
            ram: +ram.value,
            replicas: +copies.value,
          });
          await refresh();
        });
        const toggle = el("input");
        toggle.type = "checkbox";
        toggle.setAttribute("role", "switch");
        const label = el("label", null, "tbj-toggle");
        label.append(
          el("span", "Desarrollo"),
          toggle,
          el("span", "Contenedores"),
        );
        toggle.setAttribute(
          "aria-label",
          "Visualizar contenedores en lugar de desarrollo",
        );
        forms.prepend(label);
        let initialized = false;
        const history = { visual: [], docker: [] };
        toggle.onchange = refresh;
        update = async () => {
          if (!initialized) {
            toggle.checked = status.mode === "Docker";
            initialized = true;
          }
          const docker = toggle.checked,
            editable = docker && status.mode === "Docker";
          for (const field of [service, cpu, ram, copies])
            field.parentElement.hidden = !editable;
          apply.hidden = !editable;
          apply.disabled = !!status.active || !editable;
          body.replaceChildren(
            el(
              "h3",
              docker
                ? "Contenedores Docker"
                : "Ambiente de desarrollo · Visual Studio",
            ),
            el(
              "p",
              docker
                ? "CPU y RAM son topes por instancia. Una réplica es una copia del servicio. Solo Gateway y Monitoreo admiten varias."
                : "Consumo de los procesos en ejecución. Una CPU equivale a un núcleo ocupado. RAM indica la memoria residente en MiB.",
            ),
          );
          if (editable)
            body.append(
              el(
                "p",
                status.active
                  ? "Configuración bloqueada durante la prueba."
                  : "Los cambios se aplican entre pruebas.",
              ),
            );
          const data = await api(
            "metrics",
            "mode=" + (docker ? "docker" : "visual"),
          );
          if (state.tab !== "Recursos" || docker !== toggle.checked) return;
          if (!data.length) {
            body.append(
              el(
                "p",
                docker
                  ? "No hay contenedores de aplicaciones del laboratorio activos. Cambiar de vista no los inicia."
                  : "Sin procesos del proyecto en los puertos 7100–7105.",
              ),
            );
            return;
          }
          body.append(el("small", "Medición · " + date(Date.now())));
          const readings = history[docker ? "docker" : "visual"];
          const now = Date.now() / 1000;
          readings.push({ sample: { t: now, usage: data } });
          if (readings.length > 40) readings.shift();
          for (const { sample } of readings)
            sample.elapsed = sample.t - readings[0].sample.t;
          table(
            body,
            [
              "Servicio",
              "Instancia",
              docker ? "CPU / límite" : "CPU (núcleos)",
              docker ? "RAM / límite (MiB)" : "RAM (MiB)",
            ],
            data.map((r) => [
              r.service,
              r.instance,
              num(r.cpuUsed, 3) +
                (docker ? " / " + (r.cpu || "sin límite") : ""),
              num(r.ramUsed) + (docker ? " / " + (r.ram || "sin límite") : ""),
            ]),
          );
          for (const [key, title, unit] of [
            ["cpuUsed", "Uso de CPU", "núcleos"],
            ["ramUsed", "Memoria residente", "MiB"],
          ]) {
            body.append(el("h3", title));
            drawBars(
              body,
              data.map((r) => [
                r.service + " · " + r.instance.slice(0, 8),
                r[key],
              ]),
              unit,
            );
            if (readings.length > 1)
              trend(body, "Total en esta vista · " + unit, [readings], (s) =>
                s.usage.reduce((sum, u) => sum + u[key], 0),
              );
          }
        };
      } else if (state.tab === "Datos") {
        const clear = action(forms, "Limpiar BDD", async () => {
          const expected = await api("counts");
          const reply = prompt(
            "Se eliminarán " +
              expected.events +
              " eventos y " +
              expected.alerts +
              " alertas de la base compartida, incluidos los datos móviles. Se conservan experimentos, zonas y configuraciones. Escribe LIMPIAR para confirmar.",
          );
          if (reply !== "LIMPIAR") return;
          const result = await api("cleanup", "", { expected, confirm: reply });
          await refresh();
          notice.textContent =
            "Limpieza completada · " +
            result.events +
            " eventos y " +
            result.alerts +
            " alertas eliminados.";
        });
        clear.classList.add("tbj-danger");
        update = async () => {
          clear.disabled = !!status.active;
          const totals = await api("counts");
          if (state.tab !== "Datos") return;
          body.replaceChildren(
            el(
              "h3",
              num(totals.events) +
                " eventos · " +
                num(totals.alerts) +
                " alertas",
            ),
            el(
              "p",
              status.active
                ? "Espera a que termine la prueba."
                : "La limpieza es permanente. Se conservan polígonos, configuraciones e historial de experimentos.",
            ),
          );
        };
      } else if (state.tab === "Privacidad") {
        const hours = number("Últimas horas", 24, 1, 720, forms);
        hours.onchange = refresh;
        update = async () => {
          const data = await api("privacy", "hours=" + Number(hours.value));
          if (state.tab !== "Privacidad") return;
          body.replaceChildren(
            el(
              "p",
              "Campos de eventos persistidos durante el período. El histórico sin metadatos figura como desconocido.",
            ),
          );
          table(
            body,
            ["Campo", "Con HMAC", "En claro", "Ausente", "Desconocido"],
            data.map((r) => [r.field, r.hashed, r.clear, r.absent, r.unknown]),
          );
          for (const r of data) {
            body.append(el("h3", r.field));
            drawBars(
              body,
              [
                ["Con HMAC", r.hashed],
                ["En claro", r.clear],
              ],
              "valores",
            );
          }
        };
      } else if (state.tab === "Comparar") {
        const first = select("Ejecución A", [], forms),
          second = select("Ejecución B", [], forms);
        first.onchange = second.onchange = refresh;
        update = async () => {
          for (const [i, node] of [first, second].entries()) {
            const old = node.value;
            node.replaceChildren();
            for (const r of status.runs.filter((r) => r.ended))
              node.add(
                new Option(
                  [
                    date(r.started),
                    r.profile.mode === "stepped" ? "Escalonada" : "Constante",
                    r.result?.elapsed != null
                      ? num(r.result.elapsed) + " s"
                      : "Sin duración",
                    r.state,
                    r.id.slice(0, 6),
                  ].join(" · "),
                  r.id,
                ),
              );
            if ([...node.options].some((o) => o.value === old))
              node.value = old;
            else node.selectedIndex = i;
          }
          body.replaceChildren();
          if (!first.value || !second.value || first.value === second.value) {
            body.append(
              el(
                "p",
                status.runs.filter((r) => r.ended).length < 2
                  ? "Faltan " +
                      (2 - status.runs.filter((r) => r.ended).length) +
                      " pruebas finalizadas. Usa el generador automático. Los envíos manuales no guardan muestras de recursos."
                  : "Selecciona dos ejecuciones cerradas distintas.",
              ),
              Object.assign(el("a", "Ir al generador automático"), {
                href: "/generacion",
              }),
            );
            return;
          }
          const runs = [first, second].map((n) =>
            status.runs.find((r) => r.id === n.value),
          );
          const series = await Promise.all(
            runs.map((r) => api("samples", "id=" + r.id)),
          );
          if (state.tab !== "Comparar") return;
          const query =
            "id=" + first.value + "&id=" + second.value + "&format=";
          const report = await api("compare", query + "screen");
          if (
            state.tab !== "Comparar" ||
            query !== "id=" + first.value + "&id=" + second.value + "&format="
          )
            return;
          const buttons = el("div", null, "lab-form");
          body.append(buttons);
          for (const format of ["pdf", "xlsx"])
            action(
              buttons,
              format === "pdf" ? "Descargar PDF" : "Descargar Excel",
              async () => {
                const result = await api("compare", query + format);
                const link = el("a");
                link.href = URL.createObjectURL(
                  new Blob([
                    Uint8Array.from(atob(result.file), (c) => c.charCodeAt(0)),
                  ]),
                );
                link.download =
                  "TBJ-" +
                  runs.map((r) => r.id.slice(0, 8)).join("-") +
                  "." +
                  format;
                link.click();
                setTimeout(() => URL.revokeObjectURL(link.href), 30000);
              },
            );
          body.append(el("h3", "Qué cambió de A a B"));
          const summary = el("div", null, "tbj-summary");
          for (const note of report.notes) summary.append(el("p", note));
          body.append(summary);
          const rows = report.rows.map(([name, a, b, d]) => [
            name,
            ...[a, b].map((v) =>
              v == null
                ? "Sin medición"
                : typeof v === "number"
                  ? num(v, 4)
                  : v,
            ),
            d == null ? "—" : (d > 0 ? "+" : "") + num(d, 2) + " %",
          ]);
          rows.push([
            "Recursos por instancia",
            ...runs.map(
              (r) =>
                r.resources
                  .map(
                    (u) =>
                      u.service +
                      (u.cpu ? " · " + u.cpu + " CPU / " + u.ram + " MiB" : ""),
                  )
                  .join(", ") || "Sin medición",
            ),
            "—",
          ]);
          rows.push([
            "Alertas",
            ...series.map(
              (ss) =>
                [...new Set(ss.flatMap((v) => v.sample.alerts || []))].join(
                  ", ",
                ) || "Sin alertas registradas",
            ),
            "—",
          ]);
          table(
            body,
            ["Indicador", "A · referencia", "B · comparación", "Cambio"],
            rows,
          );
          body.append(
            el(
              "p",
              "La latencia p95 indica el tiempo dentro del cual se guardó el 95 % de los eventos. Menor es mejor.",
            ),
          );
          trend(body, "Demora acumulada p95 (ms)", series, (s) => s.p95);
          trend(body, "Pendientes del grupo Kafka", series, (s) => s.lag);
          trend(
            body,
            "Objetivo de generación (eventos/s)",
            series,
            (s) => s.target,
          );
          for (const [metric, label] of [
            ["cpuUsed", "CPU (núcleos)"],
            ["ramUsed", "RAM (MiB)"],
          ]) {
            trend(body, label, series, (s) =>
              s.usage.length
                ? s.usage.reduce((sum, u) => sum + u[metric], 0)
                : null,
            );
          }
          for (const [i, ss] of series.entries()) {
            body.append(el("h3", "Evolución " + (i ? "B" : "A")));
            table(
              body,
              [
                "Tiempo",
                "Objetivo ev/s",
                "Confirmados",
                "Guardados",
                "Demora p95",
                "CPU total (núcleos)",
                "RAM total (MiB)",
              ],
              ss.map(({ sample: s }) => [
                num(s.elapsed) + " s",
                s.target,
                s.accepted,
                s.stored,
                num(s.p95),
                s.usage.length
                  ? num(
                      s.usage.reduce((n, u) => n + u.cpuUsed, 0),
                      3,
                    )
                  : "—",
                s.usage.length
                  ? num(s.usage.reduce((n, u) => n + u.ramUsed, 0))
                  : "—",
              ]),
            );
          }
        };
      } else {
        const name = el("input");
        name.placeholder = "Nombre de zona";
        name.setAttribute("aria-label", "Nombre de zona");
        forms.append(name);
        const chosen = select("Zona", [], forms),
          hours = number("Últimas horas", 24, 1, 720, forms);
        const mapNode = el("div", null, "lab-map"),
          info = el("div");
        body.append(mapNode, info);
        const map = (state.map = L.map(mapNode).setView([-0.2, -78.5], 12));
        L.tileLayer("https://tile.openstreetmap.org/{z}/{x}/{y}.png", {
          attribution: "© OpenStreetMap contributors",
          maxZoom: 19,
        }).addTo(map);
        let vertices = [],
          last = "",
          draft = L.polygon([], { color: "#dc7900" }).addTo(map);
        const layer = L.layerGroup().addTo(map);
        map.on("click", (e) => {
          vertices.push(e.latlng);
          draft.setLatLngs(vertices);
        });
        action(forms, "Deshacer vértice", () => {
          vertices.pop();
          draft.setLatLngs(vertices);
        });
        action(forms, "Guardar polígono", async () => {
          if (
            (await api("zones")).some((z) => z.name === name.value.trim()) &&
            !confirm("Ya existe esa zona. ¿Reemplazar su polígono?")
          )
            return;
          await api("zones", "", {
            name: name.value,
            coordinates: vertices.map((v) => [v.lng, v.lat]),
          });
          state.newZone = name.value.trim();
          name.value = "";
          vertices = [];
          draft.setLatLngs([]);
          await refresh();
        });
        const selected = new Set();
        const picker = el("details", null, "tbj-picker"),
          caption = el("summary", "Seleccionar zonas"),
          list = el("div");
        picker.append(caption, list);
        chosen.parentElement.replaceWith(picker);
        let initialized = false;
        hours.onchange = refresh;
        update = async () => {
          const zones = await api("zones");
          if (map !== state.map) return;
          if (!initialized && zones.length) {
            selected.add(zones[0].id);
            initialized = true;
          }
          if (state.newZone) {
            const added = zones.find((z) => z.name === state.newZone);
            if (added) selected.add(added.id);
            state.newZone = null;
          }
          list.replaceChildren();
          for (const z of zones) {
            z.color =
              "hsl(" + (parseInt(z.id.slice(0, 6), 16) % 360) + " 68% 36%)";
            const field = el("label"),
              check = el("input");
            check.type = "checkbox";
            check.checked = selected.has(z.id);
            check.onchange = () => {
              if (check.checked) selected.add(z.id);
              else selected.delete(z.id);
              refresh();
            };
            field.style.color = z.color;
            field.append(check, el("span", z.name));
            list.append(field);
          }
          const active = zones.filter((z) => selected.has(z.id));
          caption.textContent = "Zonas seleccionadas · " + active.length;
          layer.clearLayers();
          info.replaceChildren();
          if (!active.length) {
            info.textContent =
              "Selecciona zonas o marca tres vértices en el mapa y guarda un polígono.";
            return;
          }
          const query = "hours=" + Number(hours.value);
          const total = await api(
            "combined",
            query + active.map((z) => "&id=" + z.id).join(""),
          );
          if (map !== state.map) return;
          info.append(
            el(
              "h3",
              num(total.total) + " capturas únicas en las zonas seleccionadas",
            ),
            el(
              "p",
              "Cada zona incluye las capturas de su intersección. El total las cuenta una sola vez. En rojo se muestran puntos alejados. Se dibujan hasta 500 puntos por zona, empezando por los más alejados.",
            ),
          );
          const bounds = L.latLngBounds([]),
            rows = [];
          for (const z of active) {
            const d = await api("zone", "id=" + z.id + "&" + query);
            if (map !== state.map) return;
            const polygon = L.geoJSON(z.boundary, {
              style: { color: z.color },
              interactive: false,
            }).addTo(layer);
            bounds.extend(polygon.getBounds());
            rows.push([
              z.name,
              num(d.total),
              num(d.speed),
              d.total < 8 ? "Mínimo 8 capturas" : num(d.threshold),
              d.total < 8 ? "—" : num(d.atypical),
            ]);
            for (const p of d.points || [])
              L.circleMarker([p.lat, p.lon], {
                radius: 4,
                color: p.far && d.total >= 8 ? "#c22827" : z.color,
              })
                .bindTooltip(
                  el("span", z.name + " · " + num(p.distance) + " m al centro"),
                )
                .addTo(layer);
          }
          const key = active.map((z) => z.id).join();
          if (last !== key) {
            map.fitBounds(bounds, { padding: [15, 15] });
            last = key;
          }
          table(
            info,
            ["Zona", "Capturas", "Media (km/h)", "Umbral (m)", "Alejadas"],
            rows,
          );
        };
      }
    }
    setTab();
  }
  const chart = el("div");
  if (!generator) {
    host.append(el("h3", "Recorrido de los datos"), chart);
    const loadFlow = async () => {
      let data = null;
      try {
        data = await api("flow");
      } catch {}
      if (!state.disposed) network(chart, data);
    };
    void loadFlow();
    state.flowTimer = setInterval(loadFlow, 15000);
  }
  let loading = false,
    again = false;
  async function refresh() {
    if (state.disposed) return;
    if (loading) {
      again = true;
      return;
    }
    loading = true;
    try {
      status = await api("status");
      if (state.disposed) return;
      state.active = status.active;
      notice.textContent = "";
      await update();
    } catch (e) {
      if (!state.disposed) notice.textContent = e.message;
    } finally {
      loading = false;
      if (again) {
        again = false;
        void refresh();
      }
    }
  }
  void refresh();
  state.timer = setInterval(refresh, 15000);
}
export function unmount(id) {
  const s = sessions.get(id);
  if (s) {
    s.disposed = true;
    clearInterval(s.timer);
    clearInterval(s.flowTimer);
    s.map?.remove();
    sessions.delete(id);
  }
}
