const fmt = (n) => n.toLocaleString("es-EC");

// Sum each stage, including a final stage shorter than its configured length.
export function forecast(p) {
  const seconds = (p.minutes || 1) * 60;
  let total = 0;
  const stages = [];
  for (let start = 0; start < seconds; ) {
    const rate =
      p.mode === "constant"
        ? p.rate
        : Math.min(p.ceiling, p.rate + Math.floor(start / p.stage) * p.step);
    const end =
      p.mode === "constant" || rate === p.ceiling
        ? seconds
        : Math.min(start + p.stage, seconds);
    const count = rate * (end - start);
    stages.push([start, end, rate, count]);
    total += count;
    start = end;
  }
  return { total, seconds, stages };
}

export default function init({
  forms,
  body,
  api,
  action,
  refresh,
  state,
  toast,
  ask,
  el,
  number,
  select,
  table,
}) {
  forms.classList.add("generation-auto");
  const settings = el("div", null, "auto-settings"),
    preview = el("section", null, "auto-preview"),
    controls = el("div", null, "auto-actions"),
    rules = el("details");
  forms.append(settings, preview, rules, controls);
  const mode = select(
    "Cómo generar",
    [
      ["constant", "Constante"],
      ["stepped", "Escalonado"],
    ],
    settings,
  );
  const duration = select(
    "Duración",
    [
      [1, "1 minuto"],
      [5, "5 minutos"],
      [0, "Hasta detener"],
    ],
    settings,
  );
  const fields = new Map();
  function input(parent, label, value, max, help) {
    const field = number(label, value, 1, max, parent);
    field.required = true;
    field.step = 1;
    const hint = el("small", help),
      error = el("small", null, "auto-error");
    hint.id = "hint-" + fields.size;
    error.id = "error-" + fields.size;
    field.setAttribute("aria-describedby", hint.id + " " + error.id);
    field.setAttribute("aria-label", label);
    field.parentElement.append(hint, error);
    fields.set(field, { label, error });
    return field;
  }
  const rate = input(
    settings,
    "Eventos por segundo",
    5,
    100,
    "De 1 a 100 cada segundo.",
  );
  const step = input(
    settings,
    "Aumento por etapa",
    5,
    100,
    "Suma de 1 a 100 eventos/s.",
  );
  const stage = input(
    settings,
    "Duración de etapa (s)",
    15,
    300,
    "Cada cuántos segundos aumenta el ritmo (1–300).",
  );
  const ceiling = input(
    settings,
    "Máximo por segundo",
    50,
    100,
    "El ritmo se mantiene al alcanzar este límite (1–100).",
  );
  rules.append(
    el("summary", "Alertas de entrega · opcional"),
    el(
      "p",
      "Estos valores solo determinan cuándo avisarte. No cambian la cantidad de eventos.",
    ),
  );
  const lag = input(
    rules,
    "Eventos pendientes",
    100,
    1000000,
    "Mensajes de Kafka que esperan procesamiento.",
  );
  const latency = input(
    rules,
    "Demora p95 (ms)",
    2000,
    1000000,
    "Tiempo en el que se guarda el 95 % de los eventos. 1.000 ms = 1 segundo.",
  );
  const headline = el("strong"),
    detail = el("p"),
    breakdown = el("details");
  const summary = el("summary", "Ver eventos por etapa"),
    rows = el("div");
  breakdown.append(summary, rows);
  headline.setAttribute("aria-live", "polite");
  preview.append(headline, detail, breakdown);
  let ready = false,
    active = false;
  const startButton = action(
    controls,
    "Iniciar generación automática",
    async () => {
      const plan = render();
      if (!plan || !ready || active) return;
      if (
        !(await ask(
          "Iniciar simulación",
          headline.textContent + ". " + detail.textContent,
        ))
      )
        return;
      await api("start", "", plan);
      active = true;
      startButton.hidden = true;
      toast("Simulación iniciada");
      await refresh();
    },
  );
  const stopButton = action(controls, "Detener", async () => {
    if (
      !(await ask(
        "Detener simulación",
        "Se completarán los envíos pendientes.",
      ))
    )
      return;
    await api("stop", "", { id: state.active });
    toast("Detención solicitada");
    await refresh();
  });
  stopButton.hidden = true;
  function render() {
    const stepped = mode.value === "stepped";
    for (const f of [step, stage, ceiling]) f.parentElement.hidden = !stepped;
    let invalid = false,
      invalidPlan = false;
    for (const [field, { label, error }] of fields) {
      let issue = "";
      if (!field.parentElement.hidden) {
        if (
          !Number.isInteger(field.valueAsNumber) ||
          field.valueAsNumber < 1 ||
          field.valueAsNumber > +field.max
        )
          issue =
            label + ": escribe un entero entre 1 y " + fmt(+field.max) + ".";
        else if (field === ceiling && +ceiling.value < +rate.value)
          issue = "El máximo debe ser al menos " + rate.value + " eventos/s.";
      }
      error.textContent = issue;
      field.setAttribute("aria-invalid", String(!!issue));
      if (issue) {
        invalid = true;
        if (rules.contains(field)) rules.open = true;
        else invalidPlan = true;
      }
    }
    startButton.disabled = !ready || active || invalid;
    breakdown.hidden = true;
    if (invalidPlan) {
      headline.textContent = "Revisa los valores marcados";
      detail.textContent =
        +rate.value > 100 && !stepped && +duration.value
          ? "Con " +
            duration.selectedOptions[0].text +
            " puedes programar hasta " +
            fmt(+duration.value * 60 * 100) +
            " eventos. Para generar una cantidad exacta de hasta 10.000, usa «Cantidad» en el generador manual."
          : "El total aparecerá cuando los valores sean válidos.";
      return;
    }
    const plan = {
      mode: mode.value,
      minutes: +duration.value,
      rate: +rate.value,
      ...(stepped
        ? { step: +step.value, stage: +stage.value, ceiling: +ceiling.value }
        : {}),
      thresholds: { lag: +lag.value, latency: +latency.value },
    };
    const { total, seconds, stages } = forecast(plan);
    headline.textContent =
      fmt(total) +
      (plan.minutes ? " eventos programados" : " eventos en el primer minuto");
    detail.textContent =
      (stepped
        ? "Empieza con " +
          plan.rate +
          " eventos/s y suma " +
          plan.step +
          " cada " +
          plan.stage +
          " s hasta un máximo de " +
          plan.ceiling +
          " eventos/s."
        : plan.rate +
          " eventos/s × " +
          seconds +
          " segundos = " +
          fmt(total) +
          " eventos.") +
      (plan.minutes
        ? " Duración: " + duration.selectedOptions[0].text + "."
        : " Seguirá generando hasta que pulses Detener. El total depende de cuándo lo detengas.");
    if (stepped) {
      breakdown.hidden = false;
      rows.replaceChildren();
      summary.textContent = plan.minutes
        ? "Ver eventos por etapa"
        : "Ver etapas del primer minuto";
      table(
        rows,
        ["Desde", "Hasta", "Eventos/s", "Eventos"],
        stages.map(([a, b, r, n]) => [a + " s", b + " s", r, fmt(n)]),
      );
    }
    return invalid ? null : plan;
  }
  forms.oninput = forms.onchange = render;
  render();
  return async (status) => {
    ready = true;
    active = !!status.active;
    startButton.hidden = active;
    stopButton.hidden = !active;
    const current = status.runs.find((r) => r.id === status.active);
    const last = current || status.runs[0];
    if (current) {
      const p = current.profile;
      mode.value = p.mode;
      duration.value = p.minutes;
      rate.value = p.rate;
      if (p.mode === "stepped") {
        step.value = p.step;
        stage.value = p.stage;
        ceiling.value = p.ceiling;
      }
      lag.value = p.thresholds?.lag ?? 100;
      latency.value = p.thresholds?.latency ?? 2000;
    }
    for (const f of forms.querySelectorAll("input,select")) f.disabled = active;
    render();
    body.replaceChildren(
      el(
        "p",
        active
          ? "Simulación en curso · " + current?.state
          : "Listo para iniciar · " + status.mode,
      ),
    );
    if (last) {
      const r = last.result || {};
      body.append(
        el(
          "p",
          (active ? "Última medición" : "Última ejecución · " + last.state) +
            " · " +
            (r.attempted == null
              ? "Esperando la primera muestra…"
              : fmt(r.attempted) +
                " intentados · " +
                fmt(r.accepted) +
                " confirmados por Kafka · " +
                fmt(r.stored) +
                " guardados en PostGIS"),
        ),
      );
    }
  };
}
