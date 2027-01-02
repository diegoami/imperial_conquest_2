import assert from "node:assert/strict";
import { mkdirSync, readFileSync } from "node:fs";
import { createRequire } from "node:module";
import { resolve } from "node:path";
import { checkBattleMap, openTownOrder } from "./check-web-map.mjs";
import { selectTacticalTarget, threatenedRome } from "./check-web-tactical-fixture.mjs";

const [url, modulesRoot, screenshots] = process.argv.slice(2);
if (!url || !modulesRoot || !screenshots)
    throw new Error("Usage: node scripts/check-web-access.mjs <url> <playwright-root> <screenshots-dir>");

const require = createRequire(resolve(modulesRoot, "package.json"));
const { chromium } = require("playwright");
const axe = require("axe-core");
const browser = await chromium.launch({ channel: process.env.IC2_BROWSER_CHANNEL });
mkdirSync(screenshots, { recursive: true });

const button = (page, name) => page.getByRole("button", { name, exact: true });
const map = page => page.locator(".map-viewport");
const camera = page => map(page).evaluate(canvas => window.ic2Map.readCamera(canvas));
// The campaign list opens on the desktop's own Classical Faithful world (#2174); these checks play Italy, 500 BC.
const italy = page => page.locator(".campaign-card").filter({ has: page.getByText("Italy, 500 BC", { exact: true }) });

async function start(page) {
    await page.goto(url);
    const download = page.getByRole("link", { name: "Download desktop game" });
    await download.waitFor({ timeout: 60000 });
    assert.equal(await download.getAttribute("href"), "https://github.com/diegoami/open-imperial-conquest/releases");
    const bounds = await download.boundingBox();
    const viewport = page.viewportSize();
    assert.ok(bounds && bounds.height >= 44 && bounds.x >= 0 && bounds.y >= 0 &&
        bounds.x + bounds.width <= viewport.width && bounds.y + bounds.height <= viewport.height,
        "the desktop download link fits in the initial campaign view");
    await italy(page).click({ timeout: 60000 });
    await button(page, "Begin").click({ timeout: 60000 });
    await page.getByText("L3 Local", { exact: true }).waitFor();
    await page.getByRole("heading", { name: "Realm", exact: true }).waitFor();
    await checkCampaignLinks(page);
}

async function checkCampaignLinks(page) {
    const links = page.getByRole("navigation", { name: "Campaign links" });
    const viewport = page.viewportSize();
    const destinations = [
        ["GitHub Pages", "https://diegoami.github.io/open-imperial-conquest/"],
        ["Download desktop game", "https://github.com/diegoami/open-imperial-conquest/releases"]
    ];
    for (const [name, url] of destinations) {
        const link = links.getByRole("link", { name });
        assert.equal(await link.getAttribute("href"), url);
        assert.equal(await link.getAttribute("target"), "_blank");
        const bounds = await link.boundingBox();
        assert.ok(bounds && bounds.height >= 44 && bounds.x >= 0 && bounds.y >= 0 &&
            bounds.x + bounds.width <= viewport.width && bounds.y + bounds.height <= viewport.height,
            `${name} remains visible during play at ${viewport.width}px`);
    }

    await links.getByRole("button", { name: "Settings", exact: true }).click();
    const settings = page.getByRole("dialog", { name: "Settings" });
    const mode = settings.getByLabel("Human field battles");
    const original = await mode.inputValue();
    for (const choice of ["Instant", "Tactical", original]) {
        await mode.selectOption(choice);
        await page.waitForFunction(value => window.ic2.battleMode.read() === value, choice);
    }
    assert.ok(!await settings.getByRole("button", { name: "Save slot 1" }).isVisible());
    await settings.getByRole("button", { name: "Close settings" }).click();
    await settings.waitFor({ state: "hidden" });
}

async function noHorizontalScroll(page) {
    assert.ok(await page.evaluate(() =>
        document.documentElement.scrollWidth <= document.documentElement.clientWidth), "no page overflow");
    const end = await page.getByRole("button", { name: /End turn/ }).boundingBox();
    const header = await page.locator(".topbar").boundingBox();
    assert.ok(end && end.x + end.width <= header.x + header.width + .5 &&
        end.y + end.height <= header.y + header.height + .5,
        `End turn stays visible in the header at ${JSON.stringify(page.viewportSize())}: ${JSON.stringify({ end, header })}`);
}

function contrast(first, second) {
    const luminance = colour => [1, 3, 5].map(at => parseInt(colour.slice(at, at + 2), 16) / 255)
        .map(value => value <= .04045 ? value / 12.92 : ((value + .055) / 1.055) ** 2.4)
        .reduce((sum, value, index) => sum + value * [.2126, .7152, .0722][index], 0);
    const [low, high] = [luminance(first), luminance(second)].sort((a, b) => a - b);
    return (high + .05) / (low + .05);
}

