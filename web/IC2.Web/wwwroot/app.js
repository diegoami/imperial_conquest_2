const saveKey = "ic2.web.proof.italy-500bc";

window.ic2 = {
    hasSave: () => localStorage.getItem(saveKey) !== null,
    readSave: () => localStorage.getItem(saveKey),
    writeSave: save => localStorage.setItem(saveKey, save),
    nextPaint: () => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve)))
};

document.addEventListener("keydown", event => {
    if (event.defaultPrevented || event.altKey ||
        event.target.closest("input, select, textarea, [contenteditable]"))
        return;
    const key = event.key.toLowerCase();
    let button;
    if ((event.ctrlKey || event.metaKey) && !event.shiftKey && key === "z")
        button = document.querySelector('[data-order="undo"]');
    else if (!event.ctrlKey && !event.metaKey && key === "enter" && !event.target.closest("button, a"))
        button = document.querySelector('[data-order="issue"]');
    else if (!event.ctrlKey && !event.metaKey && key === "e")
        button = document.querySelector("button.primary");
    else if (!event.ctrlKey && !event.metaKey && key === "escape")
        button = document.querySelector('[data-turn="skip"], [data-turn="close"]');
    else if (!event.ctrlKey && !event.metaKey && (key === "n" || key === "p"))
        button = document.querySelector(`[data-turn="${key === "n" ? "next" : "previous"}"]`);
    if (button && !button.disabled) {
        event.preventDefault();
        button.click();
    }
});
