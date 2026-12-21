"""
TP4 - Partie III : déroule les 8 scénarios et produit une capture + une ligne de trace par scénario.

Prérequis :
    pip install playwright && python -m playwright install chromium
    L'application tourne sur http://localhost:5056 (dotnet run --launch-profile http)
    Variables d'environnement ADMIN_EMAIL et ADMIN_PASSWORD (le mot de passe admin vient des User Secrets).

Usage :
    python docs/scripts/scenario_screens.py
"""
from __future__ import annotations

import os
import sys
import time
from pathlib import Path

from playwright.sync_api import Page, BrowserContext, sync_playwright

BASE = os.environ.get("BASE_URL", "http://localhost:5056")
DOCS = Path(__file__).resolve().parent.parent
SCREENS = DOCS / "screens"
TRACE_FILE = DOCS / "traces" / "scenario_trace.txt"

ADMIN_EMAIL = os.environ.get("ADMIN_EMAIL", "admin@movierental.local")
ADMIN_PASSWORD = os.environ.get("ADMIN_PASSWORD")

CLIENT_EMAIL = f"client{int(time.time())}@test.com"
CLIENT_PASSWORD = "Client123!"
CLIENT_CITY = "Sfax"

trace_lines: list[str] = []


def trace(n: int, label: str, detail: str) -> None:
    line = f"[{n}] {label} -> {detail}"
    print(line)
    trace_lines.append(line)


def shot(page: Page, name: str) -> None:
    page.screenshot(path=str(SCREENS / f"{name}.png"), full_page=True)


def raw_status(ctx: BrowserContext, path: str) -> str:
    """GET without following redirects, to show the real 302 and its Location (cookies of ctx included)."""
    resp = ctx.request.get(BASE + path, max_redirects=0)
    location = resp.headers.get("location", "")
    return f"HTTP {resp.status}" + (f" Location: {location}" if location else "")


def login(page: Page, email: str, password: str) -> None:
    page.goto(f"{BASE}/Identity/Account/Login")
    page.fill("#Input_Email", email)
    page.fill("#Input_Password", password)
    page.click("#login-submit")
    page.wait_for_load_state("networkidle")


def logout(page: Page) -> None:
    btn = page.locator("#logout")
    if btn.count() > 0:
        btn.first.click()
        page.wait_for_load_state("networkidle")