async function scan(page, state) {
    await page.evaluate(axe.source);
    const violations = await page.evaluate(async () => {
        const results = await window.axe.run();
        return results.violations.filter(item => item.impact === "serious" || item.impact === "critical")
            .map(item => [item.id, item.nodes.map(node => node.target)]);
    });
    assert.deepEqual(violations, [], `no serious or critical accessibility violations in ${state}`);
}

async function gesture(cdp, startPoints, endPoints) {
    await cdp.send("Input.dispatchTouchEvent", { type: "touchStart", touchPoints: startPoints });
    await cdp.send("Input.dispatchTouchEvent", { type: "touchMove", touchPoints: endPoints });
    await cdp.send("Input.dispatchTouchEvent", { type: "touchEnd", touchPoints: [] });
}

try {
    await checkSchemes();
    await checkClassicalHeader();
    for (const [width, height] of [[1280, 720], [1024, 640], [768, 1024]]) {
        const page = await browser.newPage({ viewport: { width, height }, hasTouch: width === 768 });
        await start(page);
        await noHorizontalScroll(page);
        const stage = await page.locator(".stage").boundingBox();
        const dock = await page.locator("#campaign-dock").boundingBox();
        if (width === 1280)
            assert.equal((await map(page).boundingBox()).width, width - 340);
        else if (width === 1024)
            assert.ok(dock.x > width / 2 && Math.abs(dock.height - stage.height) <= 1, "dock slides over from the right");
        else
            assert.ok(dock.width === width && dock.y > height / 2, "dock becomes a bottom sheet");
        await page.screenshot({ path: resolve(screenshots, `${width}x${height}.png`) });

        if (width === 1280) {
            await scan(page, "Realm");
            await map(page).focus();
            await page.keyboard.press("ArrowRight");
            assert.ok(await map(page).evaluate(canvas => canvas.classList.contains("keyboard-map-cursor")));
            await page.keyboard.press("Enter");
            await page.locator("#order-cost").waitFor();
            await page.keyboard.press("Enter");
            await page.waitForFunction(() => document.querySelector("#moves-left").textContent === "7");
            await page.keyboard.press("Control+z");
            await page.waitForFunction(() => document.querySelector("#moves-left").textContent === "8");
            await button(page, "Menu").click();
            const menu = page.getByRole("dialog", { name: "Save and load" });
            await menu.waitFor();
            assert.ok(await menu.evaluate(element => element.contains(document.activeElement)));
            await scan(page, "save menu");
            await page.keyboard.press("Escape");
            await menu.waitFor({ state: "hidden" });
            await page.keyboard.press("e");
            await page.locator("#report-count").waitFor();
            await scan(page, "turn report");
        } else {
            if (width === 768)
                await button(page, "Close dock").tap();
            else
                await page.keyboard.press("Escape");
            await page.locator("#campaign-dock").waitFor({ state: "hidden" });
            assert.equal(await button(page, "Dock").getAttribute("aria-expanded"), "false");
        }

        if (width === 768) {
            const original = await camera(page);
            await button(page, "Fit map").tap();
            await page.getByText("L1 Whole", { exact: true }).waitFor();
            await button(page, "Zoom in").tap();
            await page.getByText("L2 Region", { exact: true }).waitFor();
            await button(page, "Zoom out").tap();
            await page.getByText("L1 Whole", { exact: true }).waitFor();
            await button(page, "Previous view").tap();
            await button(page, "Previous view").tap();
            await button(page, "Previous view").tap();
            assert.deepEqual(await camera(page), original);
            await button(page, "Next idle army").tap();
            await page.getByRole("heading", { name: "Army · Rome" }).waitFor();
            assert.equal((await camera(page)).x, 100.5);
            await button(page, "Go to capital").tap();
            assert.deepEqual(await camera(page), original);
            await button(page, "Centre selection").tap();
            assert.equal((await camera(page)).x, 100.5);
            await button(page, "Previous view").tap();
            assert.deepEqual(await camera(page), original);
            await button(page, "Close dock").tap();
            await page.locator("#campaign-dock").waitFor({ state: "hidden" });
            const cdp = await page.context().newCDPSession(page);
            await gesture(cdp,
                [{ x: 285, y: 240, id: 1 }, { x: 445, y: 240, id: 2 }],
                [{ x: 248, y: 240, id: 1 }, { x: 482, y: 240, id: 2 }]);
            const zoomed = await camera(page);
            assert.ok(zoomed.scale > original.scale, "two fingers pinch to zoom");
            await gesture(cdp,
                [{ x: 285, y: 240, id: 1 }, { x: 445, y: 240, id: 2 }],
                [{ x: 325, y: 270, id: 1 }, { x: 485, y: 270, id: 2 }]);
            const panned = await camera(page);
            assert.ok(panned.x < zoomed.x && panned.y < zoomed.y && Math.abs(panned.scale - zoomed.scale) < .01,
                `two fingers drag to pan: ${JSON.stringify({ zoomed, panned })}`);
            await button(page, "Previous view").tap();
            await button(page, "Previous view").tap();
            assert.deepEqual(await camera(page), original);
            const box = await map(page).boundingBox();
            const target = { x: box.x + box.width / 2 + 2 * original.scale, y: box.y + box.height / 2 };
            await page.touchscreen.tap(target.x, target.y);
            await page.locator("#order-cost").waitFor();
            await page.touchscreen.tap(target.x, target.y);
            await page.waitForFunction(() => document.querySelector("#moves-left")?.textContent === "7");
            await button(page, "Undo").tap();
            await page.waitForFunction(() => document.querySelector("#moves-left")?.textContent === "8");
            await page.getByRole("button", { name: /End turn/ }).tap();
            await page.locator("#report-count").waitFor();
            for (const action of ["Next event", "Previous event"]) {
                await button(page, action).tap();
                await page.waitForFunction(original => {
                    const camera = window.ic2Map.readCamera(document.querySelector(".map-viewport"));
                    return camera.x !== original.x || camera.y !== original.y;
                }, original);
                await button(page, "Previous view").tap();
                assert.deepEqual(await camera(page), original);
            }
            const tinyTargets = await page.locator(".topbar button:visible, .command-tools button:visible")
                .evaluateAll(buttons => buttons.filter(element => element.getBoundingClientRect().height < 44 ||
                    element.getBoundingClientRect().width < 44).map(element => element.textContent.trim()));
            assert.deepEqual(tinyTargets, [], "touch controls are at least 44 × 44 px");
        }
        await page.close();
    }

    const phone = await browser.newPage({ viewport: { width: 360, height: 780 }, hasTouch: true, isMobile: true });
    await start(phone);
    await noHorizontalScroll(phone);
    const clipped = await phone.locator(".command-tools button").evaluateAll(buttons =>
        buttons.filter(element => {
            const bounds = element.getBoundingClientRect();
            return bounds.left < 0 || bounds.right > innerWidth || bounds.width < 44 || bounds.height < 44;
        }).map(element => element.getAttribute("aria-label")));
    assert.deepEqual(clipped, [], "all command-strip actions fit at phone width");
    const rival = phone.getByRole("button", { name: /^Etruscans ·/ });
    await rival.tap();
    const capital = button(phone, "Show capital of Etruscans");
    const capitalTarget = await capital.boundingBox();
    assert.ok(capitalTarget.height >= 44);
    const beforeCapital = await camera(phone);
    await capital.tap();
    await phone.waitForFunction(view => window.ic2Map.readCamera(document.querySelector(".map-viewport")).x !== view.x, beforeCapital);
    await scan(phone, "phone nation status");
    await button(phone, "Previous view").tap();
    assert.deepEqual(await camera(phone), beforeCapital);
    await rival.tap();
    await checkTaxation(phone);
    await checkTouchRecruitmentQueue(phone);
    await button(phone, "Menu").tap();
    const dialog = phone.getByRole("dialog", { name: "Save and load" });
    await dialog.getByRole("button", { name: "Save slot 2" }).tap();
    await dialog.getByText("Saved in this browser.", { exact: true }).waitFor();
    const download = phone.waitForEvent("download");
    await dialog.getByRole("button", { name: "Export save" }).tap();
    assert.match((await download).suggestedFilename(), /\.json$/);
    await phone.reload();
    await phone.getByRole("button", { name: /^Continue/ }).tap();
    await phone.getByRole("heading", { name: "Realm", exact: true }).waitFor();
    await button(phone, "Orders").tap();
    await phone.getByText("Split army", { exact: true }).tap();
    const unit = phone.getByRole("group", { name: "Units for the new army" }).locator("label").first();
    assert.ok((await unit.boundingBox()).height >= 44);
    await unit.tap();
    assert.ok(await unit.getByRole("checkbox").isChecked());
    const increase = button(phone, "Increase Supplies (tons)");
    const target = await increase.boundingBox();
    assert.ok(target.width >= 44 && target.height >= 44);
    await increase.tap();
    await phone.waitForFunction(() => document.querySelector('[type="range"][aria-label="Supplies (tons)"]').value === "1");
    await scan(phone, "phone army split");
    await button(phone, "Reset allocation").tap();
    assert.ok(await button(phone, "Confirm split").isDisabled());
    await phone.getByText("Split army", { exact: true }).tap();
    await phone.getByText("Manage units", { exact: true }).tap();
    const roster = phone.getByRole("group", { name: "Units to edit" }).locator("label");
    const originalCount = await roster.count();
    await roster.filter({ hasText: "1st Spearmen" }).tap();
    await button(phone, "Split unit").tap();
    await button(phone, "Increase Troops in new unit").tap();
    await button(phone, "Stage split").tap();
    await roster.nth(originalCount).waitFor();
    await scan(phone, "phone unit editor");
    await button(phone, "Discard unit changes").tap();
    await roster.nth(originalCount).waitFor({ state: "detached" });
    await phone.getByText("Manage units", { exact: true }).tap();
    const disband = phone.getByText("Disband army", { exact: true });
    await disband.tap();
    const confirm = button(phone, "Confirm disband");
    await confirm.waitFor();
    assert.ok((await confirm.boundingBox()).height >= 44);
    await scan(phone, "phone disband confirmation");
    await button(phone, "Cancel").tap();
    await confirm.waitFor({ state: "hidden" });
    await phone.close();
    await checkTouchEmbark();
    await checkBattleAccess();
    console.log("Responsive screenshots, keyboard, touch gestures, phone saves and axe checks passed.");
} finally {
    await browser.close();
}

