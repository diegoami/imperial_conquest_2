(() => {
    const legacyKey = "ic2.web.proof.italy-500bc";
    const key = (campaign, slot) => `ic2.web.v1.${campaign}.${slot}`;
    const schemeKey = "ic2.web.scheme";
    const android = window.ic2Android;
    const pending = new Map();
    let requestId = 0;
    let foreground = true;
    let hiddenAt = null;
    let hiddenTime = 0;

    function setForeground(visible) {
        foreground = visible;
        const now = performance.now();
        if (!visible && hiddenAt === null) {
            hiddenAt = now;
            window.ic2Sound?.stop();
        } else if (visible && hiddenAt !== null) {
            hiddenTime += now - hiddenAt;
            hiddenAt = null;
        }
    }

    function nativeRequest(action, data) {
        return new Promise((resolve, reject) => {
            const id = ++requestId;
            pending.set(id, { resolve, reject });
            try {
                android.postMessage(JSON.stringify({ id, action, ...data }));
            } catch (error) {
                pending.delete(id);
                reject(error);
            }
        });
    }

    if (android) {
        android.onmessage = event => {
            const { id, value, error } = JSON.parse(event.data);
            const request = pending.get(id);
            pending.delete(id);
            if (error) request?.reject(new Error(error));
            else request?.resolve(value);
        };
        document.addEventListener("visibilitychange", () => setForeground(!document.hidden));
    }

    // The scheme follows prefers-color-scheme until an explicit choice is stored (#2041).
    function applyScheme() {
        const stored = localStorage.getItem(schemeKey);
        document.documentElement.dataset.scheme = stored ??
            (matchMedia("(prefers-color-scheme: light)").matches ? "parchment" : "dark");
        window.ic2Map?.retheme?.();
    }
    matchMedia("(prefers-color-scheme: light)").addEventListener("change", () => {
        if (!localStorage.getItem(schemeKey))
            applyScheme();
    });
    applyScheme();

    function read(campaign, slot) {
        try {
            if (slot === -1 && campaign === "italy-500bc") {
                const text = localStorage.getItem(legacyKey);
                const state = JSON.parse(text)?.save?.state;
                if (!state)
                    return null;
                const seat = state.nations.find(nation => nation.control === "human") ??
                    state.nations.find(nation => nation.id === state.turnOrder[state.activeSeatIndex]);
                return { summary: { campaign, slot, name: "Earlier save", nation: seat?.name ?? "",
                    turn: state.calendar.turnIndex, year: state.calendar.yearBc }, text, preferences: null, savedAt: 0 };
            }
            const entry = JSON.parse(localStorage.getItem(key(campaign, slot)));
            return entry?.summary?.campaign === campaign && entry.summary.slot === slot && typeof entry.text === "string"
                ? entry : null;
        } catch {
            return null;
        }
    }

    function savesFor(campaign) {
        const slots = [0, 1, 2, 3].map(slot => read(campaign, slot)).filter(Boolean);
        if (!slots.length) {
            const legacy = read(campaign, -1);
            if (legacy)
                return [legacy];
        }
        return slots.sort((a, b) => b.savedAt - a.savedAt || b.summary.slot - a.summary.slot);
    }

    async function nativeSaves(campaigns) {
        const entries = await nativeRequest("list", { campaigns });
        const stored = new Set(entries.map(({ summary }) => key(summary.campaign, summary.slot)));
        // Keep saves from the initial WebView proof available on in-place test upgrades.
        for (const entry of campaigns.flatMap(savesFor)) {
            if (!stored.has(key(entry.summary.campaign, entry.summary.slot)))
                entries.push(entry);
        }
        return entries.sort((a, b) => b.savedAt - a.savedAt || b.summary.slot - a.summary.slot);
    }

    function androidBack() {
        const actions = [
            '.save-menu [data-save="close"]',
            '[data-battle="cancel-modal"]',
            '.battle-overlay [data-save="open"]',
            '[data-android-action="leave-demo"]',
            '[data-turn="close"]',
            '[data-order="cancel-landing"]',
            '.dock-open [data-dock="close"]',
            '.topbar [data-save="open"]'
        ];
        if (document.querySelector(".battle-overlay, .turn-progress") &&
            !document.querySelector(".save-menu, .battle-overlay [data-save='open']:enabled, [data-battle='cancel-modal']"))
            return true;
        for (const selector of actions) {
            const button = document.querySelector(selector);
            if (button && !button.disabled && !button.closest("[inert]") && button.getClientRects().length) {
                button.click();
                return true;
            }
        }
        return false;
    }

    function battleFrame() {
        return new Promise(resolve => {
            const next = now => {
                if (android && (!foreground || document.hidden))
                    requestAnimationFrame(next);
                else
                    resolve(now - hiddenTime);
            };
            requestAnimationFrame(next);
        });
    }

    window.ic2 = {
        isAndroid: () => !!android,
        androidBack,
        setForeground,
        mapDelay: {
            read() {
                const delay = Number(localStorage.getItem("ic2.web.android-map-delay") ?? 65);
                return Number.isInteger(delay) ? delay : 65;
            },
            put: delay => localStorage.setItem("ic2.web.android-map-delay", delay)
        },
        demoNation: () => new URLSearchParams(location.search).get("demo"),
        demoInformation: () => new URLSearchParams(location.search).get("information"),
        showBattles: () => new URLSearchParams(location.search).get("show-battles") === "on",
        demoPace() {
            try {
                const pace = JSON.parse(localStorage.getItem("ic2.web.demo-pace"));
                if (Array.isArray(pace) && pace.length === 2 && pace.every(n => Number.isInteger(n) && n >= 0 && n <= 30000))
                    return pace;
            } catch { /* Storage may be disabled. */ }
            return [0, 0];
        },
        saveDemoPace(delay, battlePercent) {
            try {
                localStorage.setItem("ic2.web.demo-pace", JSON.stringify([delay, battlePercent]));
            } catch { /* Keep the current choices in memory. */ }
        },
        setShowBattles(show) {
            const url = new URL(location.href);
            if (show) url.searchParams.set("show-battles", "on");
            else url.searchParams.delete("show-battles");
            history.replaceState(history.state, "", url);
        },
        demoRules: () => {
            const params = new URLSearchParams(location.search);
            const mode = params.get("computer-battles");
            const repeat = params.get("repeat-turn");
            return [mode === "formula" || mode === "map" || mode === "showcase" ? mode : "recorded",
                repeat === "on" || repeat === "off" ? repeat : "recorded"];
        },
        openDemo(nation, playerReports, mode, repeat, resetInformation) {
            const url = new URL(location.href);
            url.searchParams.delete("play");
            if (resetInformation) url.searchParams.delete("information");
            if (playerReports === true) url.searchParams.set("information", "player");
            if (playerReports === false) url.searchParams.set("information", "full");
            if (mode === "recorded") {
                url.searchParams.delete("computer-battles");
                url.searchParams.delete("repeat-turn");
            }
            else if (mode) url.searchParams.set("computer-battles", mode);
            if (repeat) url.searchParams.set("repeat-turn", repeat);
            url.searchParams.set("demo", nation);
            location.assign(url.href);
        },
        autoStartDemo: () => new URLSearchParams(location.search).get("play") !== "1",
        nextPaint: () => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve))),
        battleMode: {
            read: () => localStorage.getItem("ic2.web.human-battles") ?? "Tactical",
            put: value => localStorage.setItem("ic2.web.human-battles", value)
        },
        battlePauses: {
            read() {
                try {
                    return JSON.parse(localStorage.getItem("ic2.web.battle-pauses")) ?? { shot: 0.1, attack: 0.2 };
                } catch {
                    return { shot: 0.1, attack: 0.2 };
                }
            },
            put: value => localStorage.setItem("ic2.web.battle-pauses", JSON.stringify(value)),
            reducedMotion: () => matchMedia("(prefers-reduced-motion: reduce)").matches,
            frame: battleFrame
        },
        scheme: {
            read: () => localStorage.getItem(schemeKey) ?? "",
            put(value) {
                if (value)
                    localStorage.setItem(schemeKey, value);
                else
                    localStorage.removeItem(schemeKey);
                applyScheme();
            }
        },
        revealReportEntry() {
            const dock = document.getElementById("campaign-dock");
            const entry = dock?.querySelector('[data-report-entry][aria-current="true"]');
            if (!entry) return;
            const group = entry.closest("details");
            if (group) group.open = true;
            const top = dock.getBoundingClientRect().top + dock.clientTop;
            const bounds = entry.getBoundingClientRect();
            const bottom = top + dock.clientHeight;
            if (bounds.top < top || bounds.height > dock.clientHeight)
                dock.scrollTop += bounds.top - top;
            else if (bounds.bottom > bottom)
                dock.scrollTop += bounds.bottom - bottom;
        },
        saves: {
            read: android
                ? (campaign, slot) => slot < 0 ? read(campaign, slot)
                    : nativeRequest("read", { campaign, slot }).then(entry => entry ?? read(campaign, slot))
                : read,
            list: android
                ? campaign => nativeSaves([campaign]).then(entries => entries.map(entry => entry.summary))
                : campaign => savesFor(campaign).map(entry => entry.summary),
            latest: android
                ? (campaigns, slot) => nativeSaves(campaigns)
                    .then(entries => entries.find(entry => slot === undefined || entry.summary.slot === slot)?.summary ?? null)
                : campaigns => campaigns.flatMap(savesFor)
                    .sort((a, b) => b.savedAt - a.savedAt)[0]?.summary ?? null,
            put(entry) {
                if (android)
                    return nativeRequest("put", { entry });
                localStorage.setItem(key(entry.summary.campaign, entry.summary.slot),
                    JSON.stringify({ ...entry, savedAt: Date.now() }));
            },
            download(name, text) {
                if (android)
                    return nativeRequest("export", { name, text });
                const url = URL.createObjectURL(new Blob([text], { type: "application/json;charset=utf-8" }));
                const link = document.createElement("a");
                link.href = url;
                link.download = name;
                link.click();
                setTimeout(() => URL.revokeObjectURL(url), 1000);
                return true;
            }
        }
    };
})();

