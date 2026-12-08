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

const levels = {
  normal: "Normal",
  warning: "Advertencia",
  critical: "Crítico",
  unknown: "Sin medición",
};
function pie(parent, title, items) {
  const sum = items.reduce((n, [, v]) => n + Number(v), 0);
  const panel = el("section", null, "pie-panel");
  parent.append(panel);
  panel.append(el("h3", title));
  if (!sum) {
    panel.append(el("p", "Sin datos para este período."));
    return;
  }
  const colors = ["#087f7c", "#e57b18", "#c63838", "#8695ae", "#795bb9"];
  const box = el("div", null, "tbj-pie"),
    ring = el("div"),
    list = el("ul");
  let end = 0;
  ring.style.background =
    "conic-gradient(" +
    items
      .map(([key, value], i) => {
        const start = end,
          pct = (value * 100) / sum;
        end += pct;
        const color = colors[i % colors.length],
          item = el("li"),
          icon = el("i");
        icon.style.background = color;
        item.append(
          icon,
          document.createTextNode(
            key + " · " + num(value) + " (" + num(pct) + " %)",
          ),
        );
        list.append(item);
        return color + " " + start + "% " + end + "%";
      })
      .join(",") +
    ")";
  ring.append(el("b", num(sum)));
  box.append(ring, list);
  panel.append(box);
}
const views = {
  Generación: "generation",
  Actividad: "activity",
  Datos: "data",
  Recursos: "resources",
  Zonas: "zones",
  Privacidad: "privacy",
  Comparar: "comparison",
  Recorrido: "flow",
  Alertas: "rules",
};
export async function mount(id, root, bridge, view, local) {
  const host = root.querySelector(".lab-content");
  const toolbar = el("div", null, "lab-toolbar"),
    feedback = el("span"),
    clock = el("span"),
    progress = el("progress"),
    manual = el("button", "Actualizar", "button button-outline button-small");
  progress.max = 15;
  progress.setAttribute("aria-label", "Próxima actualización");
  feedback.setAttribute("role", "status");
  manual.type = "button";
  toolbar.append(feedback, clock, progress, manual);
  const forms = el("div", null, "lab-form"),
    notice = el("p", null, "lab-notice"),
    surface = el("div");
  const staged = [
    "Actividad",
    "Recursos",
    "Datos",
    "Privacidad",
    "Generación",
  ].includes(view);
  const body = staged ? el("div") : surface;
  notice.setAttribute("role", "alert");
  host.replaceChildren(toolbar, forms, notice, surface);
  const state = { disposed: false, id, active: null, version: 0 };
  sessions.set(id, state);
  let loading = false,
    queued = false,
    last = "",
    due = 0,
    update;
  function toast(message) {
    if (state.disposed) return;
    state.popup?.remove();
    const box = (state.popup = el("div", message, "lab-popup"));
    box.setAttribute("role", "status");
    host.append(box);
    setTimeout(() => box.remove(), 4300);
  }
  async function api(route, query = "", data = null) {
    const version = state.version;
    if (state.disposed) throw Error("Vista cerrada");
    const raw = await bridge.invokeMethodAsync(
      "Request",
      route,
      query,
      data === null ? null : JSON.stringify(data),
    );
    if (state.disposed || (data === null && version !== state.version))
      throw Error("Consulta reemplazada");
    const result = JSON.parse(raw);
    if (result?.error)
      throw Object.assign(Error(result.error), { transport: result.transport });
    return result;
  }
  function action(parent, label, fn) {
    const button = el("button", label, "button button-outline button-small");
    button.type = "button";
    parent.append(button);
    button.onclick = async () => {
      if (state.writing || state.disposed) return;
      if (loading) {
        notice.textContent =
          "Espera a que termine la lectura antes de continuar.";
        return;
      }
      state.writing = true;
      button.disabled = true;
      notice.textContent = "";
      const text = button.textContent;
      button.textContent = "Procesando…";
      try {
        await fn();
      } catch (e) {
        if (!state.disposed) notice.textContent = e.message;
      } finally {
        button.textContent = text;
        if (button.isConnected) button.disabled = false;
        state.writing = false;
        if (queued && !loading) void refresh();
      }
    };
    return button;
  }
  function count() {
    const remaining = Math.max(0, Math.ceil((due - performance.now()) / 1000));
    clock.textContent = loading
      ? "Actualizando…"
      : state.writing
        ? "Operación en curso"
        : "Próxima lectura en " + remaining + " s";
    progress.value = 15 - remaining;
  }
  async function refresh(manualRequest = false) {
    if (state.disposed) return;
    if (loading || state.writing) {
      queued = true;
      if (loading && manualRequest instanceof Event) state.version++;
      return;
    }
    queued = false;
    loading = true;
    manual.disabled = true;
    state.manual = manualRequest === true;
    const version = ++state.version;
    root.setAttribute("aria-busy", "true");
    feedback.textContent = last || "Cargando " + view.toLowerCase() + "…";
    count();
    try {
      const info = local ? await bridge.invokeMethodAsync("Local") : "";
      if (state.disposed || version !== state.version) return;
      if (info?.startsWith("No se pudo")) throw Error(info);
      const status = [
        "Generación",
        "Actividad",
        "Datos",
        "Recursos",
        "Comparar",
      ].includes(view)
        ? await api("status")
        : {};
      state.active = status.active;
      const result = await update(status);
      if (state.disposed || version !== state.version) return;
      if (staged) {
        const offsets = Array.from(
          surface.querySelectorAll(".data-table-scroll"),
          (n) => [n.scrollLeft, n.scrollTop],
        );
        surface.replaceChildren(...body.childNodes);
        surface.querySelectorAll(".data-table-scroll").forEach((n, i) => {
          if (offsets[i]) n.scrollTo(...offsets[i]);
        });
      }
      const stamp = new Date().toLocaleTimeString("es-EC", {
        timeZone: "America/Guayaquil",
      });
      last = (result || info || view + " · lectura completada") + " · " + stamp;
      feedback.textContent = last;
      notice.textContent = "";
      manual.textContent = "Actualizar";
      if (state.manual) toast(last);
    } catch (e) {
      if (!state.disposed && version === state.version) {
        feedback.textContent = last
          ? "Última lectura · " + last
          : "Carga incompleta";
        notice.textContent = e.message;
        manual.textContent = "Reintentar";
      }
    } finally {
      loading = false;
      manual.disabled = false;
      root.setAttribute("aria-busy", "false");
      due = performance.now() + 15000;
      count();
      if (queued && !state.writing) void refresh();
    }
  }
  const create = views[view]
    ? (await import("./" + views[view] + ".js?v=5")).default
    : null;
  if (state.disposed) return;
  update = create
    ? create({
        forms,
        body,
        api,
        action,
        refresh,
        state,
        toast,
        ask: window.tbjConfirm,
        el,
        number,
        select,
        date,
        num,
        table,
        drawBars,
        trend,
        pie,
        levels,
      })
    : async () => {};
  manual.onclick = () => refresh(true);
  state.timer = setInterval(() => {
    if (!loading && !state.writing && performance.now() >= due) void refresh();
    else count();
  }, 500);
  void refresh();
}
export function unmount(id) {
  const state = sessions.get(id);
  if (!state) return;
  state.disposed = true;
  clearInterval(state.timer);
  state.map?.remove();
  state.map = null;
  sessions.delete(id);
}