async function checkBattleAccess() {
    let phoneSave;
    for (const [width, height] of [[1280, 720], [1024, 640], [768, 1024]]) {
        const page = await browser.newPage({ viewport: { width: 1440, height: 900 }, hasTouch: width === 768,
            reducedMotion: "reduce" });
        try {
            await start(page);
            await page.waitForFunction(() => window.ic2.saves.read("italy-500bc", 0)?.summary.turn === 0);
            const opening = await page.evaluate(() => window.ic2.saves.read("italy-500bc", 0).text);
            await button(page, "Menu").click();
            await page.getByLabel("Import save file").setInputFiles({
                name: "battle-access.json", mimeType: "application/json",
                buffer: Buffer.from(JSON.stringify(threatenedRome(opening)))
            });
            await page.getByText("Saved game imported.", { exact: true }).waitFor();
            await selectTacticalTarget(page);
            await button(page, "Attack Etruscans").click();
            const battle = page.getByRole("dialog", { name: "Tactical battle" });
            const grid = battle.getByRole("grid", { name: "Battlefield" });
            await grid.waitFor();
            await page.setViewportSize({ width, height });
            await page.evaluate(() => new Promise(resolve => requestAnimationFrame(resolve)));
            const battleCamera = await camera(page);
            assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth));
            const friendly = grid.getByRole("button", { name: /Friendly:/ }).first();
            const box = await friendly.boundingBox();
            assert.ok(box.width >= 44 && box.height >= 44);
            assert.ok((await button(page, "End half-round").boundingBox()).height >= 44);
            assert.equal(await grid.locator('button[tabindex="0"]').count(), 1);
            await scan(page, `battlefield ${width} × ${height}`);
            await checkBattleMap(page, battleCamera);

            if (width === 768) {
                await friendly.tap();
                await grid.getByRole("button", { name: "Column 2, row 3, empty", exact: true }).tap();
            } else {
                await friendly.focus();
                await page.keyboard.press("Enter");
                await page.keyboard.press("ArrowRight");
                await page.keyboard.press("ArrowDown");
                await page.keyboard.press("ArrowDown");
                const focused = grid.getByRole("button", { name: "Column 2, row 3, empty", exact: true });
                assert.equal(await focused.evaluate(element => element === document.activeElement), true);
                assert.equal(await focused.evaluate(element => element.matches(":focus-visible")), true);
                await page.keyboard.press("Enter");
            }
            await battle.getByText(/placed at \(1,2\)/).waitFor();
            await grid.getByRole("button", { name: /^Column 2, row 3, Friendly: .*selected$/ }).waitFor();
            await page.screenshot({ path: resolve(screenshots, `battle-access-${width}x${height}.png`) });

            if (width === 1280) {
                await button(page, "Save and load").click();
                const menu = page.getByRole("dialog", { name: "Save and load" });
                await menu.getByRole("button", { name: "Save slot 1", exact: true }).click();
                await menu.getByText("Saved in this browser.", { exact: true }).waitFor();
                phoneSave = await page.evaluate(() => window.ic2.saves.read("italy-500bc", 1));
                await menu.getByRole("button", { name: "Close menu", exact: true }).click();
            }

            const surrender = button(page, "Surrender");
            await surrender.click();
            const confirmation = battle.getByRole("alertdialog", { name: "Surrender the battle?" });
            const cancel = confirmation.getByRole("button", { name: "Keep fighting", exact: true });
            const confirm = confirmation.getByRole("button", { name: "Confirm surrender", exact: true });
            await confirmation.waitFor();
            await page.waitForFunction(() => document.activeElement?.textContent?.trim() === "Keep fighting");
            await page.keyboard.press("Shift+Tab");
            assert.ok(await confirm.evaluate(element => element === document.activeElement));
            await page.keyboard.press("Tab");
            assert.ok(await cancel.evaluate(element => element === document.activeElement));
            await scan(page, `surrender confirmation ${width} × ${height}`);
            await page.keyboard.press("Escape");
            await confirmation.waitFor({ state: "hidden" });
            await page.waitForFunction(() => document.activeElement?.textContent?.trim() === "Surrender");
            await surrender.click();
            await confirm.click();
            await battle.getByRole("heading", { name: "Battle ended", exact: true }).waitFor();
            await scan(page, `battle result ${width} × ${height}`);
            await battle.getByRole("button", { name: "Continue", exact: true }).click();
            await battle.waitFor({ state: "hidden" });
            await page.waitForFunction(() => document.activeElement?.matches(".map-viewport"));
            assert.deepEqual(await camera(page), battleCamera);
        } finally {
            await page.close();
        }
    }

    assert.ok(phoneSave);
    const phone = await browser.newPage({ viewport: { width: 390, height: 844 }, hasTouch: true, isMobile: true,
        reducedMotion: "reduce" });
    try {
        await phone.addInitScript(saved => localStorage.setItem("ic2.web.v1.italy-500bc.1", JSON.stringify(saved)), phoneSave);
        await phone.goto(url);
        await phone.getByRole("button", { name: /^Continue · Rome · Turn 0 / }).tap();
        const battle = phone.getByRole("dialog", { name: "Tactical battle" });
        await battle.getByRole("grid", { name: "Battlefield" }).waitFor();
        assert.ok(await phone.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth));
        await button(phone, "Save and load").tap();
        const menu = phone.getByRole("dialog", { name: "Save and load" });
        await menu.getByRole("button", { name: "Save slot 2", exact: true }).tap();
        await menu.getByText("Saved in this browser.", { exact: true }).waitFor();
        const saved = await phone.evaluate(() => window.ic2.saves.read("italy-500bc", 2).text);
        const download = phone.waitForEvent("download");
        await menu.getByRole("button", { name: "Export save", exact: true }).tap();
        assert.equal(readFileSync(await (await download).path(), "utf8"), saved);
        await scan(phone, "phone battle save menu");
        await phone.screenshot({ path: resolve(screenshots, "battle-access-phone-save.png") });
    } finally {
        await phone.close();
    }
    console.log("Battle keyboard, touch, modal focus and a 390 px battle save/export passed.");
}

