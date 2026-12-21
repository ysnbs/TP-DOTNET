"""Builds the PDF report from COMPTE_RENDU.md (markdown -> HTML -> Chromium PDF).

    python docs/scripts/build_pdf.py <output.pdf>
"""
import sys
from pathlib import Path

import markdown
from playwright.sync_api import sync_playwright

DOCS = Path(__file__).resolve().parent.parent
out = Path(sys.argv[1]).resolve() if len(sys.argv) > 1 else DOCS / "COMPTE_RENDU.pdf"

body = markdown.markdown((DOCS / "COMPTE_RENDU.md").read_text(encoding="utf-8"),
                         extensions=["tables", "fenced_code"])
css = """
@page { size: A4; margin: 16mm 14mm; }
body { font-family: 'Segoe UI', Arial, sans-serif; font-size: 10.5pt; line-height: 1.45; color: #1f2328; }
h1 { font-size: 20pt; border-bottom: 2px solid #2c3e50; padding-bottom: 6px; }
h2 { font-size: 15pt; color: #2c3e50; margin-top: 22px; border-bottom: 1px solid #ddd; padding-bottom: 3px; break-after: avoid; }
h3 { font-size: 12pt; margin-top: 16px; break-after: avoid; }
table { border-collapse: collapse; width: 100%; margin: 8px 0; font-size: 9.5pt; }
tr { break-inside: avoid; }
thead { display: table-header-group; }
th, td { border: 1px solid #cfd4da; padding: 5px 7px; vertical-align: top; text-align: left; }
th { background: #2c3e50; color: #fff; }
code { font-family: Consolas, monospace; font-size: 9pt; background: #f2f4f6; padding: 0 3px; border-radius: 3px; }
pre { background: #f6f8fa; border: 1px solid #e1e4e8; padding: 8px 10px; white-space: pre-wrap; word-break: break-word; }
pre code { background: none; padding: 0; font-size: 8.5pt; }
img { max-width: 92%; max-height: 105mm; border: 1px solid #ccc; display: block; margin: 6px auto; break-inside: avoid; }
hr { border: 0; border-top: 1px solid #ddd; }
p, li { orphans: 3; widows: 3; }
h3 + p, h2 + p { break-before: avoid; }
"""
html = f"<!DOCTYPE html><html lang='fr'><head><meta charset='utf-8'><style>{css}</style></head><body>{body}</body></html>"
tmp = DOCS / "_report.html"
tmp.write_text(html, encoding="utf-8")
try:
    with sync_playwright() as p:
        b = p.chromium.launch()
        page = b.new_page()
        page.goto(tmp.as_uri())
        page.wait_for_load_state("networkidle")
        page.pdf(path=str(out), format="A4", print_background=True,
                 display_header_footer=True, header_template="<span></span>",
                 footer_template="<div style='font-size:8px;width:100%;text-align:center;color:#888'>TP4 – <span class='pageNumber'></span>/<span class='totalPages'></span></div>",
                 margin={"top": "16mm", "bottom": "16mm", "left": "14mm", "right": "14mm"})
        b.close()
finally:
    tmp.unlink(missing_ok=True)
print(out)
