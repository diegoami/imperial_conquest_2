const saveKey = "ic2.web.proof.italy-500bc";

window.ic2 = {
    hasSave: () => localStorage.getItem(saveKey) !== null,
    readSave: () => localStorage.getItem(saveKey),
    writeSave: save => localStorage.setItem(saveKey, save)
};

document.addEventListener("keydown", event => {
    if (event.defaultPrevented || event.ctrlKey || event.metaKey || event.altKey ||
        event.target.closest("input, select, textarea, [contenteditable]"))
        return;
    const endTurn = document.querySelector("button.primary");
    if (event.key.toLowerCase() === "e" && endTurn && !endTurn.disabled) {
        event.preventDefault();
        endTurn.click();
    }
});