// #2041: the four desktop schemes pass axe with no serious or critical violation, a
// first-time visitor follows prefers-color-scheme, and an explicit choice survives reload.
async function checkSchemes() {
    for (const scheme of ["parchment", "dark", "high-contrast", "slate"]) {
        const page = await browser.newPage({ viewport: { width: 1440, height: 900 } });
        await page.addInitScript(value => {
            localStorage.setItem("ic2.web.scheme", value);
            const fillText = CanvasRenderingContext2D.prototype.fillText;
            CanvasRenderingContext2D.prototype.fillText = function (text, ...rest) {
                if (this.canvas.matches(".map-viewport") && String(text).startsWith("Army of Rome"))
                    window.selectedLabel = { fill: this.fillStyle, outline: this.strokeStyle };
                return fillText.call(this, text, ...rest);
            };
        }, scheme);
        await page.goto(url);
        await italy(page).click({ timeout: 60000 });
        await button(page, "Begin").click({ timeout: 60000 });
        await page.getByText("L3 Local", { exact: true }).waitFor();
        assert.equal(await page.locator("html").getAttribute("data-scheme"), scheme, `${scheme} applies`);
        await scan(page, `${scheme} scheme`);
        // #2182: a hovered primary button keeps readable text; axe measures the colours on screen.
        await page.getByRole("button", { name: /^End turn/ }).hover();
        await scan(page, `${scheme} scheme with End turn hovered`);
        // #2181: axe cannot read canvas text, so measure the selected army's label against its outline.
        const label = await page.evaluate(() => window.selectedLabel);
        assert.ok(contrast(label.fill, label.outline) >= 4.5,
            `the selected army's label is readable in ${scheme}: ${JSON.stringify(label)}`);
        await page.close();
    }
    for (const [scheme, preference] of [["parchment", "light"], ["dark", "dark"]]) {
        const page = await browser.newPage({ viewport: { width: 1440, height: 900 }, colorScheme: preference });
        await page.goto(url);
        assert.equal(await page.locator("html").getAttribute("data-scheme"), scheme,
            `a first-time visitor on a ${preference} system sees ${scheme}`);
        await page.close();
    }
    const page = await browser.newPage({ viewport: { width: 1440, height: 900 }, colorScheme: "light" });
    await page.goto(url);
    await italy(page).click({ timeout: 60000 });
    await button(page, "Begin").click({ timeout: 60000 });
    await page.getByText("L3 Local", { exact: true }).waitFor();
    await button(page, "Menu").click();
    const menu = page.getByRole("dialog", { name: "Save and load" });
    await menu.waitFor();
    await menu.getByLabel("Colour scheme").selectOption("parchment");
    assert.equal(await page.locator("html").getAttribute("data-scheme"), "parchment", "the choice applies at once");
    await page.keyboard.press("Escape");
    await menu.waitFor({ state: "hidden" });
    await page.reload();
    await page.getByRole("button", { name: /^Continue/ }).click({ timeout: 60000 });
    await page.getByRole("heading", { name: "Realm", exact: true }).waitFor();
    assert.equal(await page.locator("html").getAttribute("data-scheme"), "parchment", "the choice survives reload");
    await page.close();
    console.log("Colour schemes follow the system default, pass axe in all four schemes and survive reload.");
}

