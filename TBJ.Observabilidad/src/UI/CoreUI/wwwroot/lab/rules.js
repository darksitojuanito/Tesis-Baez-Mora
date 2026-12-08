export default function init({
  forms,
  body,
  api,
  action,
  refresh,
  toast,
  ask,
  el,
  select,
  levels,
  num,
}) {
  let draft,
    dirty = false,
    conflict = false,
    inputs = new Map();
  const mode = select(
    "Entorno",
    [
      ["visual", "Visual Studio"],
      ["docker", "Docker"],
    ],
    forms,
  );
  const hint = el("p"),
    grid = el("div", null, "rule-grid");
  const explanation = el(
    "p",
    "Cada métrica admite porcentaje o valor absoluto. En Docker el límite de la réplica tiene prioridad sobre la referencia. Una alerta cambia tras dos lecturas consecutivas. El margen se resta al umbral para volver al nivel anterior.",
  );
  body.append(explanation, hint, grid);
  const save = action(forms, "Guardar reglas", async () => {
    for (const input of grid.querySelectorAll("input[type=number]"))
      if (!input.reportValidity()) return;
    for (const [service, metrics] of Object.entries(draft.rules)) {
      for (const [key, r] of Object.entries(metrics)) {
        if (
          !(
            r.reference > 0 &&
            r.margin >= 0 &&
            r.margin < r.warning &&
            r.warning < r.critical
          )
        )
          throw Error(
            service +
              " · " +
              key.toUpperCase() +
              ". La referencia debe ser positiva. El margen debe ser menor que la advertencia y la advertencia menor que el nivel crítico.",
          );
      }
    }
    if (
      !(await ask(
        "Guardar reglas",
        mode.selectedOptions[0].text +
          " · Se aplicarán los umbrales a los seis servicios en la siguiente medición.",
      ))
    )
      return;
    const result = await api("rules", "", {
      mode: draft.mode,
      revision: draft.revision,
      rules: draft.rules,
    });
    dirty = false;
    draft.revision = result.revision;
    save.disabled = true;
    toast("Reglas guardadas · versión " + result.revision);
    await refresh();
  });
  save.disabled = true;
  const reset = action(forms, "Descartar cambios", async () => {
    if (
      dirty &&
      !(await ask("Descartar cambios", "Se recuperará la versión guardada."))
    )
      return;
    dirty = false;
    draft = null;
    await refresh();
  });
  mode.onchange = async () => {
    if (
      dirty &&
      !(await ask("Cambiar entorno", "Se descartarán los cambios sin guardar."))
    ) {
      mode.value = draft.mode;
      return;
    }
    draft = null;
    dirty = false;
    save.disabled = true;
    await refresh();
  };
  function render() {
    grid.replaceChildren();
    inputs.clear();
    for (const [service, metrics] of Object.entries(draft.rules)) {
      const card = el("article"),
        heading = el("h3", service),
        badge = el("span"),
        reading = el("small");
      inputs.set(service, { badge, reading });
      heading.append(badge);
      card.append(heading, reading);
      grid.append(card);
      for (const [key, r] of Object.entries(metrics)) {
        const fields = el("fieldset"),
          legend = el("legend"),
          enabled = el("input");
        enabled.type = "checkbox";
        enabled.checked = r.enabled;
        enabled.setAttribute("aria-label", "Activar " + key + " de " + service);
        enabled.onchange = () => {
          r.enabled = enabled.checked;
          changed();
        };
        const unit = key === "cpu" ? "núcleos" : "MiB";
        legend.append(
          enabled,
          document.createTextNode(" " + key.toUpperCase()),
        );
        fields.append(legend);
        card.append(fields);
        const type = select(
          "Unidad",
          [
            ["percent", "Porcentaje"],
            ["absolute", unit],
          ],
          fields,
        );
        type.value = r.unit;
        const controls = {};
        for (const [prop, text] of Object.entries({
          reference: "Referencia",
          warning: "Advertencia",
          critical: "Crítico",
          margin: "Margen",
        })) {
          const label = el("label", null, "field-" + prop),
            caption = el("span"),
            input = el("input");
          Object.assign(input, {
            type: "number",
            step: "any",
            min: prop === "margin" ? 0 : 0.0001,
            required: true,
            value: r[prop],
          });
          input.oninput = () => {
            r[prop] = input.valueAsNumber;
            changed();
          };
          label.append(caption, input);
          fields.append(label);
          controls[prop] = { caption, text, input };
        }
        function units() {
          for (const [prop, { caption, text }] of Object.entries(controls))
            caption.textContent =
              text +
              " (" +
              (prop === "reference" || type.value === "absolute" ? unit : "%") +
              ")";
          controls.reference.input.disabled = type.value === "absolute";
        }
        type.onchange = () => {
          const factor =
            type.value === "percent" ? 100 / r.reference : r.reference / 100;
          if (!Number.isFinite(factor) || factor <= 0) {
            type.value = r.unit;
            controls.reference.input.reportValidity();
            return;
          }
          for (const k of ["warning", "critical", "margin"]) {
            r[k] = Number((r[k] * factor).toFixed(5));
            controls[k].input.value = r[k];
          }
          r.unit = type.value;
          units();
          changed();
        };
        units();
      }
    }
  }
  function changed() {
    dirty = true;
    hint.textContent =
      "Cambios sin guardar. Las lecturas automáticas respetan tus ediciones.";
    save.disabled = conflict || !!draft.active;
  }
  return async () => {
    const value = await api("rules", "mode=" + mode.value);
    if (mode.value !== value.mode) return;
    if (!draft || (!dirty && draft.revision !== value.revision)) {
      draft = value;
      render();
    }
    draft.active = value.active;
    conflict = draft.revision !== value.revision;
    save.disabled = !!value.active || conflict || !dirty;
    reset.disabled = !dirty && !conflict;
    hint.textContent = conflict
      ? "Hay otra versión. Descarta el borrador para cargarla."
      : value.active
        ? "Configuración bloqueada durante el experimento."
        : dirty
          ? "Cambios sin guardar."
          : "Versión " + value.revision + " · Configuración guardada";
    for (const [service, { badge, reading }] of inputs) {
      const level = value.sample.states[service];
      badge.className = "alarm-" + level;
      badge.textContent = levels[level];
      reading.textContent =
        value.sample.rows
          .filter((r) => r.service === service)
          .map(
            (r) =>
              r.instance +
              " · " +
              num(r.cpuUsed, 3) +
              " núcleos · " +
              num(r.ramUsed) +
              " MiB" +
              (r.cpu ? " · límites " + r.cpu + " CPU / " + r.ram + " MiB" : ""),
          )
          .join(" | ") || "Sin muestra disponible";
    }
    return "6 servicios · " + mode.selectedOptions[0].text;
  };
}
