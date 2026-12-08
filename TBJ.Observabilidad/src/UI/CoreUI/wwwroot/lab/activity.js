export default function init({
  body,
  api,
  state,
  el,
  date,
  num,
  drawBars,
  pie,
}) {
  return async (status) => {
    const r = status.runs[0];
    body.replaceChildren();
    const origins = await api("origins");
    pie(
      body,
      "Origen · últimas 24 horas",
      origins.map((r) => [
        r.source === "mobile"
          ? "Móvil"
          : r.source === "generator"
            ? "Generador"
            : "Otro",
        r.n,
      ]),
    );
    if (!r) {
      body.append(
        el("p", "Inicia una ejecución para comparar carga y persistencia."),
      );
      return;
    }
    const samples = await api("samples", "id=" + r.id);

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
}
