"""One source for the on-screen comparison and both downloads."""

from base64 import b64encode
from io import BytesIO
from statistics import mean
from zoneinfo import ZoneInfo

from storage import database


def compare(ids, fmt):
    if len(ids) != 2 or ids[0] == ids[1]:
        raise ValueError("Selecciona dos pruebas diferentes.")
    with database() as db:
        runs = [
            db.execute(
                "SELECT * FROM lab.experiments WHERE id=%s AND ended IS NOT NULL AND archived_at IS NULL",
                (key,),
            ).fetchone()
            for key in ids
        ]
        if not all(runs):
            raise ValueError("Ambas pruebas deben haber terminado.")
        series = [
            [
                x["sample"]
                for x in db.execute(
                    "SELECT sample FROM lab.samples WHERE id=%s ORDER BY at", (key,)
                )
            ]
            for key in ids
        ]
    return render(runs, series, fmt)


def render(runs, series, fmt):
    rows, notes = [], []

    def metric(label, a, b):
        delta = None if a in (None, 0) or b is None else round(100 * (b - a) / a, 2)
        rows.append([label, a, b, delta])
        if (
            label
            in (
                "Latencia p95 (ms)",
                "Persistidos",
                "CPU media (núcleos)",
                "RAM media (MiB)",
            )
            and delta is not None
        ):
            notes.append(
                f"{label} en B "
                + (
                    f"cambió {delta:+.2f} % frente a A."
                    if delta
                    else "se mantuvo igual."
                )
            )

    rows.append(
        [
            "Inicio (Ecuador)",
            *[
                r["started"]
                .astimezone(ZoneInfo("America/Guayaquil"))
                .strftime("%d/%m/%Y %H:%M:%S")
                for r in runs
            ],
            None,
        ]
    )
    rows.append(["Estado", *[r["state"] for r in runs], None])
    rows.append(
        [
            "Ambiente",
            *[
                r["profile"].get(
                    "environment", "Docker" if r["resources"] else "Visual Studio"
                )
                for r in runs
            ],
            None,
        ]
    )
    rows.append(
        [
            "Perfil",
            *[
                "Escalonado" if r["profile"]["mode"] == "stepped" else "Constante"
                for r in runs
            ],
            None,
        ]
    )
    for key, name in [
        ("rate", "Inicio (ev/s)"),
        ("step", "Incremento (ev/s)"),
        ("stage", "Etapa (s)"),
        ("ceiling", "Máximo (ev/s)"),
    ]:
        if key == "rate" or any(r["profile"]["mode"] == "stepped" for r in runs):
            metric(
                name,
                *[
                    r["profile"].get(key)
                    if key == "rate" or r["profile"]["mode"] == "stepped"
                    else None
                    for r in runs
                ],
            )
    for key, name in [
        ("elapsed", "Tiempo total (s)"),
        ("actualRate", "Tasa solicitada (ev/s)"),
        ("attempted", "Intentos"),
        ("accepted", "Confirmados"),
        ("stored", "Persistidos"),
        ("stored_bytes", "Bytes persistidos"),
        ("p95", "Latencia p95 (ms)"),
        ("lag", "Pendientes Kafka"),
        ("failedBatches", "Lotes con error"),
        ("concurrentMobile", "Móviles simultáneos"),
    ]:
        metric(name, *[r["result"].get(key) for r in runs])
    for key, name in [
        ("cpuUsed", "CPU media (núcleos)"),
        ("ramUsed", "RAM media (MiB)"),
    ]:

        def average(samples, key=key):
            values = [
                sum(u[key] for u in s["usage"]) for s in samples if s.get("usage")
            ]
            return round(mean(values), 4) if values else None

        metric(name, *map(average, series))
    if runs[0]["profile"] != runs[1]["profile"] or any(
        r["state"] != "Completa" for r in runs
    ):
        notes.insert(
            0,
            "Perfiles diferentes o pruebas incompletas. Interpreta las diferencias con cautela.",
        )
    notes.append(
        "El cambio relativo usa A como base. Sin base o con base cero se omite. Las diferencias no demuestran causalidad."
    )
    if fmt == "screen":
        return {"rows": rows, "notes": notes}
    stream = BytesIO()
    headers = ["Indicador", "A", "B", "Cambio (%)"]
    if fmt == "xlsx":
        from openpyxl import Workbook
        from openpyxl.styles import Font, PatternFill

        wb = Workbook()
        ws = wb.active
        ws.title = "Comparación"
        ws.append(headers)
        for row in rows:
            ws.append(row)
        for note in notes:
            ws.append([note])
        for letter, run, samples in zip("AB", runs, series):
            sheet = wb.create_sheet("Muestras " + letter)
            sheet.append(
                [
                    "Segundos",
                    "Objetivo ev/s",
                    "Intentos",
                    "Confirmados",
                    "Persistidos",
                    "p95 ms",
                    "Pendientes",
                    "Alertas",
                ]
            )
            detail = wb.create_sheet("Servicios " + letter)
            detail.append(
                [
                    "Segundos",
                    "Servicio",
                    "Instancia",
                    "CPU núcleos",
                    "RAM MiB",
                    "Límite CPU",
                    "Límite MiB",
                ]
            )
            for sample in samples:
                sheet.append(
                    [
                        sample.get(k)
                        for k in (
                            "elapsed",
                            "target",
                            "attempted",
                            "accepted",
                            "stored",
                            "p95",
                            "lag",
                        )
                    ]
                    + [", ".join(sample.get("alerts", []))]
                )
                for u in sample.get("usage", []):
                    detail.append(
                        [
                            sample.get("elapsed"),
                            u["service"],
                            u["instance"],
                            u["cpuUsed"],
                            u["ramUsed"],
                            u["cpu"] or None,
                            u["ram"] or None,
                        ]
                    )
            conf = wb.create_sheet("Configuración " + letter)
            conf.append(["Parámetro", "Valor"])
            conf.append(["ID", str(run["id"])])
            for k, v in run["profile"].items():
                conf.append([k, str(v)])
        for sheet in wb:
            sheet.freeze_panes = "A2"
            for cell in sheet[1]:
                cell.font = Font(bold=True, color="FFFFFF")
                cell.fill = PatternFill("solid", fgColor="173E63")
                sheet.column_dimensions[cell.column_letter].width = (
                    34 if cell.column == 1 else 24
                )
        wb.save(stream)
    elif fmt == "pdf":
        from textwrap import wrap

        from reportlab.lib.pagesizes import A4
        from reportlab.pdfgen.canvas import Canvas

        pdf = Canvas(stream, pagesize=A4)
        pdf.setTitle("TBJ · Comparación de experimentos")
        pdf.setFillColorRGB(0.07, 0.21, 0.35)
        pdf.setFont("Helvetica-Bold", 18)
        pdf.drawString(36, 798, "TBJ   /   Comparación de experimentos")
        pdf.setFont("Helvetica", 9)
        for i, r in enumerate(runs):
            pdf.drawString(36, 775 - 14 * i, "AB"[i] + "   " + str(r["id"]))
        y = 730
        for i, row in enumerate([headers] + rows):
            pdf.setFont("Helvetica-Bold" if not i else "Helvetica", 10)
            for x, v in zip([36, 208, 344, 482], row):
                pdf.drawString(x, y, str(v) if v is not None else "—")
            y -= 18
        for note in notes:
            for line in wrap(note, 92):
                pdf.drawString(36, y - 10, line)
                y -= 14
        pdf.showPage()
        pdf.setFont("Helvetica-Bold", 16)
        pdf.drawString(36, 795, "Evolución   /   A en azul · B en naranja")
        for i, (key, label) in enumerate(
            [
                ("stored", "Persistidos"),
                ("p95", "Latencia p95 (ms)"),
                ("cpuUsed", "CPU (núcleos)"),
                ("ramUsed", "RAM (MiB)"),
            ]
        ):
            y = 620 - 180 * i

            def read(s, key=key):
                if key.endswith("Used"):
                    return sum(u[key] for u in s["usage"]) if s.get("usage") else None
                return s.get(key)

            peak = max([read(s) or 0 for group in series for s in group] + [0])
            end = max([s.get("elapsed", 0) for group in series for s in group] + [1])
            pdf.setFont("Helvetica", 10)
            pdf.drawString(
                36, y + 125, f"{label}    |    máximo {peak:.3f}    |    0 a {end} s"
            )
            pdf.setStrokeColorRGB(0.8, 0.85, 0.9)
            pdf.rect(36, y, 515, 110)
            for group, color in zip(series, [(0.05, 0.4, 0.6), (0.85, 0.34, 0.05)]):
                pdf.setStrokeColorRGB(*color)
                prev = None
                for sample in group:
                    value = read(sample)
                    if value is None:
                        prev = None
                        continue
                    point = (
                        36 + 515 * sample["elapsed"] / end,
                        y + 110 * value / (peak or 1),
                    )
                    if prev:
                        pdf.line(*prev, *point)
                    else:
                        pdf.circle(*point, 1)
                    prev = point
        pdf.save()
    else:
        raise ValueError("Formato inválido.")
    return {"file": b64encode(stream.getvalue()).decode()}
