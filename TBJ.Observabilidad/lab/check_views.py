"""Run manually with Python + Playwright Chromium. Intercepts all network requests."""

from pathlib import Path
from urllib.parse import urlparse

from playwright.sync_api import sync_playwright

base = Path(__file__).resolve().parents[1] / "src/UI/CoreUI/wwwroot/lab"
with sync_playwright() as p:
    b = p.chromium.launch()
    page = b.new_page()
    page.set_default_timeout(4500)
    errors = []
    page.on("pageerror", lambda e: errors.append(e.stack[:500]))

    def intercept(r):
        f = urlparse(r.request.url).path.split("/")[-1]
        if f.endswith((".css", ".js")) and (base / f).is_file():
            r.fulfill(
                path=base / f,
                content_type="text/css" if f.endswith("css") else "text/javascript",
            )
        elif f == "index":
            r.fulfill(
                content_type="text/html",
                body='<meta charset="utf-8"><link rel="stylesheet" href="dashboard.css"><link rel="stylesheet" href="leaflet.css"><script src="leaflet.js"></script><script src="dialog.js"></script><section class="lab-panel"><div class="lab-content"></div></section>',
            )
        else:
            r.abort()

    page.route("**/*", intercept)
    page.goto("http://localhost/index")
    page.evaluate("""async()=>{
 const mod=await import("./dashboard.js");
 const list=["auth-api","generador-api","mensajesgateway-api","monitoreo-api","graficador-api","coreui"];
 const metrics={rows:list.map((service,i)=>({service,instance:"PID "+i,cpuUsed:.2,ramUsed:300,level:i==2?"critical":i==3?"warning":"normal"})),at:new Date().toISOString()};
 metrics.states=Object.fromEntries(metrics.rows.map(r=>[r.service,r.level]));
 const rule={unit:"percent",reference:1,warning:75,critical:90,margin:5,enabled:true};
 const rules={mode:"visual",revision:1,rules:Object.fromEntries(list.map(s=>[s,{cpu:rule,ram:{...rule,reference:512}}])),sample:metrics};
 const results=window.fixture={history:[],samples:[],compare:{notes:[],rows:[]},rules,metrics,status:{mode:"Visual Studio",runs:[]},origins:[{source:"generator",n:14}],privacy:[{field:"Nombre",hashed:5,absent:1,unknown:0,clear:1}],counts:{events:5,alerts:2,experiments:0},flow:{sources:{mobile:1},stored:3},zones:[{name:"Quito",revision:1,id:"beef0000",boundary:{type:"Polygon",coordinates:[[[-78.51,-.19],[-78.5,-.19],[-78.5,-.20],[-78.51,-.19]]]}}],combined:{total:10},zone:{total:10,atypical:2,speed:20,threshold:1,points:[]}};
 window.calls=[];
 const bridge={invokeMethodAsync:async(m,r,q,data)=>{calls.push(r);if(m==="Local")return "Local OK";if(window.slow===r)await new Promise(done=>setTimeout(done,400));return JSON.stringify(results[r])}};
 window.show=async v=>{mod.unmount("a");await mod.mount("a",document.querySelector("section"),bridge,v,["Datos","Inicio","Grafana"].includes(v));};
}""")
    for view in [
        "Inicio",
        "Resumen",
        "Generación",
        "Actividad",
        "Datos",
        "Recursos",
        "Privacidad",
        "Comparar",
        "Recorrido",
        "Grafana",
        "Zonas",
        "Alertas",
    ]:
        page.evaluate("v=>show(v)", view)
        page.wait_for_selector("section[aria-busy=false]")
        err = page.locator(".lab-notice").inner_text()
        print(view, err or "OK")
        assert not err
        if view == "Comparar":
            assert "Completa dos" in page.locator("body").inner_text()
            page.evaluate("""() => {
                const run = {archived_at:null,id:"abc001", started:new Date(), ended:new Date(), resources:[], profile:{mode:"constant"}, state:"Completa"};
                fixture.history=[{...run, archived_at:new Date(), mode:"constant"}];
                fixture.status.runs=[{...run,id:"abc002"}];
            }""")
            page.get_by_text("Actualizar", exact=True).click()
            page.get_by_text("Tienes una prueba", exact=False).wait_for()
            page.evaluate("fixture.status.runs.push({...fixture.status.runs[0],id:'abc003'})")
            page.get_by_text("Actualizar", exact=True).click()
            page.get_by_text("Descargar PDF").wait_for()
            page.get_by_label("Mostrar").first.select_option("history")
            page.get_by_text("Archivada el", exact=False).wait_for()
            assert not page.locator(".lab-form select").nth(2).is_visible()
            page.get_by_label("Mostrar").first.select_option("current")
            page.get_by_text("Descargar PDF").wait_for()
        if view == "Recorrido":
            assert page.locator('rect[stroke="#bc2424"]').count() == 1
            assert page.locator(".flow-arrow").count() == 16
        if view == "Datos":
            page.get_by_text("Limpiar BDD", exact=True).click()
            assert page.get_by_text("Confirmar", exact=True).is_disabled()
            page.get_by_text("Cancelar").click()
        if view == "Zonas":
            page.get_by_placeholder("Nombre de zona").fill("Borrador")
            page.get_by_text("Actualizar", exact=True).click()
            assert page.get_by_placeholder("Nombre de zona").input_value() == "Borrador"
        if view == "Alertas":
            assert page.locator(".rule-grid article").count() == 6
            page.locator("fieldset select").first.select_option("absolute")
            page.get_by_text("Actualizar", exact=True).click()
            assert page.locator("fieldset select").first.input_value() == "absolute"
            assert page.locator(".field-warning input").first.input_value() == "0.75"
    page.locator(".field-warning input").first.fill("0.66")
    page.locator(".field-warning input").first.focus()
    page.wait_for_timeout(47700)
    assert page.locator(".field-warning input").first.input_value() == "0.66"
    assert page.evaluate(
        "document.activeElement===document.querySelector('.field-warning input')"
    )
    assert page.evaluate("calls.filter(x=>x==='rules').length") >= 5
    page.evaluate("()=>{window.slow='metrics';void show('Recursos')}")
    page.wait_for_timeout(100)
    page.evaluate("show('Privacidad')")
    page.wait_for_timeout(600)
    assert (
        page.locator(".tbj-pie").count() == 1
        and "PID " not in page.locator("body").inner_text()
    )
    for width in (375, 1280):
        page.set_viewport_size({"width": width, "height": 820})
        ring = page.locator(".tbj-pie > div").bounding_box()
        box = page.locator(".tbj-pie").bounding_box()
        assert ring["width"] == ring["height"] == 186
        assert abs(ring["x"] + 93 - box["x"] - box["width"] / 2) < 1
    print("race ok", errors)
    assert not errors
    b.close()
