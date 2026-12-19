"""Compare the same first-row price edit with and without linked views."""
from math import ceil
from statistics import median

# Stop the clock only after the edited row and all linked consumers agree.
MEASURE = """async (input, [count, linked]) => {
    const root = input.closest('section');
    const results = [];
    const frame = () => new Promise(resolve => requestAnimationFrame(resolve));
    for (let i = 0; i < 35; ++i) {
        const value = 1 + i % 4;
        await frame();
        const revision = root.dataset.revision;
        const done = new Promise((resolve, reject) => {
            const timer = setTimeout(() => reject(Error('Stale price, detail or sum')), 4000);
            const observer = new MutationObserver(() => {
                if (revision === root.dataset.revision) return;
                const row = root.querySelector('[data-row="0"]');
                if (!row || Number(row.querySelector('[data-field="Total"] output').textContent) !== value + .25) return;
                if (linked && (Number(root.querySelector('#detail input').value) !== value ||
                    Number(root.querySelector('#matches').textContent) !== count ||
                    Number(root.querySelector('#sum').textContent) !== count * 5.25 + value - 5)) return;
                clearTimeout(timer);
                observer.disconnect();
                resolve(performance.now());
            });
            observer.observe(root, {subtree:true, attributes:true, childList:true, characterData:true});
        });
        if (!input.isConnected) throw Error('Edited row replaced');
        input.value = String(value);
        const t = performance.now();
        input.dispatchEvent(new Event('input', {bubbles:true}));
        const dom = await done;
        await frame();
        if (i >= 5) results.push([dom-t, performance.now()-t]);
    }
    return results;
}"""


def measure(page, origin):
    modes = ["table", "linked", "stepper", "grouped"]
    for count in [50, 10000]:
        for run, sequence in enumerate((modes, reversed(modes)), 1):
            for mode in sequence:
                page.goto(f"{origin}/?store={count}")
                page.locator("#tab-Products").click(timeout=30000)
                if mode != "table":
                    page.locator("#views").click()
                    page.locator("#detail input").wait_for()
                if mode == "stepper":
                    page.locator("#widget").click()
                    page.locator("#detail .price-stepper").wait_for()
                if mode == "grouped":
                    page.locator("#name-query").fill("SKU-")
                    page.locator("#sort").select_option("name")
                    page.locator("#group").click()
                    page.locator(".group-row").first.wait_for()
                field = page.locator('[data-row="0"] [data-field="Price"] input')
                field.scroll_into_view_if_needed()
                samples = field.evaluate(MEASURE, [count, mode != "table"])
                assert len(samples) == 30
                for label, values in zip(("dom", "frame"), zip(*samples)):
                    p95 = sorted(values)[ceil(.95 * len(values)) - 1]
                    print(f"LINK rows={count} run={run} mode={mode} n=30 {label} "
                          f"median_ms={median(values):.2f} p95_ms={p95:.2f}", flush=True)
