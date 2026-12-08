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
  date,
  num,
  table,
  drawBars,
  trend,
  pie,
  levels,
}) {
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
    if (
      !(await ask(
        "Aplicar configuración",
        service.value +
          " · " +
          cpu.value +
          " CPU · " +
          ram.value +
          " MiB · " +
          copies.value +
          " instancia(s)",
      ))
    )
      return;
    await api("configure", "", {
      service: service.value,
      cpu: +cpu.value,
      ram: +ram.value,
      replicas: +copies.value,
    });
    toast("Recursos actualizados");
    await refresh();
  });
  const toggle = el("input");
  toggle.type = "checkbox";
  toggle.setAttribute("role", "switch");
  const label = el("label", null, "tbj-toggle");
  label.append(el("span", "Desarrollo"), toggle, el("span", "Contenedores"));
  toggle.setAttribute(
    "aria-label",
    "Visualizar contenedores en lugar de desarrollo",
  );
  forms.prepend(label);
  let initialized = false;
  const history = { visual: [], docker: [] };
  toggle.onchange = refresh;
  return async (status) => {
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
    const sample = await api(
      "metrics",
      "mode=" + (docker ? "docker" : "visual"),
    );
    if (docker !== toggle.checked) return;
    const data = sample.rows;
    pie(
      body,
      "Estado de los seis servicios",
      ["normal", "warning", "critical", "unknown"].map((k) => [
        levels[k],
        Object.values(sample.states).filter((v) => v === k).length,
      ]),
    );
    if (!sample.at) {
      body.append(el("p", "Esperando una medición válida del entorno."));
      return;
    }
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
    body.append(el("small", "Medición · " + date(sample.at)));
    const readings = history[docker ? "docker" : "visual"];
    const now = Date.parse(sample.at) / 1000;
    if (readings.at(-1)?.sample.t !== now)
      readings.push({ sample: { t: now, usage: data } });
    if (readings.length > 40) readings.shift();
    for (const { sample } of readings)
      sample.elapsed = sample.t - readings[0].sample.t;
    table(
      body,
      [
        "Servicio",
        "Instancia",
        "Estado",
        docker ? "CPU / límite" : "CPU (núcleos)",
        docker ? "RAM / límite (MiB)" : "RAM (MiB)",
      ],
      data.map((r) => [
        r.service,
        r.instance,
        levels[r.level],
        num(r.cpuUsed, 3) + (docker ? " / " + (r.cpu || "sin límite") : ""),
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
        data.map((r) => [r.service + " · " + r.instance.slice(0, 8), r[key]]),
        unit,
      );
      if (readings.length > 1)
        trend(body, "Total en esta vista · " + unit, [readings], (s) =>
          s.usage.reduce((sum, u) => sum + u[key], 0),
        );
    }
  };
}
