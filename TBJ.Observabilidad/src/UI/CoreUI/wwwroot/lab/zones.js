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
  num,
  table,
  pie,
}) {
  const name = el("input");
  name.placeholder = "Nombre de zona";
  name.setAttribute("aria-label", "Nombre de zona");
  forms.append(name);
  const chosen = select("Zona", [], forms),
    hours = number("Últimas horas", 24, 1, 720, forms);
  const mapNode = el("div", null, "lab-map"),
    info = el("div");
  body.append(mapNode, info);
  const map = (state.map = L.map(mapNode).setView([-0.2, -78.5], 12));
  L.tileLayer("https://tile.openstreetmap.org/{z}/{x}/{y}.png", {
    attribution: "© OpenStreetMap contributors",
    maxZoom: 19,
  }).addTo(map);
  let vertices = [],
    last = "",
    draft = L.polygon([], { color: "#dc7900" }).addTo(map);
  const layer = L.layerGroup().addTo(map);
  map.on("click", (e) => {
    if (state.writing) return;
    vertices.push(e.latlng);
    draft.setLatLngs(vertices);
  });
  action(forms, "Deshacer vértice", () => {
    vertices.pop();
    draft.setLatLngs(vertices);
  });
  action(forms, "Guardar polígono", async () => {
    const title = name.value.trim();
    if (!title || vertices.length < 3)
      throw Error("Escribe un nombre y selecciona al menos tres vértices.");
    const zone = (await api("zones")).find((z) => z.name === title);
    if (
      !(await ask(
        zone ? "Reemplazar polígono" : "Guardar zona",
        title + " · " + vertices.length + " vértices",
      ))
    )
      return;
    const coordinates = vertices.map((v) => [v.lng, v.lat]);
    const fingerprint = JSON.stringify([title, coordinates]);
    if (state.pending?.fingerprint !== fingerprint)
      state.pending = { fingerprint, operation: crypto.randomUUID() };
    const { operation } = state.pending;
    let saved;
    try {
      saved = await api("zones", "", {
        name: title,
        coordinates,
        operation,
        revision: zone?.revision || 0,
      });
    } catch (e) {
      if (!e.transport) throw e;
      saved = await api("zone-operation", "id=" + operation);
      if (!saved)
        throw Error(
          "No se pudo confirmar el guardado. Se conserva el dibujo para reintentar.",
        );
    }
    state.pending = null;
    toast("Zona guardada · " + title + " · versión " + saved.revision);
    state.newZone = name.value.trim();
    name.value = "";
    vertices = [];
    draft.setLatLngs([]);
    await refresh();
  });
  const selected = new Set();
  const picker = el("details", null, "tbj-picker"),
    caption = el("summary", "Seleccionar zonas"),
    list = el("div");
  picker.append(caption, list);
  chosen.parentElement.replaceWith(picker);
  let initialized = false;
  hours.onchange = refresh;
  return async (status) => {
    const zones = await api("zones");
    if (map !== state.map) return;
    if (!initialized && zones.length) {
      selected.add(zones[0].id);
      initialized = true;
    }
    if (state.newZone) {
      const added = zones.find((z) => z.name === state.newZone);
      if (added) selected.add(added.id);
      state.newZone = null;
    }
    const signature = JSON.stringify(
      zones.map((z) => [z.id, z.revision, selected.has(z.id)]),
    );
    if (state.signature !== signature) list.replaceChildren();
    for (const z of zones) {
      z.color = "hsl(" + (parseInt(z.id.slice(0, 6), 16) % 360) + " 68% 36%)";
      if (state.signature === signature) continue;
      const field = el("label"),
        check = el("input");
      check.type = "checkbox";
      check.checked = selected.has(z.id);
      check.onchange = () => {
        if (check.checked) selected.add(z.id);
        else selected.delete(z.id);
        refresh();
      };
      field.style.color = z.color;
      field.append(check, el("span", z.name));
      list.append(field);
    }
    state.signature = signature;
    const active = zones.filter((z) => selected.has(z.id));
    caption.textContent = "Zonas seleccionadas · " + active.length;

    if (!active.length) {
      layer.clearLayers();
      info.textContent =
        "Selecciona zonas o marca tres vértices en el mapa y guarda un polígono.";
      return;
    }
    const query = "hours=" + Number(hours.value);
    const total = await api(
      "combined",
      query + active.map((z) => "&id=" + z.id).join(""),
    );
    if (map !== state.map) return;
    const stats = await Promise.all(
      active.map((z) => api("zone", "id=" + z.id + "&" + query)),
    );
    if (map !== state.map) return;
    layer.clearLayers();
    info.replaceChildren();
    info.append(
      el(
        "h3",
        num(total.total) + " capturas únicas en las zonas seleccionadas",
      ),
      el(
        "p",
        "Cada zona incluye las capturas de su intersección. El total las cuenta una sola vez. En rojo se muestran puntos alejados. Se dibujan hasta 500 puntos por zona, empezando por los más alejados.",
      ),
    );
    const bounds = L.latLngBounds([]),
      rows = [];
    for (const z of active) {
      const d = stats[active.indexOf(z)];
      if (d.total >= 8)
        pie(info, z.name + " · últimas " + hours.value + " horas", [
          ["Dentro del umbral", d.total - d.atypical],
          ["Alejadas", d.atypical],
        ]);
      if (map !== state.map) return;
      const polygon = L.geoJSON(z.boundary, {
        style: { color: z.color },
        interactive: false,
      }).addTo(layer);
      bounds.extend(polygon.getBounds());
      rows.push([
        z.name,
        num(d.total),
        num(d.speed),
        d.total < 8 ? "Mínimo 8 capturas" : num(d.threshold),
        d.total < 8 ? "—" : num(d.atypical),
      ]);
      for (const p of d.points || [])
        L.circleMarker([p.lat, p.lon], {
          radius: 4,
          color: p.far && d.total >= 8 ? "#c22827" : z.color,
        })
          .bindTooltip(
            el("span", z.name + " · " + num(p.distance) + " m al centro"),
          )
          .addTo(layer);
    }
    const key = active.map((z) => z.id).join();
    if (last !== key) {
      map.fitBounds(bounds, { animate: false, padding: [15, 15] });
      last = key;
    }
    table(
      info,
      ["Zona", "Capturas", "Media (km/h)", "Umbral (m)", "Alejadas"],
      rows,
    );
  };
}