async function checkClassicalHeader() {    const page = await browser.newPage({ viewport: { width: 1440, height: 900 } });
    try {
        await page.goto(url);
        await page.getByRole("button", { name: /Classical Mediterranean, 270 BC/ }).click({ timeout: 60000 });
        await button(page, "Begin").click();
        await page.getByText("L3 Local", { exact: true }).waitFor();
        const header = page.locator(".topbar");
        assert.match(await header.textContent(), /Fleets\s+2/, "the header counts Rome's two active fleets");
        assert.deepEqual(await page.locator(".realm-force").allTextContents(), [
            "Army near Roma · 8 moves", "Army near Rhegion · 8 moves",
            "Fleet near Neapolis · 25 moves", "Fleet near Rhegion · 25 moves"
        ]);
        for (const width of [1440, 1100]) {
            await page.setViewportSize({ width, height: 900 });
            const identity = await header.locator(".campaign").evaluate(element => ({
                titleWidth: element.querySelector(".campaign-title").getBoundingClientRect().width,
                seat: element.querySelector(".campaign-seat").textContent,
                seatFits: element.querySelector(".campaign-seat").getBoundingClientRect().right <= element.getBoundingClientRect().right + .5
            }));
            assert.ok(identity.titleWidth >= 64 && identity.seatFits,
                `campaign and seat remain readable at ${width}px: ${JSON.stringify(identity)}`);
            assert.equal(identity.seat, "Rome");
            assert.ok(await header.evaluate(element => element.scrollWidth <= element.clientWidth), "the top bar itself does not clip");
            await noHorizontalScroll(page);
            for (const action of ["Report", "Save", "Reload save", "Menu"])
                assert.ok(await button(page, action).isVisible(), `${action} stays visible at ${width}px`);
            await page.screenshot({ path: resolve(screenshots, `classical-header-${width}.png`) });
        }
    } finally {
        await page.close();
    }
}