let focusedMenu;
new MutationObserver(() => {
    const menu = document.querySelector(".save-menu");
    if (menu === focusedMenu)
        return;
    const wasOpen = focusedMenu !== undefined && focusedMenu !== null;
    focusedMenu = menu;
    if (menu)
        menu.querySelector('[data-save="close"]').focus();
    else if (wasOpen) {
        const opener = document.querySelector('.battle-overlay [data-save="open"]') ??
            document.querySelector('[data-save="open"]');
        opener?.focus();
    }
}).observe(document.querySelector("#app"), { childList: true, subtree: true });

function containTab(event, dialog) {
    const controls = [...dialog.querySelectorAll("button, input, select, textarea, a[href], summary, [tabindex]")]
        .filter(control => !control.disabled && control.tabIndex >= 0 && !control.closest("[inert]") && control.getClientRects().length);
    const first = controls[0];
    const last = controls.at(-1);
    if (!first)
        return;
    const active = document.activeElement;
    if (!dialog.contains(active) || (event.shiftKey ? active === first || active === dialog : active === last)) {
        event.preventDefault();
        (event.shiftKey ? last : first).focus();
    }
}

document.addEventListener("keydown", event => {
    const key = event.key.toLowerCase();
    if (focusedMenu) {
        if (key === "escape") {
            event.preventDefault();
            focusedMenu.querySelector('[data-save="close"]').click();
        } else if (key === "tab") {
            containTab(event, focusedMenu);
        }
        return;
    }
    const battle = document.querySelector(".battle-overlay");
    if (battle) {
        if (key === "tab")
            containTab(event, battle.querySelector(".tactical-dialog") ?? battle);
        else if (event.target.closest(".tactical-cell") && (key.startsWith("arrow") || key === "home" || key === "end"))
            event.preventDefault();
        return;
    }
    if (event.defaultPrevented || event.altKey ||
        (key !== "escape" && event.target.closest("input, select, textarea, [contenteditable]")))
        return;
    const support = event.target.closest(".support-order[open]");
    if (key === "escape" && !event.ctrlKey && !event.metaKey && support) {
        event.preventDefault();
        support.open = false;
        support.querySelector("summary")?.focus();
        return;
    }
    let button;
    if ((event.ctrlKey || event.metaKey) && !event.shiftKey && key === "z")
        button = document.querySelector('[data-order="undo"]');
    else if (!event.ctrlKey && !event.metaKey && key === "enter" &&
        !event.target.closest("button, a, summary, .keyboard-map-cursor"))
        button = document.querySelector('[data-order="issue"]');
    else if (!event.ctrlKey && !event.metaKey && key === "e")
        button = document.querySelector(".topbar button.primary");
    else if (!event.ctrlKey && !event.metaKey && key === " " && !event.target.closest("button, a, summary"))
        button = document.querySelector('[data-order="idle"]');
    else if (!event.ctrlKey && !event.metaKey && key === "escape")
        button = document.querySelector('[data-turn="skip"], [data-turn="close"]') ??
            document.querySelector('[data-order="cancel-landing"]') ??
            document.querySelector('.dock-open [data-dock="close"]');
    else if (!event.ctrlKey && !event.metaKey && (key === "n" || key === "p"))
        button = document.querySelector(`[data-turn="${key === "n" ? "next" : "previous"}"]`);
    if (button && !button.disabled) {
        event.preventDefault();
        button.click();
    }
});
