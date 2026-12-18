import os
from pathlib import Path
from playwright.sync_api import sync_playwright, expect

with sync_playwright() as driver:
    browser = driver.chromium.launch()
    page = browser.new_page(viewport={"width": 1280, "height": 850})
    errors = []
    page.on("pageerror", lambda e: errors.append(str(e)))
    page.on("console", lambda m: print(m.text) if m.type == "error" else None)
    origin = "http://127.0.0.1:" + os.environ.get("PORT", "8181")
    find = page.locator
    def click(s):
        find(s).click(timeout=6000)
    def shot(name):
        if os.environ.get("FULL") and name != "failure":
            return
        destination = Path(os.environ.get("RUNNER_TEMP", ".")) / "editor/screens"
        destination.mkdir(parents=True, exist_ok=True)
        page.screenshot(path=destination / f"{name}.png", full_page=True)
    try:
        def column(token, field):
            return find(f'[data-row="{token}"] [data-field="{field}"] input')
        page.context.grant_permissions(["clipboard-read", "clipboard-write"], origin=origin)
        page.goto(origin + "/?store=50")
        expect(find("#tab-Products")).to_be_visible(timeout=30000)
        click("#lang")
        click("#tab-Products")
        click("#views")
        expect(find("#matches")).to_have_text("50")
        expect(find("#sum")).to_have_text("262.50")
        find("#sort").select_option("id")
        expect(find("[data-row]").first).to_have_attribute("data-row", "49")
        expect(find("#tab-Products")).not_to_contain_text("✎")

        def paste(token, field, text):
            page.evaluate("s => navigator.clipboard.writeText(s)", text)
            column(token, field).focus()
            page.keyboard.press("Control+v")

        paste(49, "Price", "10\t1\r\n20\tbad\r\n")
        expect(find("#clipboard-status")).to_contain_text("rejected")
        expect(column(49, "Price")).to_have_value("5")
        paste(49, "Price", "10\t1\r\n20\t2\r\n")
        expect(find("#clipboard-status")).to_contain_text("Pasted 4")
        expect(column(49, "Price")).to_have_value("10")
        expect(column(48, "Price")).to_have_value("20")
        expect(find("#sum")).to_have_text("285.00")
        find("#min-price").fill("10")
        find("#min-price").press("Tab")
        expect(find("#matches")).to_have_text("2")
        find("#name-query").fill("00049")
        expect(find("#matches")).to_have_text("1")
        expect(find("#sum")).to_have_text("22.00")
        find("#name-query").fill("")
        click("#group")
        expect(find(".group-row")).to_have_count(2)
        expect(find("#sum")).to_have_text("33.00")
        click("#raise")
        expect(column(49, "Price")).to_have_value("11")
        expect(find("#sum")).to_have_text("34.00")
        shot("linked")
        click("#copy-grid")
        expect(find("#clipboard-status")).to_have_text("Copied")
        copied = page.evaluate("navigator.clipboard.readText()").splitlines()
        assert copied == ["SKU-00050\t11\t1", "SKU-00049\t20\t2"], copied
        # First edit removes a row from the filter. The second must still use the frozen destination.
        paste(49, "Price", "1\t0\n30\t1")
        expect(find("#matches")).to_have_text("1")
        expect(find("#sum")).to_have_text("31.00")
        click("#clear-query")
        expect(column(0, "Price")).to_have_value("5")
        click("#last")
        expect(column(49, "Price")).to_have_value("1")
        expect(column(48, "Price")).to_have_value("30")
        click("#review")
        expect(find("#diff")).not_to_contain_text("Relative position")
        click("#reset")
        click("#tab-Products")
        expect(find("#sum")).to_have_text("262.50")
        expect(find("#matches")).to_have_text("50")
        # Paste over a page boundary in a filtered/sorted view of 10,000 products.
        page.goto(origin + "/?store=10000")
        expect(find("#tab-Products")).to_be_visible(timeout=30000)
        click("#lang")
        click("#tab-Products")
        click("#views")
        expect(find("#matches")).to_have_text("10000")
        find("#sort").select_option("id")
        paste(9975, "Price", "7\t1\n8\t2")
        expect(find("#clipboard-status")).to_have_text("Pasted 4 cells")
        expect(find("#sum")).to_have_text("52507.50")
        click("#next")
        expect(column(9974, "Price")).to_have_value("8")
        click("#last")
        paste(0, "Price", "400\n500")
        expect(find("#clipboard-status")).to_contain_text("rejected")
        expect(column(0, "Price")).to_have_value("5")
        find("#name-query").fill("SKU-00001")
        expect(find("#matches")).to_have_text("1")
        paste(0, "Name", '"SKU-00001 ""sale"""\t9\t1')
        expect(column(0, "Name")).to_have_value('SKU-00001 "sale"')
        click("#copy-grid")
        expect(find("#clipboard-status")).to_have_text("Copied")
        assert page.evaluate("navigator.clipboard.readText()") == '"SKU-00001 ""sale"""\t9\t1'
        column(0, "Name").fill("SKU-00001")
        find("#name-query").fill("")
        find("#min-price").fill("9")
        find("#min-price").press("Tab")
        expect(find("#matches")).to_have_text("1")
        column(0, "Name").fill("=1+1")
        click("#copy-grid")
        expect(find("#clipboard-status")).to_have_text("Copied")
        assert page.evaluate("navigator.clipboard.readText()").startswith("'=1+1")
        click("#review")
        click("#save")
        expect(find("#status")).to_have_text("Saved")
        click("#tab-Products")
        expect(find("#matches")).to_have_text("1")
        expect(find("#sum")).to_have_text("10.00")
        expect(find(".changed")).to_have_count(0)
        assert not errors, errors
        print("PASS GRID: clipboard / rejection / stable IDs / sort / group / filters / linked edits")
    except Exception:
        print(page.locator("body").inner_text()[:2000])
        shot("failure")
        raise
    finally:
        browser.close()