async function checkTouchEmbark() {
    const phone = await browser.newPage({ viewport: { width: 360, height: 780 }, hasTouch: true, isMobile: true });
    try {
        await phone.goto(url);
        await phone.getByRole("button", { name: /Classical Mediterranean, 270 BC/ }).tap({ timeout: 60000 });
        await button(phone, "Begin").tap();
        await button(phone, "Show rome-strait-army").tap();
        await button(phone, "Close dock").tap();
        await phone.locator("#campaign-dock").waitFor({ state: "hidden" });
        const view = await camera(phone);
        const box = await map(phone).boundingBox();
        await phone.touchscreen.tap(box.x + box.width / 2 + (205.5 - view.x) * view.scale,
            box.y + box.height / 2 + (78.5 - view.y) * view.scale);
        const embark = button(phone, "Embark army");
        await embark.waitFor();
        assert.ok((await embark.boundingBox()).height >= 44);
        assert.equal(await phone.locator("#force").inputValue(), "rome-strait-army");
        await scan(phone, "phone embark confirmation");
        await embark.tap();
        await phone.getByRole("heading", { name: "Army aboard", exact: true }).waitFor();
        assert.equal(await phone.locator("#force").inputValue(), "rome-strait-fleet");
        assert.deepEqual(await camera(phone), view, "touch boarding preserves the map camera");
        await button(phone, "Undo").tap();
        await phone.getByRole("heading", { name: "Army aboard", exact: true }).waitFor({ state: "hidden" });
        await phone.locator('#force option[value="rome-strait-army"]').waitFor({ state: "attached" });
        await button(phone, "Realm").tap();
        await phone.locator(".realm-towns > summary").tap();
        await button(phone, "Show Rhegion").tap();
        await openTownOrder(phone, "Shipbuilding", true);
        const shipbuilding = phone.getByRole("region", { name: "Shipbuilding" });
        const increase = shipbuilding.getByRole("button", { name: "Increase ships by 10", exact: true });
        await increase.waitFor();
        assert.ok((await increase.boundingBox()).height >= 44);
        await increase.tap();
        await scan(phone, "phone shipbuilding");
        await button(phone, "Build fleet").tap();
        await shipbuilding.getByText(/20 ships under construction/).waitFor();
        await button(phone, "Undo").tap();
        await button(phone, "Build fleet").waitFor();
    } finally {
        await phone.close();
    }
}

