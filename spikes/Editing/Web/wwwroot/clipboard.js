// Capture the browser's user-initiated paste event. Ordinary inline text
// continues through the input's native caret and selection handling.
document.addEventListener("paste", event => {
    const target = event.target.closest("tbody input[data-path]");
    const data = event.clipboardData?.getData("text/plain");
    const sink = document.getElementById("paste-grid");
    if (!sink || !target || !data || !/[\t\r\n]/.test(data)) return;
    event.preventDefault();
    sink.value = target.dataset.path + "\n" + data;
    sink.dispatchEvent(new Event("change", {bubbles: true}));
    sink.value = "";
});