def main() -> int:
    if not ADMIN_PASSWORD:
        print("ADMIN_PASSWORD manquant (variable d'environnement).", file=sys.stderr)
        return 1

    SCREENS.mkdir(parents=True, exist_ok=True)
    TRACE_FILE.parent.mkdir(parents=True, exist_ok=True)

    with sync_playwright() as p:
        browser = p.chromium.launch(headless=True)

        # ---------------- Anonyme ----------------
        anon = browser.new_context(viewport={"width": 1280, "height": 800})
        page = anon.new_page()

        # 1. Anonyme ouvre le catalogue
        resp = page.goto(f"{BASE}/Movie")
        has_link = page.locator("a:has-text('Mes locations')").count() > 0
        shot(page, "01_catalogue_anonyme")
        trace(1, "GET /Movie (anonyme)",
              f"HTTP {resp.status if resp else '?'}, lien 'Mes locations' visible : {has_link}")

        # 2. Anonyme tente /Rental/MesLocations
        raw = raw_status(anon, "/Rental/MesLocations")
        page.goto(f"{BASE}/Rental/MesLocations")
        shot(page, "02_meslocations_anonyme_redirect")
        trace(2, "GET /Rental/MesLocations (anonyme)", f"{raw} ; page finale : {page.url}")
        anon.close()

        # ---------------- Client ----------------
        client = browser.new_context(viewport={"width": 1280, "height": 800})
        page = client.new_page()

        # 3. Inscription avec ville
        page.goto(f"{BASE}/Identity/Account/Register")
        page.fill("#Input_Email", CLIENT_EMAIL)
        page.fill("#Input_City", CLIENT_CITY)
        page.fill("#Input_Password", CLIENT_PASSWORD)
        page.fill("#Input_ConfirmPassword", CLIENT_PASSWORD)
        shot(page, "03_inscription_formulaire")
        page.click("#registerSubmit")
        page.wait_for_load_state("networkidle")
        shot(page, "03_inscription")
        connected = page.locator(f"text={CLIENT_EMAIL}").count() > 0
        trace(3, f"POST /Identity/Account/Register ({CLIENT_EMAIL}, ville={CLIENT_CITY})",
              f"page finale : {page.url}, connecté : {connected}")

        # 4. Client loue un film disponible
        movie_id = None
        for mid in range(1, 11):
            r = page.goto(f"{BASE}/Movie/Details/{mid}")
            if r and r.ok and page.locator("#rent-button").count() > 0:
                movie_id = mid
                break
        if movie_id is None:
            trace(4, "Location", "ECHEC : aucun film disponible trouvé (ids 1..10)")
        else:
            # Keep the form (action + antiforgery token) to resubmit it in scenario 5.
            form = page.evaluate(
                """() => {
                    const f = document.querySelector('#rent-button').closest('form');
                    const t = f.querySelector('input[name=__RequestVerificationToken]');
                    return { action: f.getAttribute('action'), token: t ? t.value : null };
                }"""
            )
            page.click("#rent-button")
            page.wait_for_load_state("networkidle")
            shot(page, "04_location_ok")
            page.goto(f"{BASE}/Movie/Details/{movie_id}")
            still_rentable = page.locator("#rent-button").count() > 0
            shot(page, "04_film_indisponible")
            page.goto(f"{BASE}/Rental/MesLocations")
            trace(4, f"POST {form['action']}",
                  f"redirigé vers Mes locations, film {movie_id} encore louable : {still_rentable}")

            # 5. Même client relance la location du même film (même formulaire, même jeton)
            page.evaluate(
                """(form) => {
                    const f = document.createElement('form');
                    f.method = 'post';
                    f.action = form.action;
                    const t = document.createElement('input');
                    t.type = 'hidden'; t.name = '__RequestVerificationToken'; t.value = form.token;
                    f.appendChild(t);
                    document.body.appendChild(f);
                    f.submit();
                }""",
                form,
            )
            page.wait_for_load_state("networkidle")
            shot(page, "05_location_refusee")
            body = page.inner_text("body")
            message = next((l.strip() for l in body.splitlines()
                            if "lou" in l.lower() and ("déjà" in l.lower() or "indisponible" in l.lower())), "")
            trace(5, f"POST {form['action']} (deuxième fois)",
                  f"page finale : {page.url}, message : {message or '(aucun message trouvé)'}")

        # 6. Client tente Genre/Create
        raw = raw_status(client, "/Genre/Create")
        page.goto(f"{BASE}/Genre/Create")
        shot(page, "06_client_genre_create_refuse")
        trace(6, "GET /Genre/Create (client)", f"{raw} ; page finale : {page.url}")

        logout(page)
        client.close()

        # ---------------- Admin ----------------
        admin = browser.new_context(viewport={"width": 1280, "height": 800})
        page = admin.new_page()
        login(page, ADMIN_EMAIL, ADMIN_PASSWORD)

        # 7. Admin crée un genre
        genre_name = f"Documentaire {int(time.time()) % 10000}"
        page.goto(f"{BASE}/Genre/Create")
        page.fill("#Name", genre_name)
        page.click("main button[type=submit]")
        page.wait_for_load_state("networkidle")
        created = page.locator(f"text={genre_name}").count() > 0
        shot(page, "07_admin_cree_genre")
        trace(7, f"POST /Genre/Create ('{genre_name}', admin)",
              f"page finale : {page.url}, genre listé : {created}")

        # 8. Admin ouvre la liste des utilisateurs
        resp = page.goto(f"{BASE}/UserManagement")
        listed = page.locator(f"text={CLIENT_EMAIL}").count() > 0
        city = page.locator(f"text={CLIENT_CITY}").count() > 0
        shot(page, "08_admin_utilisateurs")
        trace(8, "GET /UserManagement (admin)",
              f"HTTP {resp.status if resp else '?'}, {CLIENT_EMAIL} listé : {listed}, ville {CLIENT_CITY} affichée : {city}")

        admin.close()
        browser.close()

    TRACE_FILE.write_text("\n".join(trace_lines) + "\n", encoding="utf-8")
    print(f"\nTrace écrite dans {TRACE_FILE}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