async function checkTaxation(phone) {
    const save = async () => {
        await button(phone, "Save").tap();
        await phone.getByText("Saved in this browser.", { exact: true }).waitFor();
        return phone.evaluate(() => JSON.parse(window.ic2.saves.read("italy-500bc", 1).text).save.state);
    };
    const before = await save();
    const rome = before.nations.find(nation => nation.id === "rome");
    const { economy } = await phone.evaluate(async () => (await fetch("data/rulesets/italy-500bc.json")).json());
    const tax = phone.getByText("Taxation", { exact: true });
    await tax.tap();
    const sheet = phone.getByText("Balance sheet", { exact: true });
    await sheet.tap();
    const taxes = phone.locator('[data-fact="balance.taxes"] dd');
    const slider = phone.getByRole("slider", { name: "Tax rate (%)" });
    const preview = phone.getByLabel("Projected quarterly tax income", { exact: true });
    const apply = button(phone, "Apply tax rate");
    const income = rate => `${Math.trunc(rome.taxBase * rate / economy.taxRateDivisor).toLocaleString("en-US")} talents`;
    assert.equal(await slider.inputValue(), String(rome.taxRatePercent));
    assert.equal(await slider.getAttribute("min"), String(economy.taxRateMinPercent));
    assert.equal(await slider.getAttribute("max"), String(economy.taxRateMaxPercent));
    assert.ok(await apply.isDisabled());
    await slider.press("End");
    await preview.filter({ hasText: income(economy.taxRateMaxPercent) }).waitFor();
    assert.equal(await taxes.textContent(), income(rome.taxRatePercent).replace(" talents", ""),
        "the balance sheet uses the current rate while a tax change is staged");
    assert.deepEqual(await save(), before, "previewing a tax rate leaves the campaign unchanged");
    await button(phone, "Cancel tax change").tap();
    assert.equal(await slider.inputValue(), String(rome.taxRatePercent));
    const increase = button(phone, "Increase Tax rate (%)");
    const bounds = await increase.boundingBox();
    assert.ok(bounds.width >= 44 && bounds.height >= 44);
    await increase.tap();
    await preview.filter({ hasText: income(rome.taxRatePercent + 1) }).waitFor();
    await scan(phone, "phone taxation");
    await apply.tap();
    const result = phone.locator("#result");
    await result.filter({ hasText: "economy.set-tax accepted." }).waitFor();
    assert.equal(await taxes.textContent(), income(rome.taxRatePercent + 1).replace(" talents", ""));
    const after = await save();
    assert.deepEqual(after.nations, before.nations.map(nation =>
        nation.id === rome.id ? { ...nation, taxRatePercent: rome.taxRatePercent + 1 } : nation));
    await button(phone, "Undo").tap();
    await result.filter({ hasText: "Your last strategic action was undone." }).waitFor();
    assert.equal(await taxes.textContent(), income(rome.taxRatePercent).replace(" talents", ""));
    assert.deepEqual(await save(), before, "Undo restores the original tax rate and campaign state");
    await sheet.tap();
    await tax.tap();
    console.log("Phone taxation preview, ruleset bounds, cancel, apply, and Undo passed.");
}

