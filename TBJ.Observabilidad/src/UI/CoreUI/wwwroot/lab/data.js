export default function init({
  forms,
  body,
  api,
  action,
  refresh,
  toast,
  ask,
  el,
  num,
}) {
  const clear = action(forms, "Limpiar BDD", async () => {
    const expected = await api("counts");
    if (!Number.isInteger(expected.experiments))
      throw Error("Reinicia el controlador del laboratorio para activar el archivado antes de limpiar.");
    const reply = await ask(
      "Limpiar BDD",
      "Se eliminarán " +
        expected.events +
        " eventos y " +
        expected.alerts +
        " alertas de la base compartida, incluidos los datos móviles. Se archivarán " + expected.experiments + " ejecuciones con sus muestras en Historial. Se conservan zonas y configuraciones. Escribe LIMPIAR para confirmar.",
      true,
    );
    if (!reply) return;
    const result = await api("cleanup", "", { expected, confirm: "LIMPIAR" });
    await refresh();
    toast(
      "Limpieza completada · " +
        result.events +
        " eventos y " +
        result.alerts +
        " alertas eliminados · " + result.experiments + " ejecuciones archivadas.",
    );
  });
  clear.classList.add("tbj-danger");
  return async (status) => {
    clear.disabled = !!status.active;
    const totals = await api("counts");

    body.replaceChildren(
      el(
        "h3",
        num(totals.events) + " eventos · " + num(totals.alerts) + " alertas",
      ),
      el(
        "p",
        status.active
          ? "Espera a que termine la prueba."
          : "La limpieza es permanente. Las ejecuciones pasarán a Historial en Comparar. Se conservan las muestras, zonas y configuraciones.",
      ),
    );
  };
}
