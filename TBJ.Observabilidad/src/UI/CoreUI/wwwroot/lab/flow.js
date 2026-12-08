import { network } from "./network.js?v=3";
export default function init({ body, api, el, levels, table, num }) {
  const chart = el("div"),
    detail = el("div");
  body.append(chart, detail);
  return async () => {
    const [flow, metrics] = await Promise.allSettled([
      api("flow"),
      api("metrics"),
    ]);
    const snapshot = metrics.value;
    network(chart, flow.value, snapshot?.states || {}, levels);
    detail.replaceChildren();
    const config = el(
      "a",
      "Configurar alertas",
      "button button-outline button-small",
    );
    config.href = "/configuracion/alertas";
    detail.append(
      el(
        "p",
        "El color de cada servicio indica su peor nivel de CPU o RAM. Naranja indica advertencia, rojo indica crítico y gris indica falta de medición. Kafka y PostGIS son infraestructura.",
      ),
      config,
    );
    if (snapshot?.rows.length)
      table(
        detail,
        ["Servicio", "Instancia", "Estado", "CPU (núcleos)", "RAM (MiB)"],
        snapshot.rows.map((r) => [
          r.service,
          r.instance,
          levels[r.level],
          num(r.cpuUsed, 3) + " · " + (levels[r.levels?.cpu] || "Sin regla"),
          num(r.ramUsed) + " · " + (levels[r.levels?.ram] || "Sin regla"),
        ]),
      );
    if (!flow.value || !snapshot?.at)
      throw Error(
        [
          flow.reason?.message,
          metrics.reason?.message ||
            (!snapshot?.at ? "Esperando medición de recursos." : ""),
        ]
          .filter(Boolean)
          .join(" "),
      );
    return "Tráfico y recursos actualizados";
  };
}
