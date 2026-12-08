window.tbjConfirm = function (title, detail, destructive = false) {
  return new Promise((resolve) => {
    const dialog = document.createElement("dialog");
    dialog.className = "lab-confirm";
    const header = document.createElement("h2"),
      text = document.createElement("p");
    header.textContent = title;
    text.textContent = detail;
    const cancel = document.createElement("button"),
      ok = document.createElement("button");
    cancel.textContent = "Cancelar";
    ok.textContent = "Confirmar";
    cancel.className = "button button-outline";
    ok.className = "button button-primary";
    dialog.append(header, text);
    if (destructive) {
      const input = document.createElement("input");
      input.placeholder = "LIMPIAR";
      input.setAttribute("aria-label", "Escribe LIMPIAR");
      ok.disabled = true;
      input.oninput = () => (ok.disabled = input.value !== "LIMPIAR");
      dialog.append(input);
      ok.classList.add("danger");
    }
    dialog.append(cancel, ok);
    document.body.append(dialog);
    cancel.onclick = () => dialog.close();
    ok.onclick = () => dialog.close("ok");
    dialog.onclose = () => {
      dialog.remove();
      resolve(dialog.returnValue === "ok");
    };
    dialog.showModal();
  });
};
