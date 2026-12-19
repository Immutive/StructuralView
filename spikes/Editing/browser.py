import hashlib
import os
from pathlib import Path
from statistics import median
from math import ceil
from playwright.sync_api import sync_playwright, expect

with sync_playwright() as driver:
    browser = driver.chromium.launch()
    page = browser.new_page(viewport={"width": 1280, "height": 850})
    errors = []
    phases = []
    def collect(message):
        if "STORE_PHASE " in message.text:
            phases.append(message.text.split("STORE_PHASE ")[-1])
    page.on("console", collect)
    page.on("pageerror", lambda e: errors.append(str(e)))
    page.on("console", lambda m: print(m.text) if m.type == "error" else None)
    origin = "http://127.0.0.1:" + os.environ.get("PORT", "8181")
    page.goto(origin + "/")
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
        expect(find("#tab-Shipping")).to_contain_text("配送", timeout=30000)
        expect(find(".group")).to_contain_text("送料")
        fee = find(".group input")
        fee.fill("1.23456789")
        click("#tab-Lines")
        price = '[data-row="0"] [data-field="UnitPrice"]'
        qty = '[data-row="0"] [data-field="Quantity"]'
        expect(find("table")).to_contain_text("単価")
        find(price+" input").fill("150")
        find(qty+" input").fill("1e-")
        click("#lang")
        expect(find("table")).to_contain_text("Unit price")
        expect(find(qty+" input")).to_have_value("1e-")
        click('[data-row="0"] .down')
        expect(find("tbody tr").last).to_have_attribute("data-row", "0")
        expect(find(qty+" input")).to_have_attribute("aria-invalid", "true")
        click("#review")
        expect(find("#save")).to_be_disabled()
        expect(find("#diff")).to_have_count(0)
        click("#tab-Lines")
        find(qty+" input").fill("3")
        expect(find('[data-row="0"] [data-field="Subtotal"]')).to_have_text("450")
        expect(find(".changed")).to_have_count(2)
        shot("order")
        click("#highlight")
        expect(find("section")).to_have_class("outline")
        click(price+" .undo")
        expect(find(price+" input")).to_have_value("100")
        find(qty+" input").fill("1")
        expect(find(".changed")).to_have_count(0)
        click('[data-row="0"] .undo-row')
        click("#add")
        expect(find("tbody tr")).to_have_count(3)
        click("tbody tr:last-child .remove")
        expect(find("tbody tr")).to_have_count(2)
        click("#tab-Shipping")
        expect(fee).to_have_value("1.23456789")
        click("#reset")
        expect(fee).to_have_value("1200")
        fee.fill("1.23456789")
        click("#tab-Lines")
        find(qty+" input").fill("4")
        click("#review")
        expect(find("#diff")).to_contain_text("Quantity")
        expect(find("#diff")).to_contain_text("400")
        click("#fail")
        click("#save")
        expect(find("#status")).to_contain_text("Save failed")
        expect(find("#diff")).to_contain_text("400")
        click("#fail")
        click("#conflict")
        click("#save")
        expect(find("#status")).to_contain_text("Conflict")
        expect(find("#diff")).to_contain_text("400")
        click("#tab-Shipping")
        expect(fee).to_have_value("1.23456789")
        click("#review")
        click("#conflict")
        click("#save")
        expect(find("#status")).to_have_text("Saved")
        expect(find("#save")).to_be_disabled()
        click("#tab-Shipping")
        expect(fee).to_have_value("1.23456789")
        click("#tab-Lines")
        expect(find(qty+" input")).to_have_value("4")
        expect(find(".changed")).to_have_count(0)
        find(qty+" input").fill("2")
        click("#lang")
        page.set_viewport_size({"width": 375, "height": 780})
        expect(find(qty+" .undo")).to_contain_text("4")
        assert page.evaluate("document.documentElement.scrollWidth <= innerWidth")
        shot("narrow")
        click("#review")
        expect(find("#diff")).to_contain_text("数量")
        shot("review")
        assert not errors, errors
        print("PASS WASM: language / precision / pending text / moves / revert / save retry / 375px")
        def action_ms(selector, target, text):
            # Measure inside the page, excluding the Playwright transport and locator wait.
            return find(selector).evaluate("""async (button, args) => {
                const [selector, text] = args;
                if (button.disabled) throw Error("Disabled " + button.id);
                const rendered = new Promise((resolve, reject) => {
                    const timer = setTimeout(() => reject(Error("Timeout " + selector)), 20000);
                    const observer = new MutationObserver(() => {
                        const node = document.querySelector(selector);
                        if (!node || !node.textContent.includes(text)) return;
                        clearTimeout(timer);
                        observer.disconnect();
                        resolve(performance.now());
                    });
                    observer.observe(document.querySelector("#app"), {subtree:true, childList:true, characterData:true});
                });
                const start = performance.now();
                button.click();
                return (await rendered) - start;
            }""", [target, text])

        def repeat_review(scenario, size, expected):
            times = []
            phases.clear()
            for _ in range(7):
                click("#tab-Products")
                times.append(action_ms("#review", "#diff", expected))
            row_count = find("#diff tr").count()
            digest = hashlib.sha256(find("#diff").inner_html().encode()).hexdigest()
            chars = find("#diff").evaluate("e => e.textContent.length")
            print(f"REVIEW rows={size} case={scenario} n=5 median_ms={median(times[2:]):.2f} "
                  f"max_ms={max(times[2:]):.2f} html_rows={row_count} text_chars={chars} sha256={digest}")
            if len(phases) >= 5:
                metrics = [median(v) for v in zip(*(map(float, row.split()) for row in phases[-5:]))]
                if scenario == "move":
                    assert metrics[6] == (size + 2 if os.environ.get("FULL") else 2), metrics
                print(f"PHASE rows={size} case={scenario} build/compare/display/pairs/html_ms/changes/pair_count/html_chars={metrics}")

        for size in (50, 10000):
            page.set_viewport_size({"width": 1440, "height": 900})
            page.goto(f"{origin}/?store={size}" + ("#full" if os.environ.get("FULL") else ""))
            expect(find("#tab-Delivery")).to_be_visible(timeout=30000)
            standard = '[data-group="Delivery/Standard/Window"]'
            express = '[data-group="Delivery/Express/Window"]'
            start = find(standard+' [data-field="Start"] input')
            end = find(standard+' [data-field="End"] input')
            other = find(express+' [data-field="Start"] input')
            expect(start).to_have_value("10")
            start.fill("30")
            expect(find(standard+' [role="alert"]')).to_have_count(2)
            expect(find(express+' [role="alert"]')).to_have_count(0)
            expect(other).to_have_value("10")
            expect(find("#tab-Delivery")).to_contain_text("! 2")
            shot("range-invalid")
            click("#layout")
            expect(find("nav button").first).to_have_id("tab-Products")
            panel = find('[data-panel="Start"]')
            expect(panel.locator("input")).to_have_count(2)
            expect(panel.locator('[data-path="Delivery/Standard/Window/Start"]')).to_have_value("30")
            expect(panel.locator('[data-path="Delivery/Express/Window/Start"]')).to_have_value("10")
            expect(panel.locator('[role="alert"]')).to_have_count(1)
            expect(find('[data-panel="End"] [role="alert"]')).to_have_count(1)
            def columns():
                return panel.evaluate("""e => new Set(Array.from(e.querySelectorAll(':scope > div'),
                    child => Math.round(child.getBoundingClientRect().left))).size""")
            assert columns() == 2
            shot("store-layout")
            page.set_viewport_size({"width": 390, "height": 844})
            assert columns() == 1
            assert page.evaluate("document.documentElement.scrollWidth <= innerWidth")
            shot("store-mobile")
            page.set_viewport_size({"width": 1440, "height": 900})
            click("#review")
            expect(find("#save")).to_be_disabled()
            expect(find("#diff")).to_have_count(0)
            click("#lang")
            click("#tab-Delivery")
            expect(panel).to_contain_text("Standard")
            expect(panel).to_contain_text("Express")
            expect(panel.get_by_role("textbox", name="Standard · Delivery estimate · Minimum (days)")).to_have_value("30")
            click("#layout")
            expect(start).to_have_value("30")
            expect(find(standard)).to_contain_text("Minimum must be below maximum")
            end.fill("40")
            expect(find(standard+' [role="alert"]')).to_have_count(0)
            expect(other).to_have_value("10")
            click("#review")
            expect(find("#diff")).to_contain_text("Standard")
            expect(find("#diff")).not_to_contain_text("Express")
            click("#tab-Products")
            expect(find("tbody tr")).to_have_count(25)
            def column(token, field):
                return find(f'[data-row="{token}"] [data-field="{field}"] input')
            column(24, "Price").fill("1e-")
            click("#layout")
            expect(find("thead th").nth(1)).to_have_text("Total")
            expect(find('[data-row="24"] td').nth(1).locator('[data-field="Total"]')).to_have_count(1)
            expect(column(24, "Price")).to_have_value("1e-")
            expect(column(24, "Price")).to_have_attribute("aria-invalid", "true")
            click("#layout")
            print(f"PASS LAYOUT {size}: regroup, language, tabs, columns, raw input, responsive grid")
            click('[data-row="24"] .down')
            expect(find("#tab-Products")).to_contain_text("! 1")
            click("#review")
            expect(find("#save")).to_be_disabled()
            click("#locate")
            expect(column(24, "Price")).to_have_value("1e-")
            expect(column(24, "Price")).to_have_attribute("aria-invalid", "true")
            column(24, "Price").fill("7.5")
            expect(find('[data-row="24"] [data-field="Total"]')).to_have_text("7.75")
            if size == 10000:
                click("#last")
            expect(find("#range")).to_contain_text(f"{size - 24}–{size} / {size}")
            active = column(size - 1, "Price")
            active.scroll_into_view_if_needed()
            samples = active.evaluate("""async input => {
                const root = input.closest('section');
                const output = input.closest('tr').querySelector('[data-field=Total] output');
                const results = [];
                for (let i = 0; i < 35; i++) {
                    const revision = root.dataset.revision;
                    const value = 10 + i;
                    await new Promise(done => requestAnimationFrame(done));
                    const changed = new Promise((resolve, reject) => {
                        const timeout = setTimeout(() => reject(Error('No matching DOM update')), 4000);
                        const observer = new MutationObserver(() => {
                            if (root.dataset.revision === revision ||
                                Number(output.textContent) !== value + 0.25) return;
                            clearTimeout(timeout);
                            observer.disconnect();
                            resolve(performance.now());
                        });
                        observer.observe(root, {attributes:true, subtree:true, childList:true, characterData:true});
                    });
                    input.value = String(value);
                    const t = performance.now();
                    input.dispatchEvent(new Event('input', {bubbles:true}));
                    const dom = await changed;
                    await new Promise(done => requestAnimationFrame(done));
                    if (i >= 5) results.push([dom-t, performance.now()-t]);
                }
                return results;
            }""")
            for label, series in zip(("dom", "next_frame"), zip(*samples)):
                p95 = sorted(series)[ceil(len(series)*0.95)-1]
                print(f"STORE rows={size} visible=25 n={len(series)} {label}_ms median={median(series):.2f} p95={p95:.2f}")
            shot(f"store-{size}")
            first_review = action_ms("#review", "#diff", "44.25")
            expect(find("#diff")).to_contain_text("ID 25")
            expect(find("#diff")).to_contain_text("ID 26")
            expect(find("#diff")).to_contain_text("7.75")
            expect(find("#diff")).to_contain_text("Standard")
            assert find("#diff tr").count() < 20
            repeat_review("mixed", size, "44.25")
            first_save = action_ms("#save", "#status", "Saved")
            print(f"STORE rows={size} mixed_review_ms={first_review:.2f} mixed_save_ms={first_save:.2f}")
            click("#tab-Delivery")
            expect(start).to_have_value("30")
            expect(end).to_have_value("40")
            expect(other).to_have_value("10")
            click("#tab-Products")
            expect(column(size-1, "Price")).to_have_value("44")
            expect(find(".changed")).to_have_count(0)
            click("#first")
            click("#next")
            expect(column(25, "Price")).to_have_value("7.5")
            # Single-row changes, each committed against the previous successfully saved snapshot.
            if size == 10000:
                click("#last")
            timings = []
            for n in range(13):
                value = str(51 + n)
                column(size - 1, "Price").fill(value)
                expect(find(f'[data-row="{size-1}"] [data-field="Total"]')).to_have_text(value+".25")
                review = action_ms("#review", "#diff", value+".25")
                save = action_ms("#save", "#status", "Saved")
                click("#tab-Products")
                expect(column(size - 1, "Price")).to_have_value(value)
                if n >= 2:
                    timings.append((review, save))
            for label, series in zip(("review", "save"), zip(*timings)):
                print(f"STORE rows={size} n=11 {label}_ms median={median(series):.2f} max={max(series):.2f}")
            # Use the same final row and the same limits for a single field and a single adjacent move.
            column(size-1, "Price").fill("89")
            click("#review")
            repeat_review("single", size, "89.25")
            click("#reset")
            click("#tab-Products")
            click('[data-row="0"] .down')
            click("#review")
            expect(find("#diff")).to_contain_text("Products", timeout=20000)
            repeat_review("move", size, "Products")
            expect(find("#diff tbody tr")).to_have_count(2)
            expect(find("#diff tbody tr").first).to_contain_text("ID 2 ")
            expect(find("#diff tbody tr").first.locator("td")).to_have_text(
                [find("#diff tbody tr").first.locator("td").first.inner_text(), "2", "1"])
            expect(find("#diff tbody tr").last).to_contain_text("ID 1 ")
            click("#reset")
            click("#tab-Products")
            click('[data-row="0"] .remove')
            click("#add")
            find('tbody tr:last-child [data-field="Name"] input').fill("<b>Test</b>")
            click("#review")
            expect(find("#diff")).to_contain_text("SKU-00001")
            expect(find("#diff")).to_contain_text("<b>Test</b>")
            expect(find("#diff b")).to_have_count(0)
            click("#reset")
            assert not errors, errors
            print(f"PASS STORE {size}: nested errors / same names / page boundary / commit")
    except Exception:
        print(page.locator("body").inner_text()[:2000])
        shot("failure")
        raise
    finally:
        browser.close()