async function checkTouchRecruitmentQueue(phone) {
    const towns = phone.locator(".realm-towns > summary");
    assert.ok((await towns.boundingBox()).height >= 44);
    const beforeTown = await camera(phone);
    await towns.tap();
    await button(phone, "Tibur · Empty production").tap();
    assert.deepEqual(await camera(phone), beforeTown, "selecting Tibur from Realm preserves the map view");
    const orders = phone.locator(".town-orders > summary");
    const townBounds = await orders.boundingBox();
    assert.ok(townBounds.width >= 44 && townBounds.height >= 44);
    await phone.locator('[data-fact="city.controlled_by"]').waitFor();
    assert.ok(await orders.evaluate(summary => summary.compareDocumentPosition(document.querySelector("#force")) & Node.DOCUMENT_POSITION_FOLLOWING),
        "force selection follows the town information and orders");
    assert.ok(!(await phone.getByRole("region", { name: "Fortification" }).isVisible()));
    await phone.screenshot({ path: resolve(screenshots, "phone-town-dock.png") });
    await orders.tap();
    assert.equal(await phone.locator(".town-orders details > summary").allTextContents().then(labels => labels.map(label => label.trim()).join(", ")), "Fortification");
    await button(phone, "Realm").tap();
    await button(phone, "Roma · Capital").tap();
    assert.ok(!(await orders.evaluate(element => element.parentElement.open)), "another town opens with orders collapsed");
    await openTownOrder(phone, "Fortification", true);
    const fort = phone.getByRole("region", { name: "Fortification" });
    const fortStep = fort.getByRole("button", { name: "Increase Fortification points", exact: true });
    await fortStep.waitFor();
    assert.ok((await fortStep.boundingBox()).height >= 44);
    await fortStep.tap();
    await scan(phone, "phone fortification quote");
    await button(phone, "Fortify city").tap();
    await fort.getByText("Fortification under construction", { exact: true }).waitFor();
    await button(phone, "Undo").tap();
    await fortStep.waitFor();
    await openTownOrder(phone, "Recruitment", true);
    assert.ok(!(await fort.isVisible()), "opening recruitment closes the fortification editor");
    const save = async () => {
        await button(phone, "Save").tap();
        await phone.getByText("Saved in this browser.", { exact: true }).waitFor();
        return phone.evaluate(() => JSON.parse(window.ic2.saves.read("italy-500bc", 1).text).save.state);
    };
    const before = await save();
    const nation = state => state.nations.find(candidate => candidate.id === "rome");
    const size = phone.getByRole("slider", { name: "Troops", exact: true });
    const cost = key => phone.locator(`[data-recruitment-cost="${key}"] dd`);
    await phone.locator("#unit-type").selectOption("archers");
    assert.equal(await size.inputValue(), "700");
    await phone.locator("#unit-type").selectOption("heavy_infantry");
    assert.equal(await size.inputValue(), "1200");
    assert.equal(await size.getAttribute("max"), "6000");
    await button(phone, "Max troops").tap();
    assert.equal(await size.inputValue(), "6000");
    await size.press("Home");
    assert.equal(await size.inputValue(), "1200");
    await button(phone, "Increase troops by 1000").tap();
    await button(phone, "Decrease troops by 1000").tap();
    const plus = button(phone, "Increase Troops");
    assert.ok((await plus.boundingBox()).height >= 44);
    await plus.tap();
    assert.equal(await size.inputValue(), "1300");
    const ruleset = await phone.evaluate(async () => (await fetch("data/rulesets/italy-500bc.json")).json());
    const unit = ruleset.unitTypes.find(entry => entry.id === "heavy_infantry");
    const costUnits = Math.trunc(1300 / ruleset.recruitment.troopsPerCostUnit);
    const initialCost = costUnits * unit.recruitCost;
    assert.equal(await cost("initial").textContent(), `${initialCost} talents`);
    assert.equal(await cost("quarterly").textContent(), `${costUnits * unit.quarterlyPrice} talents`);
    assert.equal(await cost("treasury").textContent(), `${nation(before).treasury - initialCost} talents`);
    assert.deepEqual(await save(), before, "changing troop numbers only updates the quote");
    await button(phone, "Recruit unit").tap();
    const panel = phone.getByRole("list", { name: "Regiments at Roma" });
    await panel.getByText(/1,300 troops/).waitFor();
    const recruited = nation(await save());
    assert.equal(recruited.treasury, nation(before).treasury - initialCost);
    assert.equal(recruited.recruitmentSlots.at(-1).troops, 1300);
    const disband = panel.getByRole("button", { name: "Disband recruit", exact: true });
    await disband.tap();
    const confirm = button(phone, "Confirm disband recruit");
    assert.ok((await confirm.boundingBox()).height >= 44);
    await scan(phone, "phone recruitment queue");
    await confirm.tap();
    await panel.waitFor({ state: "detached" });
    await button(phone, "Undo").tap();
    await panel.waitFor();
    await button(phone, "Undo").tap();
    await panel.waitFor({ state: "detached" });
    assert.deepEqual(await save(), before, "undo restores the recruitment and treasury");
    await phone.locator("#force").selectOption("army-rome");
    await button(phone, "Realm").tap();
}
