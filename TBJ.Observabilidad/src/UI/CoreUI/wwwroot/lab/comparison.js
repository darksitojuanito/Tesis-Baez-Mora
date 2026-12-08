export default function init({
  forms,
  body,
  api,
  action,
  refresh,
  state,
  el,
  number,
  select,
  date,
  num,
  table,
  trend,
}) {
  const view = select("Mostrar", [["current", "Comparar"], ["history", "Historial"]], forms);
  const archived = select("Ejecución archivada", [], forms);
  archived.parentElement.hidden = true;
  view.onchange = archived.onchange = () => {
    body.replaceChildren();
    state.compared = null;
    refresh();
  };
  const first = select("Ejecución A", [], forms),
    second = select("Ejecución B", [], forms);
  first.onchange = second.onchange = refresh;
  return async (status) => {
    if (status.runs.some((r) => !("archived_at" in r))) {
      body.replaceChildren(el("p", "Reinicia el controlador del laboratorio para ver las ejecuciones actuales y el historial."));
      first.parentElement.hidden = second.parentElement.hidden = true;
      return;
    }
    const history = view.value === "history";
    const ready = status.runs.filter((r) => r.ended).length;
    first.parentElement.hidden = second.parentElement.hidden = history || ready < 2;
    archived.parentElement.hidden = !history;
    if (history) {
      const rows = await api("history");
      if (view.value !== "history") return;
      const old = archived.value;
      archived.replaceChildren(...rows.map((r) => new Option(
        date(r.started) + " · " + (r.mode === "stepped" ? "Escalonada" : "Constante") + " · " + r.id.slice(0, 6), r.id)));
      if (rows.some((r) => r.id === old)) archived.value = old;
      const run = rows.find((r) => r.id === archived.value);
      if (!run) {
        archived.parentElement.hidden = true;
        body.replaceChildren(el("p", "Todavía no hay ejecuciones archivadas."));
        return;
      }
      const samples = await api("samples", "id=" + run.id);
      if (archived.value !== run.id || view.value !== "history") return;
      body.replaceChildren(el("h3", run.state + " · Archivada el " + date(run.archived_at)),
        el("p", "Del " + date(run.started) + " al " + date(run.ended) + " · " + samples.length + " muestras"));
      if (samples.length) table(body, ["Tiempo", "Confirmados", "Guardados", "p95 (ms)", "CPU (núcleos)", "RAM (MiB)", "Alertas"],
        samples.map(({sample: s}) => {
          const total = (key) => s.usage?.length ? num(s.usage.reduce((sum, r) => sum + r[key], 0), 3) : "—";
          return [num(s.elapsed) + " s", s.accepted, s.stored, num(s.p95), total("cpuUsed"), total("ramUsed"), s.alerts?.join(", ") || "—"];
        }));
      return;
    }
    const options = status.runs
      .filter((r) => r.ended)
      .map((r) => r.id)
      .join();
    if (options !== state.options)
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
        if ([...node.options].some((o) => o.value === old)) node.value = old;
        else node.selectedIndex = i;
      }
    state.options = options;
    const signature = first.value + "-" + second.value;
    if (
      state.compared === signature &&
      first.value &&
      second.value &&
      first.value !== second.value &&
      !state.manual
    )
      return;
    if (!first.value || !second.value || first.value === second.value) {
      state.compared = null;
      body.replaceChildren();
      body.append(
        el(
          "p",
          status.runs.filter((r) => r.ended).length < 2
            ? (ready === 1
                ? "Tienes una prueba finalizada. Completa otra generación automática para comparar."
                : "Completa dos generaciones automáticas para comparar. Consulta las anteriores en Historial.")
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

    const query = "id=" + first.value + "&id=" + second.value + "&format=";
    const report = await api("compare", query + "screen");
    if (view.value === "history" || query !== "id=" + first.value + "&id=" + second.value + "&format=")
      return;
    body.replaceChildren();
    state.compared = signature;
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
            "TBJ-" + runs.map((r) => r.id.slice(0, 8)).join("-") + "." + format;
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
        v == null ? "Sin medición" : typeof v === "number" ? num(v, 4) : v,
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
          [...new Set(ss.flatMap((v) => v.sample.alerts || []))].join(", ") ||
          "Sin alertas registradas",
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
    trend(body, "Objetivo de generación (eventos/s)", series, (s) => s.target);
    for (const [metric, label] of [
      ["cpuUsed", "CPU (núcleos)"],
      ["ramUsed", "RAM (MiB)"],
    ]) {
      trend(body, label, series, (s) =>
        s.usage.length ? s.usage.reduce((sum, u) => sum + u[metric], 0) : null,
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
}
