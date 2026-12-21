"""
TP4 - Q9, Q10, Q11 evidence.

    ADMIN_PASSWORD=... python docs/scripts/security_checks.py <label>

<label> is used in the output file names (e.g. "avant_correction" / "apres_correction").
Q11: client A rents a movie, client B opens /Rental/Details/{id of A's rental}.
Q10: the admin opens /Statistics/Concurrency (replay of two simultaneous rentals).
Q9 : raw status of /Genre/Create for an anonymous user and for a client.
"""
from __future__ import annotations

import os
import sys
import time
from pathlib import Path

from playwright.sync_api import BrowserContext, Page, sync_playwright

BASE = os.environ.get("BASE_URL", "http://localhost:5056")
DOCS = Path(__file__).resolve().parent.parent
ADMIN_EMAIL = os.environ.get("ADMIN_EMAIL", "admin@movierental.local")
ADMIN_PASSWORD = os.environ["ADMIN_PASSWORD"]
PASSWORD = "Client123!"


def register(page: Page, email: str, city: str) -> None:
    page.goto(f"{BASE}/Identity/Account/Register")
    page.fill("#Input_Email", email)
    page.fill("#Input_City", city)
    page.fill("#Input_Password", PASSWORD)
    page.fill("#Input_ConfirmPassword", PASSWORD)
    page.click("#registerSubmit")
    page.wait_for_load_state("networkidle")


def raw(ctx: BrowserContext, path: str) -> str:
    r = ctx.request.get(BASE + path, max_redirects=0)
    loc = r.headers.get("location", "")
    return f"HTTP {r.status}" + (f" -> Location: {loc}" if loc else "")


def main() -> int:
    label = sys.argv[1] if len(sys.argv) > 1 else "run"
    stamp = int(time.time())
    out: list[str] = []
    (DOCS / "screens").mkdir(exist_ok=True)

    with sync_playwright() as p:
        browser = p.chromium.launch(headless=True)

        # Q9
        anon = browser.new_context()
        out.append(f"[Q9] anonyme GET /Genre/Create : {raw(anon, '/Genre/Create')}")
        anon.close()

        # Q11: client A rents the first available movie
        ctx_a = browser.new_context(viewport={"width": 1280, "height": 720})
        a = ctx_a.new_page()
        email_a = f"alice{stamp}@test.com"
        register(a, email_a, "Sousse")
        rental_id = None
        for mid in range(1, 11):
            a.goto(f"{BASE}/Movie/Details/{mid}")
            if a.locator("#rent-button").count():
                a.click("#rent-button")
                a.wait_for_load_state("networkidle")
                href = a.locator("a:has-text('Détails')").first.get_attribute("href")
                rental_id = int((href or "").rstrip("/").split("/")[-1])
                break
        out.append(f"[Q11] client A ({email_a}) a créé la location n°{rental_id}")

        ctx_b = browser.new_context(viewport={"width": 1280, "height": 720})
        b = ctx_b.new_page()
        email_b = f"bob{stamp}@test.com"
        register(b, email_b, "Bizerte")
        out.append(f"[Q9] client GET /Genre/Create : {raw(ctx_b, '/Genre/Create')}")

        resp = b.goto(f"{BASE}/Rental/Details/{rental_id}")
        shown = b.locator("#rental-customer").inner_text() if b.locator("#rental-customer").count() else "(rien)"
        b.screenshot(path=str(DOCS / "screens" / f"Q11_{label}.png"), full_page=True)
        out.append(f"[Q11] client B ({email_b}) GET /Rental/Details/{rental_id} : HTTP {resp.status if resp else '?'}, client affiché : {shown}")
        ctx_a.close()
        ctx_b.close()

        # Q10
        adm = browser.new_context()
        page = adm.new_page()
        page.goto(f"{BASE}/Identity/Account/Login")
        page.fill("#Input_Email", ADMIN_EMAIL)
        page.fill("#Input_Password", ADMIN_PASSWORD)
        page.click("#login-submit")
        page.wait_for_load_state("networkidle")
        r = adm.request.get(f"{BASE}/Statistics/Concurrency?movieId=5")
        out.append("[Q10] GET /Statistics/Concurrency?movieId=5 :")
        out.extend("      " + line for line in r.text().splitlines())
        adm.close()
        browser.close()

    text = "\n".join(out) + "\n"
    (DOCS / "traces" / f"securite_{label}.txt").write_text(text, encoding="utf-8")
    sys.stdout.buffer.write(text.encode("utf-8"))
    return 0


if __name__ == "__main__":
    sys.exit(main())
