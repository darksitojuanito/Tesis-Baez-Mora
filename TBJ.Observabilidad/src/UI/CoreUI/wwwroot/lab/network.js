// Each animated edge represents an aggregate rate, never a tracked individual.
export function network(host, flow) {
  const svg = document.createElementNS("http://www.w3.org/2000/svg", "svg");
  function shape(tag, attrs, text, parent = svg) {
    const node = document.createElementNS(svg.namespaceURI, tag);
    for (const [name, value] of Object.entries(attrs))
      node.setAttribute(name, value);
    if (text != null) node.textContent = text;
    parent.append(node);
    return node;
  }
  const rate = (n) =>
    Number.isFinite(n)
      ? n.toLocaleString("es-EC", { maximumFractionDigits: 2 }) + " ev/s"
      : "Sin medición";
  const f = flow?.sources || {};
  const total = Object.keys(f).length
    ? Object.values(f).reduce((a, b) => a + b, 0)
    : null;
  const nodes = [
    [
      86,
      65,
      "Móvil",
      rate(f.mobile),
      "Dispositivo Android · actividad según publicaciones confirmadas.",
    ],
    [
      86,
      215,
      "Generador",
      rate(f.generator),
      "Tráfico sintético · incluye simulaciones manuales y automáticas.",
    ],
    [
      264,
      140,
      "Gateway",
      rate(total),
      "Valida y aplica HMAC según la configuración. " +
        (flow?.bytes == null
          ? "Sin medición de volumen."
          : Math.round(flow.bytes) + " bytes/s publicados."),
    ],
    [
      439,
      140,
      "Kafka",
      "Transporte",
      "La confirmación de publicación no garantiza la escritura en la base.",
    ],
    [
      614,
      140,
      "Monitoreo",
      rate(flow?.stored),
      "Consume el tópico y guarda eventos. La tasa corresponde a escrituras confirmadas.",
    ],
    [
      789,
      140,
      "PostGIS",
      "Persistencia",
      "Almacena eventos geográficos y alertas.",
    ],
    [
      965,
      140,
      "Graficador",
      "Consulta",
      "Consulta las posiciones y alertas para CoreUI.",
    ],
    [
      1140,
      140,
      "CoreUI",
      "Visualización",
      "Presenta las consultas cada 15 segundos.",
    ],
    [
      264,
      32,
      "Auth",
      "Identidad",
      "Emite los tokens de acceso. La línea indica una dependencia.",
    ],
  ];
  svg.setAttribute("viewBox", "0 0 1226 257");
  svg.setAttribute(
    "aria-label",
    "Recorrido de datos. Selecciona una etapa para ver su función.",
  );
  const info = document.createElement("p");
  info.textContent = flow
    ? "Promedio de los últimos 2 minutos · El movimiento representa tasas agregadas. Línea discontinua = sin medición directa."
    : "Prometheus sin respuesta. Se muestra la arquitectura sin tráfico estimado.";
  for (const [a, b, n] of [
    [0, 2, f.mobile],
    [1, 2, f.generator],
    [2, 3, total],
    [3, 4, null],
    [4, 5, flow?.stored],
    [5, 6, null],
    [6, 7, null],
    [8, 2, null],
  ]) {
    const [x, y] = nodes[a],
      [xx, yy] = nodes[b],
      mid = (x + xx) / 2;
    const d =
      "M" +
      x +
      " " +
      y +
      " C" +
      mid +
      " " +
      y +
      " " +
      mid +
      " " +
      yy +
      " " +
      xx +
      " " +
      yy;
    shape("path", {
      d,
      fill: "none",
      stroke: n > 0 ? "#18867e" : "#a2b6c8",
      "stroke-width": 2 + Math.min(7, Math.log1p(n || 0)),
      "stroke-dasharray": n == null ? "5 5" : "none",
    });
    if (n > 0 && !matchMedia("(prefers-reduced-motion: reduce)").matches)
      for (let j = 0; j < 4; j++) {
        const dot = shape("circle", { r: 3.5, fill: "#073870" });
        const dur = 3 / (1 + Math.log1p(n) / 3);
        shape(
          "animateMotion",
          {
            path: d,
            dur: dur + "s",
            begin: (-j * dur) / 4 + "s",
            repeatCount: "indefinite",
          },
          null,
          dot,
        );
      }
  }
  for (const [a, b] of [
    [0, 2],
    [1, 2],
    [2, 3],
    [3, 4],
    [4, 5],
    [5, 6],
    [6, 7],
  ]) {
    const [x, y] = nodes[a],
      [xx, yy] = nodes[b];
    shape("path", {
      d: "M-5 -5 L1 0 L-5 5",
      transform:
        "translate(" +
        (x + xx) / 2 +
        " " +
        (y + yy) / 2 +
        ") rotate(" +
        (Math.atan2(2 * (yy - y), xx - x) * 180) / Math.PI +
        ")",
      stroke: "#255e78",
      "stroke-width": 2,
      fill: "none",
    });
  }
  for (const [x, y, title, sub, hint] of nodes) {
    const g = shape("g", {
      tabindex: 0,
      role: "button",
      "aria-label": title + " · " + sub,
      transform: "translate(" + x + " " + y + ")",
    });
    shape(
      "rect",
      {
        x: -63,
        y: -28,
        width: 126,
        height: 56,
        rx: 13,
        fill: "#f1f7fc",
        stroke: "#8daeca",
      },
      null,
      g,
    );
    shape(
      "text",
      { y: -4, "text-anchor": "middle", "font-weight": 700, fill: "#133757" },
      title,
      g,
    );
    shape(
      "text",
      { y: 15, "text-anchor": "middle", "font-size": 12, fill: "#306575" },
      sub,
      g,
    );
    g.onclick = () => (info.textContent = title + " · " + hint);
    g.onkeydown = (e) => {
      if (["Enter", " "].includes(e.key)) {
        e.preventDefault();
        g.onclick();
      }
    };
  }
  const wrap = document.createElement("div");
  wrap.className = "tbj-network";
  wrap.append(svg);
  host.replaceChildren(wrap, info);
}
