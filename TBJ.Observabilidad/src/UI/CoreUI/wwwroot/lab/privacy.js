export default function init({
  forms,
  body,
  api,
  refresh,
  el,
  number,
  table,
  pie,
}) {
  const hours = number("Últimas horas", 24, 1, 720, forms);
  hours.onchange = refresh;
  return async (status) => {
    const data = await api("privacy", "hours=" + Number(hours.value));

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
    if (!data.length) {
      body.append(el("p", "Sin eventos en el período."));
      return;
    }
    const charts = el("div", null, "privacy-charts");
    body.append(charts);
    for (const r of data)
      pie(charts, r.field + " · últimas " + hours.value + " horas", [
        ["Con HMAC", r.hashed],
        ["En claro", r.clear],
        ["Ausente", r.absent],
        ["Desconocido", r.unknown],
      ]);
  };
}
