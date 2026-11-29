import html
import json
import pathlib

root = pathlib.Path(__file__).parent
data = json.loads((root / "ui-strings.json").read_text(encoding="utf-8"))
header = """<?xml version="1.0" encoding="utf-8"?>
<root>
  <resheader name="resmimetype"><value>text/microsoft-resx</value></resheader>
  <resheader name="version"><value>2.0</value></resheader>
  <resheader name="reader"><value>System.Resources.ResXResourceReader, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value></resheader>
  <resheader name="writer"><value>System.Resources.ResXResourceWriter, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value></resheader>
"""
for culture, index in (("ar", 0), ("fr", 1)):
    lines = [header]
    for key, values in data.items():
        name = html.escape(key, quote=True)
        value = html.escape(values[index])
        lines.append(f'  <data name="{name}" xml:space="preserve"><value>{value}</value></data>')
    lines.append("</root>\n")
    (root / f"SharedResource.{culture}.resx").write_text("\n".join(lines), encoding="utf-8")
    print(culture, len(data))

js_path = pathlib.Path(__file__).resolve().parents[2] / "Baladi.CitizenPortal" / "wwwroot" / "js" / "baladi-language.js"
script = js_path.read_text(encoding="utf-8")
start = script.index("    var packs = {")
end = script.index("    function culture()")
def js_string(value: str) -> str:
    return json.dumps(value, ensure_ascii=False)

packs = ["    var packs = {"]
for culture, index in (("ar", 0), ("fr", 1)):
    packs.append(f"        {culture}: {{")
    for key, values in data.items():
        packs.append(f"            {js_string(key)}: {js_string(values[index])},")
    packs.append("        },")
packs.append("    };")
packs.append("")
js_path.write_text(script[:start] + "\n".join(packs) + "\n" + script[end:], encoding="utf-8")
desk_js = js_path.resolve().parents[3] / "Baladi.MunicipalityDesk" / "wwwroot" / "js" / "baladi-language.js"
desk_js.write_text(js_path.read_text(encoding="utf-8"), encoding="utf-8")
print("js", desk_js.exists())
