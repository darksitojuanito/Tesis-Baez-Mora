// Arrows show direction. Only measured traffic uses teal.
export function network(host, flow, states = {}, levels = {}) {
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
  svg.setAttribute("viewBox", "0 0 1226 270");
  svg.setAttribute(
    "aria-label",
    "Recorrido de datos. Selecciona una etapa para ver su función.",
  );
  const info = document.createElement("p");
  const arrows = [];
  const reduced = matchMedia("(prefers-reduced-motion: reduce)").matches;
  info.textContent =
    "Las flechas indican dirección. " +
    (flow
      ? "Verde = tráfico medido en los últimos 30 segundos. Línea discontinua = sin medición directa."
      : "Prometheus sin respuesta. Las rutas indican el recorrido previsto.");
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
      [xx, yy] = nodes[b];
    // Travel only between card edges so arrows never disappear behind a node.
    const vertical = x === xx;
    const diagonal = !vertical && y !== yy;
    const offset = diagonal ? Math.sign(yy - y) * 20 : 0;
    const x1 = vertical ? x : x + 63,
      x2 = vertical ? xx : xx - 63;
    const y1 = vertical ? y + 28 : y + offset;
    const y2 = vertical ? yy - 28 : yy - offset;
    const mid = (x1 + x2) / 2;
    const d = vertical
      ? `M${x1} ${y1} V${y2}`
      : `M${x1} ${y1} C${mid} ${y1} ${mid} ${y2} ${x2} ${y2}`;
    const active = n > 0;
    shape("path", {
      d,
      fill: "none",
      stroke: active ? "#62c8b6" : "#a2b6c8",
      "stroke-width": 2 + Math.min(5, Math.log1p(n || 0)),
      "stroke-dasharray": n == null ? "5 5" : "none",
    });
    const duration = active
      ? Math.max(0.85, 1.7 / (1 + Math.log1p(n) / 4))
      : 2.2;
    for (let j = 0; j < (reduced ? 1 : 2); j++) {
      const arrow = shape("path", {
        class: "flow-arrow",
        d: "M-5 -5 L1 0 L-5 5",
        stroke: active ? "#005a4c" : "#255e78",
        fill: "none",
        "stroke-width": 2.6,
        "stroke-linecap": "round",
        "stroke-linejoin": "round",
      });
      if (reduced) {
        const angle = (Math.atan2(2 * (y2 - y1), x2 - x1) * 180) / Math.PI;
        arrow.setAttribute(
          "transform",
          `translate(${mid} ${(y1 + y2) / 2}) rotate(${angle})`,
        );
      } else {
        arrows.push((seconds) => {
          const t = (seconds / duration + j / 2) % 1;
          const u = 1 - t;
          // Cubic curve with horizontal tangents at the card boundaries.
          const px = u * u * u * x1 + 3 * u * t * mid + t * t * t * x2;
          const py = vertical
            ? y1 + t * (y2 - y1)
            : y1 + t * t * (3 - 2 * t) * (y2 - y1);
          const angle = vertical
            ? 90
            : (Math.atan2(4 * u * t * (y2 - y1), (u * u + t * t) * (x2 - x1)) *
                180) /
              Math.PI;
          arrow.setAttribute(
            "transform",
            `translate(${px} ${py}) rotate(${angle})`,
          );
        });
      }
    }
  }
  const services = {
    Auth: "auth-api",
    Generador: "generador-api",
    Gateway: "mensajesgateway-api",
    Monitoreo: "monitoreo-api",
    Graficador: "graficador-api",
    CoreUI: "coreui",
  };
  const palette = {
    normal: ["#e7f7ef", "#14794d"],
    warning: ["#fff2dd", "#b65403"],
    critical: ["#ffebeb", "#bc2424"],
    unknown: ["#f1f5f9", "#66778a"],
  };
  for (const [x, y, title, sub, hint] of nodes) {
    const level = states[services[title]] || "unknown";
    const [fill, stroke] = palette[level];
    const label = levels[level] || "Sin medición";
    const g = shape("g", {
      tabindex: 0,
      role: "button",
      "aria-label": title + " · " + label + " · " + sub,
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
        fill,
        stroke,
        "stroke-width": level === "critical" || level === "warning" ? 3 : 1,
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
    if (services[title]) {
      shape(
        "text",
        {
          y: 42,
          "text-anchor": "middle",
          "font-size": 12,
          fill: stroke,
          "font-weight": 700,
        },
        label,
        g,
      );
    }
    g.onclick = () => {
      host.dataset.selected = title;
      info.textContent = title + " · " + label + " · " + hint;
    };
    if (host.dataset.selected === title) g.onclick();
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
  const scroll = host.firstChild?.scrollLeft || 0;
  const focus = host.contains(document.activeElement)
    ? document.activeElement.querySelector("text")?.textContent
    : null;
  host.replaceChildren(wrap, info);
  wrap.scrollLeft = scroll;
  if (focus)
    Array.from(svg.querySelectorAll("g"))
      .find((g) => g.querySelector("text").textContent === focus)
      ?.focus({ preventScroll: true });
  function tick(ms) {
    if (!svg.isConnected) return;
    for (const move of arrows) move(ms / 1000);
    requestAnimationFrame(tick);
  }
  if (arrows.length) tick(performance.now());
}
