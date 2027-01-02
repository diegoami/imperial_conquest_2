import assert from "node:assert/strict";
import { mkdirSync, readFileSync } from "node:fs";
import { createRequire } from "node:module";
import { resolve } from "node:path";
import { checkBattleMap, checkClassicalCampaign, checkMap, checkReferenceWorld, readCamera, traceMapDrawing } from "./check-web-map.mjs";
import { romeThreatenedOnTwoFronts, selectTacticalTarget, threatenedRome } from "./check-web-tactical-fixture.mjs";
import { checkBrowserTacticalCombat, checkToyTacticalReference, tacticalNativeProof } from "./check-web-tactical-parity.mjs";

const [url, desktopSavePath, modulesRoot, moveReferencePath, balanceReferencePath, cli] = process.argv.slice(2);
if (!url || !desktopSavePath || !modulesRoot) {
    throw new Error("Usage: node scripts/check-web-proof.mjs <url> <desktop-save> <playwright-root>");
}
const require = createRequire(resolve(modulesRoot, "package.json"));
const { chromium } = require("playwright");
const normalizeLines = text => text.replaceAll("\r\n", "\n");
const desktop = normalizeLines(readFileSync(desktopSavePath, "utf8"));
const nativeTactical = cli && tacticalNativeProof(cli, "rendered/web-proof-screenshots/tactical-parity");
const browser = await chromium.launch({ channel: process.env.IC2_BROWSER_CHANNEL });
async function newInstantPage() {
    const page = await browser.newPage({ viewport: { width: 1440, height: 900 } });
    await page.addInitScript(() => localStorage.setItem("ic2.web.human-battles", "Instant"));
    return page;
}

async function reloadToStart(page) {
    const start = page.getByRole("heading", { name: "Choose a campaign", exact: true });
    for (let attempt = 1; ; attempt++) {
        await page.reload();
        try {
            await start.waitFor({ timeout: 30000 });
            return;
        } catch (error) {
            if (attempt >= 3)
                throw new Error(`The start screen did not appear after ${attempt} reloads (#2142, F9).`, { cause: error });
        }
    }
}

// The campaign list opens on the desktop's own Classical Faithful world (#2174), so a check that plays
// Italy, 500 BC picks that card first.
const chooseItaly = page =>
    page.locator(".campaign-card").filter({ has: page.getByText("Italy, 500 BC", { exact: true }) }).click();
async function openItaly(page) {
    await page.goto(url);
    await chooseItaly(page);
}

try {
    const page = await newInstantPage();
    await traceMapDrawing(page);
    const errors = [];
    page.on("pageerror", error => {
        errors.push(error.message);
        console.error(error.message);
    });
    page.on("console", message => {
        if (message.type() === "error")
            console.error(message.text());
    });
    const coldStart = Date.now();
    await page.goto(url);
    const begin = page.getByRole("button", { name: "Begin", exact: true });
    await begin.waitFor({ timeout: 60000 });
    const cards = await page.locator(".campaign-card").allTextContents();
    assert.match(cards[0], /Desktop Classical Faithful/, "the desktop's Classical Faithful world is the first campaign");
    assert.match(cards.at(-2), /Italy, 500 BC/, "the Italy campaigns come last");
    assert.match(cards.at(-1), /Italy, 500 BC/, "the Italy campaigns come last");
    await chooseItaly(page);
    assert.equal(await page.locator("#seat").inputValue(), "rome");
    assert.equal(await page.getByRole("button", { name: /Desktop Classical/ }).count(), 2);
    assert.equal(await page.getByRole("button", { name: /^Continue/ }).count(), 0);
    const italy = page.locator(".campaign-card").filter({ has: page.getByText("Italy, 500 BC", { exact: true }) });
    assert.match(await italy.textContent(), /Italy, 500 BC.*\d+ seats/s);
    await page.waitForFunction(() => {
        const thumbnail = document.querySelector("[data-campaign-thumbnail]");
        return thumbnail.getContext("2d").getImageData(0, 0, 1, 1).data[3] === 255;
    });
    await begin.click();
    await page.getByRole("heading", { name: "Realm", exact: true }).waitFor();
    await page.getByText("L3 Local", { exact: true }).waitFor();
    const realmCamera = await readCamera(page);
    const balance = page.getByText("Balance sheet", { exact: true });
    await balance.click();
    await page.getByRole("heading", { name: "Revenue", exact: true }).waitFor();
    if (balanceReferencePath)
        await compareBalanceSheet(page, readFileSync(balanceReferencePath, "utf8"));
    await page.waitForFunction(() => window.ic2.saves.read("italy-500bc", 0)?.summary.turn === 0);
    const readInitialSave = slot => page.evaluate(index => window.ic2.saves.read("italy-500bc", index).text, slot);
    const openingBalance = await readInitialSave(0);
    await page.getByRole("button", { name: "Save", exact: true }).click();
    await page.getByText("Saved in this browser.", { exact: true }).waitFor();
    assert.equal(await readInitialSave(1), openingBalance, "inspecting the balance sheet leaves the save unchanged");
    assert.ok(await page.getByRole("button", { name: "Undo", exact: true }).isDisabled());
    await balance.click();
    await checkNationStatus(page, JSON.parse(openingBalance).save.state, realmCamera);
    await page.getByRole("button", { name: "Save", exact: true }).click();
    await page.getByText("Saved in this browser.", { exact: true }).waitFor();
    assert.equal(await readInitialSave(1), openingBalance, "nation inspection and capital jumps leave the save unchanged");
    const openingArmy = page.getByRole("button", { name: "Army near Roma · 8 moves", exact: true });
    assert.ok(await openingArmy.isVisible());
    assert.ok(await page.getByRole("button", { name: "Roma · Capital" }).isVisible());
    const towns = page.locator(".realm-towns");
    const townSummary = towns.locator("summary");
    assert.match(await townSummary.textContent(), /20 towns without orders/);
    assert.equal(await towns.getByRole("listitem").count(), 0, "routine towns are folded by default");
    await townSummary.press("Enter");
    assert.equal(await towns.getByRole("listitem").count(), 20);
    await townSummary.press("Escape");
    assert.equal(await towns.getByRole("listitem").count(), 0);
    await openingArmy.click();
    assert.deepEqual(await readCamera(page), realmCamera, "selecting an idle force from Realm preserves the camera");
    console.log(`Cold navigation through an interactive Republic opening took ${Date.now() - coldStart} ms.`);
    await page.locator("#moves-left").waitFor({ timeout: 60000 });
    assert.equal(await page.locator("#destination-x, #destination-y").count(), 0);
    assert.equal(await page.getByRole("button", { name: "Preview destination" }).count(), 0);
    assert.match(await page.locator("#force").textContent(), /army-rome \(100, 105\)/);
    await page.waitForFunction(() =>
        document.querySelector("canvas").getContext("2d").getImageData(0, 0, 1, 1).data[3] === 255);

    await page.waitForFunction(() => window.ic2.saves.read("italy-500bc", 0)?.summary.turn === 0);
    const initialState = await page.evaluate(() => JSON.parse(window.ic2.saves.read("italy-500bc", 0).text).save.state);
    const mapBox = await page.locator(".map-viewport").boundingBox();
    const clickTile = (piece, button = "left") => page.mouse.click(
        mapBox.x + mapBox.width / 2 + (piece.x + .5 - realmCamera.x) * realmCamera.scale,
        mapBox.y + mapBox.height / 2 + (piece.y + .5 - realmCamera.y) * realmCamera.scale,
        { button }
    );
    const fact = key => page.locator(`[data-fact="${key}"] dd`);
    const romeArmy = initialState.armies.find(army => army.id === "army-rome");
    assert.match(await fact("army.supply").textContent(), /tons.*%/);
    assert.ok((await fact("army.morale").textContent()).length > 0);
    await clickTile(romeArmy, "right");
    await page.getByRole("heading", { name: "Army units", exact: true }).waitFor();
    assert.match(await page.getByRole("list", { name: "Army units" }).textContent(), /Heavy infantry/);
    assert.equal(await page.locator("#force").inputValue(), "army-rome");

    await clickTile(initialState.armies.find(army => army.nation === "etruria"));
    await page.getByRole("heading", { name: "Army · Etruscans" }).waitFor();
    assert.equal(await fact("army.supply").count(), 0);
    assert.equal(await fact("army.morale").count(), 0);
    assert.equal(await fact("army.money").count(), 0);
    assert.ok(await fact("army.total_troops").isVisible());

    await clickTile(initialState.fleets.find(fleet => fleet.nation === "etruria"));
    await page.getByRole("heading", { name: "Fleet · Etruscans" }).waitFor();
    assert.ok(await fact("fleet.capacity").isVisible());
    assert.equal(await fact("fleet.repair").count(), 0);
    assert.equal(await fact("fleet.supply").count(), 0);
    assert.equal(await fact("fleet.money").count(), 0);

    const romaMarker = await page.locator(".map-viewport").evaluate(canvas =>
        window.ic2Map.readMarkers(canvas).find(marker => marker.kind === "city" && marker.id === "roma")?.box);
    assert.ok(romaMarker, "Roma has a visible city marker");
    // Click the upper-left part of the city marker, clear of the overlapping army at its lower right.
    await page.mouse.click(mapBox.x + romaMarker.x + romaMarker.w / 4,
        mapBox.y + romaMarker.y + romaMarker.h / 4, {button: "right"});
    await page.getByRole("heading", { name: "Mercenaries at Roma" }).waitFor();
    assert.equal(await page.locator("#force").inputValue(), "army-rome");
    await page.getByRole("button", { name: "City details", exact: true }).click();
    assert.equal(await fact("city.controlled_by").textContent(), "Rome");
    assert.ok(await fact("city.fortification").isVisible());
    assert.deepEqual(await readCamera(page), realmCamera, "inspection preserves the camera");
    await clickTile(romeArmy);
    await page.getByRole("heading", { name: "Army · Rome" }).waitFor();
    console.log("Desktop-style inspection, own and foreign disclosure, and read-only right clicks passed.");

    await checkMap(page);
    const camera = await readCamera(page);
    const saveButton = page.getByRole("button", { name: "Save", exact: true });
    const readSave = async () => normalizeLines(await page.evaluate(() => window.ic2.saves.read("italy-500bc", 1).text));
    await page.waitForFunction(() => window.ic2.saves.read("italy-500bc", 0)?.summary.turn === 0);
    await saveButton.click();
    const beforeMove = await readSave();
    const canvas = page.locator(".map-viewport");
    const reach = await canvas.evaluate(element => window.ic2Map.readReach(element));
    assert.ok(reach.length >= 20, "reach shows enough distinct destinations for the opening army");
    assert.deepEqual(reach.find(tile => tile.x === 101 && tile.y === 105), { x: 101, y: 105, cost: 1 });
    if (moveReferencePath) {
        const trials = normalizeLines(readFileSync(moveReferencePath, "utf8"))
            .split(/(?=^> move army-rome )/m).slice(1);
        assert.ok(trials.length >= 20, "the engine samples ample destinations including coast, forest and mountains");
        for (const trial of trials) {
            const [, x, y] = trial.match(/^> move army-rome (\d+) (\d+)/);
            const accepted = trial.match(/to \((\d+),(\d+)\), spending (\d+)/);
            const expected = accepted && accepted[1] === x && accepted[2] === y && (x !== "100" || y !== "105")
                ? Number(accepted[3]) : undefined;
            assert.equal(reach.find(tile => tile.x === Number(x) && tile.y === Number(y))?.cost,
                expected, `browser reach and cost agree with native movement at (${x}, ${y})`);
        }
    }
    assert.equal(await page.locator("#moves-left").textContent(), "8");
    assert.match(await page.locator("#order-cost").textContent(), /1 of 8 moves/);
    const supply = page.getByText("Supply army", { exact: true });
    const supplyPanel = page.locator("details").filter({ has: supply });
    await supply.press("Enter");
    assert.ok(await supplyPanel.evaluate(menu => menu.open), "Enter opens the focused supply panel");
    assert.equal(await page.locator("#moves-left").textContent(), "8", "opening supply leaves the drafted move unissued");
    await supply.press("Escape");
    assert.ok(!(await supplyPanel.evaluate(menu => menu.open)), "Escape closes the focused supply panel");
    await canvas.focus();
    await page.keyboard.press("Enter");
    await page.waitForFunction(() => document.querySelector("#result").textContent.includes("moved from (100,105) to (101,105)"));
    assert.equal(await page.locator("#moves-left").textContent(), "7");
    assert.deepEqual(await readCamera(page), camera, "issuing a move preserves the camera");
    await page.keyboard.press("Control+z");
    await page.waitForFunction(() => document.querySelector("#moves-left").textContent === "8");
    await saveButton.click();
    assert.equal(await readSave(), beforeMove, "Undo restores the original canonical save exactly");
    const box = await canvas.boundingBox();
    const coast = { x: box.x + box.width / 2 + (92.5 - camera.x) * camera.scale,
        y: box.y + box.height / 2 + (109.5 - camera.y) * camera.scale };
    await page.mouse.move(coast.x, coast.y);
    await page.getByText("Sea: armies cannot enter. Embark from a port with a fleet.", { exact: true }).waitFor();
    assert.equal(await canvas.evaluate(element => getComputedStyle(element).cursor), "not-allowed");
    await page.mouse.click(coast.x, coast.y);
    assert.equal(await page.locator("#moves-left").textContent(), "8");
    await saveButton.click();
    assert.equal(await readSave(), beforeMove, "clicking a sea tile changes no campaign state");
    const target = { x: box.x + box.width / 2 + 2 * camera.scale, y: box.y + box.height / 2 };
    await page.mouse.click(target.x, target.y);
    await page.locator("#order-cost").waitFor();
    await page.mouse.click(target.x, target.y);
    await page.waitForFunction(() => document.querySelector("#moves-left").textContent === "7");
    const initialTurn = Number(await page.locator("#turn").textContent());
    const end = page.getByRole("button", { name: /End turn/ });
    await saveButton.click();
    const beforeEnd = await readSave();
    await end.click();
    const progress = page.getByRole("status", { name: "AI turn progress" });
    await progress.waitFor();
    assert.match(await progress.textContent(), /Carthage is playing/);
    await page.keyboard.press("Escape");
    await progress.waitFor({ state: "hidden" });
    await page.waitForFunction(turn => Number(document.querySelector("#turn").textContent) > turn, initialTurn);
    await page.waitForFunction(() => window.ic2.saves.read("italy-500bc", 0)?.summary.turn === 1);
    assert.deepEqual(await readCamera(page), camera, "ending the turn preserves the camera");
    const report = page.locator("#report-count");
    const count = Number((await report.textContent()).split(" ")[0]);
    assert.ok(count > 0);
    assert.equal(await page.locator("[data-report-entry]").count(), count, "listed plus folded events match the engine event count");
    const pins = await canvas.evaluate(element => window.ic2Map.readPins(element));
    assert.ok(pins.length > 0);
    for (const [description, x, y] of [
        ["Etruscans moved an army to (92, 101).", 92, 101],
        // #2198: Italy's initial hire pool changes the seeded second step.
        ["Etruscans moved an army near Caere.", 92, 102]
    ]) {
        const row = page.locator("[data-report-entry]").filter({ hasText: description });
        const number = Number(await row.getAttribute("data-report-entry"));
        assert.deepEqual(pins.find(pin => pin.number === number), { number, x, y }, description);
    }
    const otherEvents = page.getByText(/^\d+ other events$/);
    for (const event of ["Turn decided", "Seat handoff requested"]) {
        const rows = page.locator("[data-report-entry]").filter({ hasText: event });
        const records = await rows.evaluateAll(items => items.map(item => ({
            number: Number(item.dataset.reportEntry), folded: item.closest("details")?.open === false
        })));
        assert.ok(records.length > 0 && records.every(record => record.folded), `${event} is present under Other events`);
        assert.ok(records.every(record => !pins.some(pin => pin.number === record.number)), `${event} has no map pin`);
    }
    await otherEvents.click();
    await page.getByText(/^Seat handoff requested/).waitFor();
    await otherEvents.click();
    for (const pin of pins)
        assert.equal(await page.locator(`[data-report-entry="${pin.number}"]`).count(), 1);
    await canvas.focus();
    await page.keyboard.press("n");
    await page.waitForFunction(original => {
        const current = window.ic2Map.readCamera(document.querySelector(".map-viewport"));
        return current.x !== original.x || current.y !== original.y;
    }, camera);
    await page.keyboard.press("Backspace");
    assert.deepEqual(await readCamera(page), camera, "Backspace restores the camera after stepping to an event");
    await page.keyboard.press("Escape");
    await report.waitFor({ state: "hidden" });
    assert.deepEqual(await canvas.evaluate(element => window.ic2Map.readPins(element)), pins,
        "closing the report leaves its pins on the map");
    assert.ok(await page.getByRole("button", { name: "Undo", exact: true }).isDisabled());

    await page.getByRole("button", { name: "Save", exact: true }).click();
    await page.getByText("Saved in this browser.", { exact: true }).waitFor();
    assert.ok(await readSave() === desktop, "browser and native CLI wrote the same canonical save");
    await page.evaluate(text => {
        const slot = window.ic2.saves.read("italy-500bc", 1);
        window.ic2.saves.put({ ...slot, text });
    }, beforeEnd);
    await page.getByRole("button", { name: "Reload save" }).click();
    await page.getByText("Saved campaign reloaded.", { exact: true }).waitFor();
    const restoredCamera = await readCamera(page);
    const turnStart = JSON.parse(beforeEnd).save.state;
    const nextSeats = [...turnStart.turnOrder.slice(turnStart.activeSeatIndex + 1),
        ...turnStart.turnOrder.slice(0, turnStart.activeSeatIndex)];
    const expectedProgress = nextSeats.map(id => turnStart.nations.find(nation => nation.id === id))
        .filter(nation => nation?.control === "ai" && !nation.eliminated)
        .map(nation => `${nation.name} is playing`);
    await page.evaluate(() => {
        const frames = [];
        const observer = new MutationObserver(() => {
            const label = document.querySelector(".turn-progress span")?.textContent;
            if (label && label !== frames.at(-1)?.label) {
                const canvas = document.querySelector(".map-viewport");
                frames.push({ label, camera: window.ic2Map.readCamera(canvas) });
            }
        });
        observer.observe(document.querySelector("#app"), { childList: true, subtree: true, characterData: true });
        window.readTurnProgress = () => {
            observer.disconnect();
            return frames;
        };
    });
    await end.focus();
    await page.keyboard.press("e");
    await progress.waitFor();
    await progress.waitFor({ state: "hidden" });
    const frames = await page.evaluate(() => window.readTurnProgress());
    assert.deepEqual(frames.map(frame => frame.label), expectedProgress, "progress follows the AI seat order");
    for (const frame of frames)
        assert.deepEqual(frame.camera, restoredCamera, `the map camera stays still while ${frame.label}`);
    await saveButton.click();
    await page.getByText("Saved in this browser.", { exact: true }).waitFor();
    assert.equal(await readSave(), desktop, "skipping the progress display leaves the resulting save unchanged");

    await reloadToStart(page);
    await page.getByRole("button", { name: /^Continue · Rome · Turn 1 / }).click();
    await page.getByText("Saved campaign reloaded.", { exact: true }).waitFor();
    await page.getByRole("button", { name: "Save", exact: true }).click();
    await page.getByText("Saved in this browser.", { exact: true }).waitFor();
    assert.ok(await readSave() === desktop, "reloaded browser game preserved the desktop save state");
    console.log("Browser and desktop matched after movement, end turn, save and reload.");

    const openRealm = page.getByRole("button", { name: "Realm", exact: true });
    if (await openRealm.isVisible())
        await openRealm.click();
    await page.getByRole("button", { name: "Roma · Capital" }).click();
    await page.getByRole("button", { name: "Fit map" }).click();
    await page.getByText("L1 Whole", { exact: true }).waitFor();
    const savedCamera = await readCamera(page);
    const menu = () => page.getByRole("button", { name: "Menu", exact: true }).click();
    await menu();
    const dialog = page.getByRole("dialog", { name: "Save and load" });
    await dialog.getByLabel("Slot 2 name").fill("Sicily plans");
    await dialog.getByRole("button", { name: "Save slot 2" }).click();
    await page.waitForFunction(() => window.ic2.saves.read("italy-500bc", 2)?.summary.name === "Sicily plans");
    assert.deepEqual(await page.evaluate(() => window.ic2.saves.read("italy-500bc", 2).preferences.camera), savedCamera);
    assert.equal(await page.evaluate(() => window.ic2.saves.read("italy-500bc", 2).preferences.selectedId), "roma");
    const downloadEvent = page.waitForEvent("download");
    await dialog.getByRole("button", { name: "Export save" }).click();
    const download = await downloadEvent;
    const exported = normalizeLines(readFileSync(await download.path(), "utf8"));
    assert.equal(exported, desktop, "Export downloads the native save verbatim");

    const fromOtherVersion = JSON.parse(exported);
    fromOtherVersion.saveFormatVersion++;
    await dialog.getByLabel("Import save file").setInputFiles({
        name: "wrong-version.json", mimeType: "application/json", buffer: Buffer.from(JSON.stringify(fromOtherVersion))
    });
    await dialog.getByText(/different version/).waitFor();
    const fromOtherCampaign = JSON.parse(exported);
    fromOtherCampaign.save.scenarioId = "unknown-campaign";
    await dialog.getByLabel("Import save file").setInputFiles({
        name: "wrong-campaign.json", mimeType: "application/json", buffer: Buffer.from(JSON.stringify(fromOtherCampaign))
    });
    await dialog.getByText(/belongs to a different campaign/).waitFor();

    await reloadToStart(page);
    await page.getByRole("button", { name: /^Continue · Rome · Turn 1 / }).click();
    await page.getByRole("heading", { name: "Roma · Rome" }).waitFor();
    await page.getByText("L1 Whole", { exact: true }).waitFor();
    assert.deepEqual(await readCamera(page), savedCamera, "Continue restores the saved camera and selection");
    await menu();
    await dialog.getByLabel("Import save file").setInputFiles({
        name: download.suggestedFilename(), mimeType: "application/json", buffer: Buffer.from(exported)
    });
    await page.getByText("Saved game imported.", { exact: true }).waitFor();
    await saveButton.click();
    await page.getByText("Saved in this browser.", { exact: true }).waitFor();
    assert.equal(await readSave(), desktop, "Import and re-save preserve the exact canonical save");
    assert.equal(await page.evaluate(() => window.ic2.saves.read("unknown-campaign", 2)), null);
    console.log("Autosave, named slots, camera/selection restoration, native file round-trip and import rejection passed.");
    const withOffer = JSON.parse(exported);
    withOffer.save.state.pendingOffer = { proposingNationId: "carthage", proposedRelationCode: 1 };
    await menu();
    await dialog.getByLabel("Import save file").setInputFiles({
        name: "pending-offer.json", mimeType: "application/json", buffer: Buffer.from(JSON.stringify(withOffer))
    });
    await page.getByRole("button", { name: "Decline offer", exact: true }).click();
    await page.getByText("Offer declined.", { exact: true }).waitFor();
    await saveButton.click();
    await page.getByText("Saved in this browser.", { exact: true }).waitFor();
    const declined = JSON.parse(await readSave()).save.state;
    assert.equal(declined.pendingOffer ?? null, null);
    assert.deepEqual(declined.relations, withOffer.save.state.relations, "decline leaves relations unchanged");
    await checkAllianceWarWarnings(page, openingBalance);
    await checkIdleForcesAfterReload(openingBalance);
    const historyPage = await newInstantPage();
    try {
        await checkReportHistory(historyPage, beforeEnd);
    } finally {
        await historyPage.close();
    }
    await checkPeaceAutosave(openingBalance);
    await checkTacticalHandoff(openingBalance);
    await checkOpeningTacticalReport();
    await checkTacticalLapOutcomes(openingBalance);
    await checkTacticalSaves();
    await checkStartScreenLoad(openingBalance);
    await checkBattlePlayback(openingBalance);
    await checkBattleArt(openingBalance);
    await checkSound();
    if (nativeTactical) {
        checkToyTacticalReference(nativeTactical);
        await checkBrowserTacticalCombat(browser, url, openingBalance, nativeTactical);
    }
    await checkReferenceWorld(page, url);
    await checkClassicalCampaign(page, url);
    assert.deepEqual(errors, [], "no browser errors");
} catch (error) {
    console.error(await browser.contexts()[0]?.pages()[0]?.locator("body").innerText());
    throw error;
} finally {
    await browser.close();
}

async function checkAllianceWarWarnings(page, openingSave) {
    const button = name => page.getByRole("button", { name, exact: true });
    const fixture = JSON.parse(openingSave);
    const state = fixture.save.state;
    const index = id => state.relations.nationIds.indexOf(id);
    const relate = (a, b, code) => {
        state.relations.matrix[index(a)][index(b)] = state.relations.matrix[index(b)][index(a)] = code;
    };
    for (const id of state.relations.nationIds.filter(id => id !== "rome")) relate("rome", id, 0);
    for (const id of state.relations.nationIds.filter(id => id !== "carthage")) {
        if (state.relations.matrix[index("carthage")][index(id)] === 3) relate("carthage", id, 0);
    }
    relate("rome", "syracuse", 1);
    relate("carthage", "syracuse", 3);
    const warning = "This declares war on Syracuse. It ends trade with Syracuse.";
    const save = async () => {
        await button("Save").click();
        await page.getByText("Saved in this browser.", { exact: true }).waitFor();
        return page.evaluate(() => JSON.parse(window.ic2.saves.read("italy-500bc", 1).text).save.state);
    };
    for (const incoming of [false, true]) {
        state.pendingOffer = incoming ? { proposingNationId: "carthage", proposedRelationCode: 2 } : null;
        await button("Menu").click();
        await page.getByLabel("Import save file").setInputFiles({
            name: "alliance-warning.json", mimeType: "application/json", buffer: Buffer.from(JSON.stringify(fixture))
        });
        await page.getByText("Saved game imported.", { exact: true }).waitFor();
        if (!incoming) {
            await page.getByRole("button", { name: /Carthage · Peace/ }).click();
            await button("Propose alliance").click();
        }
        const panel = page.getByRole("region", { name: incoming ? "Diplomatic offer" : "Diplomacy" });
        assert.ok(await panel.getByText(warning, { exact: true }).isVisible(), "the alliance warning names Syracuse and the trade that ends");
        assert.deepEqual(await save(), state, "previewing the alliance leaves the campaign unchanged");
        if (!incoming) {
            await panel.getByRole("button", { name: "Cancel", exact: true }).click();
            assert.deepEqual(await save(), state, "cancelling the preview leaves the campaign unchanged");
            await button("Propose alliance").click();
        }
        await button(incoming ? "Accept alliance and enter war" : "Confirm alliance and enter war").click();
        const command = incoming ? "accept-pending-offer" : "propose-alliance";
        await page.locator("#result").filter({ hasText: `diplomacy.${command} accepted` }).waitFor();
        const relations = (await save()).relations.matrix[index("rome")];
        assert.deepEqual([relations[index("carthage")], relations[index("syracuse")]], [2, 3]);
    }
    console.log("Incoming and outgoing alliances warn about inherited wars and ended trade before applying them.");
}

async function checkIdleForcesAfterReload(openingSave) {
    const campaign = "italy-500bc";
    const fixture = JSON.parse(openingSave);
    const armies = fixture.save.state.armies;
    const roman = armies.find(army => army.id === "army-rome");
    armies.push({ ...roman, id: "rome-reserve", x: 104, y: 103, moves: 6 });
    const page = await newInstantPage();
    try {
        await openItaly(page);
        await page.getByRole("button", { name: "Begin", exact: true }).click();
        await page.getByRole("button", { name: "Menu", exact: true }).click();
        await page.getByLabel("Import save file").setInputFiles({
            name: "two-idle-armies.json", mimeType: "application/json", buffer: Buffer.from(JSON.stringify(fixture))
        });
        await page.getByText("Saved game imported.", { exact: true }).waitFor();
        const end = page.getByRole("button", { name: /End turn/ });
        assert.match(await end.textContent(), /\(2 idle\)/);
        assert.ok(await page.getByRole("button", { name: "Army at (104, 103) · 6 moves", exact: true }).isVisible());
        await page.getByRole("button", { name: "Show army-rome", exact: true }).click();
        const canvas = page.locator(".map-viewport");
        const box = await canvas.boundingBox();
        const camera = await readCamera(page);
        const destination = { x: box.x + box.width / 2 + camera.scale, y: box.y + box.height / 2 };
        await page.mouse.click(destination.x, destination.y);
        await page.locator("#order-cost").waitFor();
        await page.mouse.click(destination.x, destination.y);
        await page.waitForFunction(() => document.querySelector("#moves-left").textContent === "7");
        await page.getByRole("button", { name: "Realm", exact: true }).click();

        const checkIdle = async () => {
            assert.match(await end.textContent(), /\(1 idle\)/);
            assert.equal(await page.getByRole("button", { name: "Show army-rome", exact: true }).count(), 0);
            await page.getByRole("button", { name: "Show rome-reserve", exact: true }).waitFor();
        };
        await checkIdle();
        await page.getByRole("button", { name: "Save", exact: true }).click();
        await page.getByText("Saved in this browser.", { exact: true }).waitFor();
        await page.getByRole("button", { name: "Reload save", exact: true }).click();
        await page.getByText("Saved campaign reloaded.", { exact: true }).waitFor();
        await checkIdle();
        await reloadToStart(page);
        await page.getByRole("button", { name: /^Continue · Rome · Turn 0 / }).click();
        await page.getByText("Saved campaign reloaded.", { exact: true }).waitFor();
        await checkIdle();
        await canvas.focus();
        await page.keyboard.press("Space");
        assert.equal(await page.locator("#force").inputValue(), "rome-reserve");

        await page.evaluate(id => {
            const slot = window.ic2.saves.read(id, 1);
            delete slot.preferences.turnStartForces;
            window.ic2.saves.put(slot);
        }, campaign);
        await page.getByRole("button", { name: "Reload save", exact: true }).click();
        await page.getByText("Saved campaign reloaded.", { exact: true }).waitFor();
        assert.match(await end.textContent(), /\(2 idle\)/, "earlier slots use the loaded state as the baseline");
    } finally {
        await page.close();
    }
    console.log("Mid-turn reload, Continue, and Space preserve the idle army set, with fallback for older slots.");
}

async function checkReportHistory(page, beforeEnd) {
    await openItaly(page);
    await page.getByRole("button", { name: "Begin", exact: true }).click();
    await page.getByRole("button", { name: "Menu", exact: true }).click();
    await page.getByLabel("Import save file").setInputFiles({
        name: "before-first-report.json", mimeType: "application/json", buffer: Buffer.from(beforeEnd)
    });
    await page.getByText("Saved game imported.", { exact: true }).waitFor();
    const canvas = page.locator(".map-viewport");
    const readPins = () => canvas.evaluate(element => window.ic2Map.readPins(element));
    const history = page.getByLabel("Report history");
    const end = page.getByRole("button", { name: /End turn/ });
    const firstReport = page.getByRole("heading", { name: "Turn 1 report" });
    await end.click();
    await firstReport.waitFor();
    await page.waitForFunction(() => window.ic2.saves.read("italy-500bc", 0)?.summary.turn === 1);
    const firstPins = await readPins();
    assert.ok(firstPins.length > 1);
    await end.click();
    const secondReport = page.getByRole("heading", { name: "Turn 2 report" });
    await secondReport.waitFor();
    assert.deepEqual(await history.locator("option").allTextContents(), ["Turn 2 · End turn", "Turn 1 · End turn"]);
    await page.waitForFunction(() => window.ic2.saves.read("italy-500bc", 0)?.summary.turn === 2);
    const secondPins = await readPins();
    assert.ok(secondPins.length > 0);
    assert.notDeepEqual(firstPins, secondPins, "the two turns have different pin sets");

    await history.selectOption("0");
    await firstReport.waitFor();
    assert.deepEqual(await readPins(), firstPins, "the map redraws with the selected report's pins");
    for (const pin of firstPins)
        assert.equal(await page.locator(`[data-report-entry="${pin.number}"] button`)
            .filter({ hasText: `Show event ${pin.number} on map` }).count(), 1);

    const waitForPin = pin => page.waitForFunction(({ x, y }) => {
        const camera = window.ic2Map.readCamera(document.querySelector(".map-viewport"));
        return camera.x === x + .5 && camera.y === y + .5;
    }, pin);
    const activeRow = pin => page.locator(`[data-report-entry="${pin.number}"]`);
    await canvas.focus();
    await page.keyboard.press("n");
    await waitForPin(firstPins[0]);
    assert.equal(await activeRow(firstPins[0]).getAttribute("aria-current"), "true");
    await page.keyboard.press("p");
    await waitForPin(firstPins.at(-1));
    assert.equal(await activeRow(firstPins.at(-1)).getAttribute("aria-current"), "true");
    assert.ok(await canvas.evaluate(element => document.activeElement === element), "event stepping keeps keyboard focus on the map");

    const foldedNumbers = await page.locator("#campaign-dock details [data-report-entry]")
        .evaluateAll(rows => rows.map(row => Number(row.dataset.reportEntry)));
    const historicalPin = firstPins.find(pin => foldedNumbers.includes(pin.number) &&
        firstPins.every(other => other === pin || other.x !== pin.x || other.y !== pin.y) &&
        !secondPins.some(other => other.number === pin.number && other.x === pin.x && other.y === pin.y));
    assert.ok(historicalPin, "a folded event has a distinct historical pin that can be clicked");
    await page.getByRole("button", { name: "Close report" }).click();
    await firstReport.waitFor({ state: "hidden" });
    assert.deepEqual(await readPins(), firstPins, "closing the history panel keeps its map pins");
    const offset = { x: historicalPin.x + 2, y: historicalPin.y };
    await canvas.evaluate((element, tile) => window.ic2Map.jump(element, tile.x, tile.y), offset);
    await page.evaluate(() => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve))));
    const camera = await readCamera(page);
    const box = await canvas.boundingBox();
    await page.mouse.click(box.x + box.width / 2 + (historicalPin.x + .5 - camera.x) * camera.scale + 10,
        box.y + box.height / 2 + (historicalPin.y + .5 - camera.y) * camera.scale - 11);
    await firstReport.waitFor();
    await waitForPin(historicalPin);
    const revealed = activeRow(historicalPin);
    assert.equal(await revealed.getAttribute("aria-current"), "true");
    assert.ok(await revealed.evaluate(row => {
        const dock = row.closest(".dock");
        const top = dock.getBoundingClientRect().top + dock.clientTop;
        const bounds = row.getBoundingClientRect();
        return row.closest("details").open && bounds.top >= top - .5 && bounds.bottom <= top + dock.clientHeight + .5;
    }), "clicking the folded event's map pin opens and scrolls to its report row");

    await end.click();
    await page.getByRole("status", { name: "AI turn progress" }).waitFor();
    assert.deepEqual(await readPins(), [], "End turn clears the selected historical pins during the AI turn");
    await page.getByRole("heading", { name: "Turn 3 report" }).waitFor();
    await page.waitForFunction(() => window.ic2.saves.read("italy-500bc", 0)?.summary.turn === 3);
    console.log("Historical report selection, event stepping, pin clicks, and pin lifetime passed.");
}

async function checkPeaceAutosave(openingSave) {
    const campaign = "italy-500bc";
    const fixture = threatenedRome(openingSave);
    const state = fixture.save.state;
    const rome = state.relations.nationIds.indexOf("rome");
    const etruria = state.relations.nationIds.indexOf("etruria");

    for (const [answer, relation] of [["Accept peace", -18], ["Decline peace", 3]]) {
        const page = await newInstantPage();
        try {
            await page.route(`**/data/rulesets/${campaign}.json`, async route => {
                const response = await route.fetch();
                const ruleset = await response.json();
                ruleset.combat.autoPeaceChanceNumerator = ruleset.combat.autoPeaceChanceDenominator;
                await route.fulfill({ response, json: ruleset });
            });
            await openItaly(page);
            await page.getByRole("button", { name: "Begin", exact: true }).click();
            await page.getByRole("button", { name: "Menu", exact: true }).click();
            await page.getByLabel("Import save file").setInputFiles({
                name: "before-peace-offer.json", mimeType: "application/json", buffer: Buffer.from(JSON.stringify(fixture))
            });
            await page.getByText("Saved game imported.", { exact: true }).waitFor();
            await page.waitForFunction(id => JSON.parse(window.ic2.saves.read(id, 0).text)
                .save.state.armies.some(army => army.id === "rome-reserve"), campaign);
            const readAutosave = () => page.evaluate(id => window.ic2.saves.read(id, 0).text, campaign);
            const beforeEnd = await readAutosave();
            await page.getByRole("button", { name: /End turn/ }).click();
            const treaty = page.getByRole("region", { name: "Peace treaty", exact: true });
            const reply = treaty.getByRole("button", { name: answer, exact: true });
            await reply.waitFor({ timeout: 10000 });
            assert.ok(await treaty.getByText(/^After defeating you in battle Etruscans /).isVisible());
            assert.ok(await treaty.getByText("An honourable peace with no reparations or penalties", { exact: true }).isVisible());
            await page.getByRole("button", { name: "Save", exact: true }).click();
            await page.getByText(/Answer the pending peace treaty offer.*before saving/).waitFor();
            assert.equal(await readAutosave(), beforeEnd, "an unanswered offer leaves the previous autosave intact");
            await reply.click();
            await reply.waitFor({ state: "hidden" });
            await page.waitForFunction(id => window.ic2.saves.read(id, 0)?.summary.turn === 1, campaign, { timeout: 10000 });
            const answered = await readAutosave();
            assert.equal(JSON.parse(answered).save.state.relations.matrix[rome][etruria], relation);

            await reloadToStart(page);
            await page.getByRole("button", { name: /^Continue · Rome · Turn 1 / }).click();
            await page.getByRole("button", { name: "Save", exact: true }).click();
            await page.getByText("Saved in this browser.", { exact: true }).waitFor();
            assert.equal(await page.evaluate(id => window.ic2.saves.read(id, 1).text, campaign), answered,
                "Continue restores the exact state after answering the peace offer");
        } finally {
            await page.close();
        }
    }
    console.log("Peace offers block saving until answered, then either reply autosaves and survives Continue.");
}

async function checkTacticalHandoff(openingSave) {
    for (const entry of ["map", "AI turn"]) {
        const page = await browser.newPage({ viewport: { width: 1440, height: 900 }, reducedMotion: "reduce" });
        const errors = [];
        page.on("pageerror", error => errors.push(error.message));
        try {
            const button = name => page.getByRole("button", { name, exact: true });
            await openItaly(page);
            await button("Begin").click();
            await button("Menu").click();
            const mode = page.getByLabel("Human field battles");
            assert.equal(await mode.inputValue(), "Tactical");
            await page.getByLabel("Import save file").setInputFiles({
                name: "before-field-battle.json",
                mimeType: "application/json",
                buffer: Buffer.from(JSON.stringify(threatenedRome(openingSave)))
            });
            await page.getByText("Saved game imported.", { exact: true }).waitFor();
            await page.waitForFunction(() => JSON.parse(window.ic2.saves.read("italy-500bc", 0).text)
                .save.state.armies.some(army => army.id === "rome-reserve"));
            const readAutosave = () => page.evaluate(() => window.ic2.saves.read("italy-500bc", 0).text);
            const before = await readAutosave();
            if (entry === "map") {
                await selectTacticalTarget(page);
                await page.getByText("You will command the field battle.", { exact: true }).waitFor();
                await button("Menu").click();
                await mode.selectOption("Instant");
                await button("Close menu").click();
                await page.getByText("The battle resolves immediately.", { exact: true }).waitFor();
                await button("Menu").click();
                await mode.selectOption("Tactical");
                await button("Close menu").click();
            }
            const camera = await readCamera(page);
            if (entry === "map")
                await button("Attack Etruscans").click();
            else
                await page.getByRole("button", { name: /End turn/ }).click();

            const battle = page.getByRole("dialog", { name: "Tactical battle" });
            await battle.getByRole("grid", { name: "Battlefield" }).waitFor();
            await checkBattleMap(page, camera);
            assert.equal(await readAutosave(), before, "the current autosave survives an open battle");
            if (entry === "AI turn") {
                await battle.getByRole("button", { name: "Save and load", exact: true }).click();
                const menu = page.getByRole("dialog", { name: "Save and load" });
                await menu.getByRole("button", { name: "Save slot 1", exact: true }).click();
                await menu.getByText(/Finish the battle first: the turn is in progress/).waitFor();
                assert.equal(await page.evaluate(() => window.ic2.saves.read("italy-500bc", 1)), null);
                await menu.getByRole("button", { name: "Close menu", exact: true }).click();
            }
            await battle.getByRole("button", { name: "Surrender", exact: true }).click();
            await battle.getByRole("button", { name: "Confirm surrender", exact: true }).click();
            await battle.getByRole("heading", { name: "Battle ended", exact: true }).waitFor();
            const romeLosses = battle.getByRole("table", { name: "Rome" }).getByRole("row", { name: /^Total / });
            const troopCounts = (await romeLosses.getByRole("cell").allTextContents()).map(text => Number(text.replace(/[^0-9]/g, "")));
            assert.deepEqual(troopCounts, [1000, 0, 1000]);
            await battle.getByRole("button", { name: /^Exchange log/ }).click();
            assert.ok(await battle.getByText("Rome surrendered.", { exact: true }).isVisible());
            assert.equal(await readAutosave(), before, "the result must be acknowledged before autosave");
            if (entry === "map") {
                await battle.getByRole("button", { name: "Undo", exact: true }).click();
                await battle.getByRole("grid", { name: "Battlefield" }).waitFor();
                assert.equal(await battle.getByText("Rome surrendered.", { exact: true }).count(), 0);
                await battle.getByRole("button", { name: "Surrender", exact: true }).click();
                await battle.getByRole("button", { name: "Confirm surrender", exact: true }).click();
                await battle.getByRole("heading", { name: "Battle ended", exact: true }).waitFor();
            }
            await battle.getByRole("button", { name: "Continue", exact: true }).click();
            await battle.waitFor({ state: "hidden" });
            await page.getByRole("heading", { name: entry === "map" ? "Turn 0 report" : "Turn 1 report" }).waitFor();
            assert.equal(await page.getByLabel("Report history").locator("option").count(), 1);
            assert.deepEqual(await readCamera(page), camera, "the battle returns to the same camera");

            const peace = button("Decline peace");
            const peaceOffered = await peace.isVisible();
            if (peaceOffered)
                await peace.click();
            if (entry === "AI turn") {
                await page.waitForFunction(() => window.ic2.saves.read("italy-500bc", 0)?.summary.turn === 1);
                if (nativeTactical) {
                    const orders = ["end", "battle surrender yes"];
                    if (peaceOffered)
                        orders.push("peace-no");
                    nativeTactical("ai-interruption", before, orders, await readAutosave());
                }
            } else
                assert.equal(await readAutosave(), before, "a map battle does not create a turn-start autosave");
            assert.deepEqual(errors, []);
        } finally {
            await page.close();
        }
    }
    console.log("Tactical field battles open from the map and AI turns, preserve the camera, and delay autosave until the AI lap returns.");
}

async function checkOpeningTacticalReport() {
    const page = await browser.newPage({ viewport: { width: 1440, height: 900 }, reducedMotion: "reduce" });
    try {
        // The Samnites complete their turn, then the Etruscans attack before Rome's first turn.
        await page.route("**/data/rulesets/italy-500bc.json", async route => {
            const ruleset = await (await route.fetch()).json();
            ruleset.flags.newGameTurnOrder = "fixed";
            await route.fulfill({ json: ruleset });
        });
        await page.route("**/data/worlds/italy-500bc.json", async route => {
            const world = await (await route.fetch()).json();
            const openingOrder = ["samnites", "etruria", "rome"];
            world.turnOrder = [...openingOrder, ...world.turnOrder.filter(nation => !openingOrder.includes(nation))];
            const roman = world.startingArmies.find(army => army.id === "army-rome");
            const etruscan = world.startingArmies.find(army => army.id === "army-etruria");
            world.startingArmies.push({ ...roman, id: "rome-reserve", morale: 100,
                units: [{ ...roman.units[0], troops: 350000 }] });
            Object.assign(roman, { x: 101, y: 105, units: [{ ...roman.units[0], troops: 1000 }] });
            Object.assign(etruscan, { x: 102, y: 105, morale: 100 });
            await route.fulfill({ json: world });
        });

        const battle = page.getByRole("dialog", { name: "Tactical battle" });
        const autosave = () => page.evaluate(() => window.ic2.saves.read("italy-500bc", 0));
        await openItaly(page);
        await page.getByRole("button", { name: "Begin", exact: true }).click();
        await battle.getByRole("heading", { level: 1, name: /Etruscans.*Rome/ }).waitFor();
        await battle.getByRole("grid", { name: "Battlefield" }).waitFor();
        assert.equal(await autosave(), null, "Rome's first turn has not started");
        assert.equal(await page.getByLabel("Report history").count(), 0);

        await battle.getByRole("button", { name: "Surrender", exact: true }).click();
        await battle.getByRole("button", { name: "Confirm surrender", exact: true }).click();
        await battle.getByRole("heading", { name: "Battle ended", exact: true }).waitFor();
        assert.equal(await autosave(), null, "the opening battle is still awaiting acknowledgment");
        await battle.getByRole("button", { name: "Continue", exact: true }).click();

        await page.getByRole("heading", { name: "Turn 0 report", exact: true }).waitFor();
        const reports = page.getByLabel("Report history").locator("option");
        assert.deepEqual(await reports.allTextContents(), ["Turn 0 · Campaign opening"]);
        const events = page.locator(".report-events");
        assert.equal(await events.getByText(/Turn decided · Nation Id samnites · Commands Issued/).count(), 1,
            "the completed AI turn from before the battle appears once in the opening report");
        await events.getByText("Etruscans destroys army of Rome.", { exact: true }).waitFor();
        const peace = page.getByRole("button", { name: "Decline peace", exact: true });
        if (await peace.isVisible())
            await peace.click();
        await page.waitForFunction(() => window.ic2.saves.read("italy-500bc", 0)?.summary.turn === 0);
    } finally {
        await page.close();
    }
    console.log("The campaign opening report includes the AI turn before the tactical battle and the battle outcome.");
}

async function checkTacticalLapOutcomes(openingSave) {
    for (const seatFalls of [false, true]) {
        const fixture = seatFalls ? threatenedRome(openingSave) : romeThreatenedOnTwoFronts(openingSave);
        if (seatFalls) {
            // Ready to play at import, but a field defeat drops Rome below the deposition threshold.
            fixture.save.state.nations.find(nation => nation.id === "rome").unity = 410;
        }
        const page = await browser.newPage({ viewport: { width: 1440, height: 900 }, reducedMotion: "reduce" });
        const errors = [];
        page.on("pageerror", error => errors.push(error.message));
        try {
            const button = name => page.getByRole("button", { name, exact: true });
            const battle = page.getByRole("dialog", { name: "Tactical battle" });
            const result = page.getByRole("region", { name: "Game result" });
            const readAutosave = () => page.evaluate(() => window.ic2.saves.read("italy-500bc", 0).text);
            await openItaly(page);
            await button("Begin").click();
            await button("Menu").click();
            await page.getByLabel("Import save file").setInputFiles({
                name: seatFalls ? "tactical-seat-fall.json" : "two-battles.json",
                mimeType: "application/json",
                buffer: Buffer.from(JSON.stringify(fixture))
            });
            await page.getByText("Saved game imported.", { exact: true }).waitFor();
            await page.waitForFunction(() => JSON.parse(window.ic2.saves.read("italy-500bc", 0).text)
                .save.state.armies.some(army => army.id === "rome-reserve"));
            const before = await readAutosave();
            await page.getByRole("button", { name: /End turn/ }).click();
            const opponents = seatFalls ? ["Etruscans"] : ["Etruscans", "Samnites"];
            for (const opponent of opponents) {
                await battle.getByRole("grid", { name: "Battlefield" }).waitFor();
                await battle.getByRole("heading", { level: 1, name: new RegExp(opponent) }).waitFor();
                assert.equal(await page.getByLabel("Report history").count(), 0, "the lap is still in progress");
                assert.equal(await readAutosave(), before, "no new autosave during the lap");
                await battle.getByRole("button", { name: "Surrender", exact: true }).click();
                await battle.getByRole("button", { name: "Confirm surrender", exact: true }).click();
                await battle.getByRole("heading", { name: "Battle ended", exact: true }).waitFor();
                assert.equal(await result.isVisible(), false, "the tactical result comes before the campaign outcome");
                assert.equal(await readAutosave(), before, "no new autosave before acknowledging a result");
                await battle.getByRole("button", { name: "Continue", exact: true }).click();
            }
            await battle.waitFor({ state: "hidden" });
            await page.getByRole("heading", { name: "Turn 1 report", exact: true }).waitFor();
            assert.equal(await page.getByLabel("Report history").locator("option").count(), 1);
            for (const opponent of opponents)
                await page.locator(".report-events").getByText(`${opponent} destroys army of Rome.`, { exact: true }).waitFor();
            if (seatFalls) {
                await result.getByRole("heading", { name: "Campaign ended", exact: true }).waitFor();
                await result.getByText(/Your unpopularity has forced the army to overthrow you/).waitFor();
                assert.equal(await readAutosave(), before, "a fallen seat has no new turn to autosave");
                await reloadToStart(page);
                await page.getByRole("button", { name: /^Continue / }).click();
                await page.getByText("Saved campaign reloaded.", { exact: true }).waitFor();
                assert.equal(await result.count(), 0, "the previous autosave resumes the campaign from before the fall");
                await page.getByRole("button", { name: /End turn/ }).waitFor();
            } else {
                const peace = button("Decline peace");
                if (await peace.isVisible())
                    await peace.click();
                await page.waitForFunction(() => window.ic2.saves.read("italy-500bc", 0)?.summary.turn === 1);
                const after = JSON.parse(await readAutosave()).save.state;
                assert.ok(!after.armies.some(army => army.id === "army-rome" || army.id === "rome-2"),
                    "both surrendered armies are gone from the new turn-start save");
            }
            assert.deepEqual(errors, []);
        } finally {
            await page.close();
        }
    }
    console.log("Two battles in one AI lap reach one report and autosave. A tactical defeat can also end the campaign after acknowledgment, and the previous autosave resumes.");
}

async function checkTacticalSaves() {
    for (const exact of [false, true]) {
        const page = await browser.newPage({ viewport: { width: 1440, height: 900 }, reducedMotion: "reduce" });
        try {
            if (exact) {
                const improved = readFileSync(new URL("../data/rulesets/improved.json", import.meta.url), "utf8");
                await page.route("**/data/rulesets/italy-500bc.json", route =>
                    route.fulfill({ contentType: "application/json", body: improved }));
                await page.route("**/data/scenarios/italy-500bc.json", async route => {
                    const response = await route.fetch();
                    const scenario = await response.json();
                    scenario.rulesetId = "improved";
                    await route.fulfill({ response, json: scenario });
                });
            }
            const button = name => page.getByRole("button", { name, exact: true });
            const menu = page.getByRole("dialog", { name: "Save and load" });
            const board = page.getByRole("grid", { name: "Battlefield" });
            const battle = page.getByRole("dialog", { name: "Tactical battle" });
            const openBattleMenu = () => battle.getByRole("button", { name: "Save and load", exact: true }).click();
            const readSlot = slot => page.evaluate(index => window.ic2.saves.read("italy-500bc", index)?.text, slot);
            const importText = text => page.getByLabel("Import save file").setInputFiles({
                name: "tactical-save.json", mimeType: "application/json", buffer: Buffer.from(text)
            });
            const store = async slot => {
                const previous = await readSlot(slot);
                await menu.getByRole("button", { name: `Save slot ${slot}`, exact: true }).click();
                await menu.getByText("Saved in this browser.", { exact: true }).waitFor();
                await page.waitForFunction(({ index, before }) => {
                    const text = window.ic2.saves.read("italy-500bc", index)?.text;
                    return Boolean(text) && text !== before;
                }, { index: slot, before: previous });
                return readSlot(slot);
            };
            const closeMenu = () => menu.getByRole("button", { name: "Close menu", exact: true }).click();

            await openItaly(page);
            await button("Begin").click();
            await page.waitForFunction(() => window.ic2.saves.read("italy-500bc", 0)?.summary.turn === 0);
            const initial = await readSlot(0);
            assert.equal(JSON.parse(initial).save.rulesetId, exact ? "improved" : "italy-500bc");
            await button("Menu").click();
            await importText(JSON.stringify(threatenedRome(initial)));
            await page.getByText("Saved game imported.", { exact: true }).waitFor();
            await page.waitForFunction(() => JSON.parse(window.ic2.saves.read("italy-500bc", 0).text)
                .save.state.armies.some(army => army.id === "rome-reserve"));
            const autosave = await readSlot(0);
            await selectTacticalTarget(page);
            await button("Attack Etruscans").click();
            await board.waitFor();
            await openBattleMenu();
            await menu.getByLabel("Human field battles").selectOption("Instant");
            const openingCheckpoint = await store(1);
            assert.ok(JSON.parse(openingCheckpoint).save.battle.atHalfRoundStart);
            await closeMenu();
            await board.getByRole("button", { name: /Friendly:/ }).first().click();
            await board.getByRole("button", { name: "Column 14, row 3, empty", exact: true }).click();
            await battle.getByText(/placed at \(13,2\)/).waitFor();
            await openBattleMenu();

            let saved = openingCheckpoint;
            if (exact) {
                await menu.getByRole("button", { name: "Save slot 1", exact: true }).click();
                await menu.getByText(/Save at the start of a half-round/).waitFor();
                assert.equal(await readSlot(1), openingCheckpoint, "the refused save preserves the named slot");
                await menu.getByRole("button", { name: "Export save", exact: true }).click();
                await menu.getByText(/Could not export.*Save at the start of a half-round/).waitFor();
            } else {
                saved = await store(1);
                assert.equal(JSON.parse(saved).save.battle.atHalfRoundStart, false);
            }
            assert.equal(await readSlot(0), autosave, "battle orders and named saves preserve the turn-start autosave");

            await reloadToStart(page);
            await page.getByRole("button", { name: /^Continue · Rome · Turn 0 / }).click();
            await board.waitFor();
            await openBattleMenu();
            const reopened = await store(2);
            if (nativeTactical)
                nativeTactical(exact ? "improved-reopen" : "faithful-reopen", saved, [], reopened, "instant");
            if (exact) {
                assert.equal(reopened, saved, "Improved reopens exactly");
            } else {
                const snapshot = JSON.parse(reopened).save;
                const before = JSON.parse(saved).save;
                assert.equal(snapshot.battle.counter, before.battle.counter + 1, "Faithful reruns setup on reopen");
                assert.deepEqual(snapshot.state, before.state);
            }
            const downloading = page.waitForEvent("download");
            await menu.getByRole("button", { name: "Export save", exact: true }).click();
            const exported = readFileSync(await (await downloading).path(), "utf8");
            assert.equal(exported, reopened, "export uses the same native save");
            await menu.getByText("Saved game exported.", { exact: true }).waitFor();
            await importText(exported);
            await battle.getByText("Saved game imported.", { exact: true }).waitFor();
            await board.waitFor();
            assert.equal(await readSlot(0), autosave, "importing an open battle does not overwrite the autosave");
        } finally {
            await page.close();
        }
    }
    console.log("Faithful and Improved battle slots reopen under Instant, honor save restrictions, and round-trip native files.");
}

async function checkBattlePlayback(openingSave) {
    let reference;
    for (const mode of ["normal", "skip", "reduced"]) {
        const page = await browser.newPage({ viewport: { width: 1440, height: 900 },
            reducedMotion: mode === "reduced" ? "reduce" : "no-preference" });
        try {
            const button = name => page.getByRole("button", { name, exact: true });
            const battle = page.getByRole("dialog", { name: "Tactical battle" });
            const board = battle.getByRole("grid", { name: "Battlefield" });
            const menu = page.getByRole("dialog", { name: "Save and load" });
            await openItaly(page);
            await button("Begin").click();
            await button("Menu").click();
            const setPause = async (label, value) => {
                const input = menu.getByLabel(label);
                await input.fill(value);
                await input.press("Tab");
            };
            await setPause("Shot pause (seconds)", "0.75");
            await setPause("Attack pause (seconds)", "0.9");
            await page.getByLabel("Import save file").setInputFiles({
                name: "before-playback.json", mimeType: "application/json",
                buffer: Buffer.from(JSON.stringify(threatenedRome(openingSave)))
            });
            await page.getByText("Saved game imported.", { exact: true }).waitFor();
            await selectTacticalTarget(page);
            await button("Attack Etruscans").click();
            if (mode === "skip")
                await button("Skip playback").click();
            await battle.getByRole("button", { name: "Save and load", exact: true }).waitFor();
            await page.evaluate(() => {
                window.sawBattleTravel = false;
                const observer = new MutationObserver(() => {
                    if (document.querySelector(".tactical-pose")) {
                        window.sawBattleTravel = true;
                        observer.disconnect();
                    }
                });
                observer.observe(document.querySelector("#app"), { childList: true, subtree: true });
            });
            await board.getByRole("button", { name: /Friendly:/ }).first().click();
            await board.getByRole("button", { name: "Column 14, row 3, empty", exact: true }).click();
            if (mode === "skip")
                await button("Skip playback").click();
            await battle.getByText(/placed at \(13,2\)/).waitFor();
            if (mode === "normal")
                assert.equal(await page.evaluate(() => window.sawBattleTravel), true);
            if (mode === "reduced")
                assert.equal(await page.evaluate(() => window.sawBattleTravel), false);
            const cells = await board.getByRole("button").evaluateAll(items => items.map(item => item.getAttribute("aria-label")));
            await battle.getByRole("button", { name: "Save and load", exact: true }).click();
            assert.equal(await menu.getByLabel("Shot pause (seconds)").inputValue(), "0.75");
            assert.equal(await menu.getByLabel("Attack pause (seconds)").inputValue(), "0.9");
            await menu.getByRole("button", { name: "Save slot 1", exact: true }).click();
            await menu.getByText("Saved in this browser.", { exact: true }).waitFor();
            const saved = await page.evaluate(() => window.ic2.saves.read("italy-500bc", 1).text);
            await menu.getByRole("button", { name: "Close menu", exact: true }).click();
            await battle.getByRole("button", { name: "Surrender", exact: true }).click();
            await battle.getByRole("button", { name: "Confirm surrender", exact: true }).click();
            if (mode === "skip")
                await button("Skip playback").click();
            await battle.getByRole("heading", { name: "Battle ended", exact: true }).waitFor();
            await battle.getByRole("button", { name: /^Exchange log/ }).click();
            const exchanges = await battle.getByRole("region", { name: "Battle exchanges" }).getByRole("listitem").allTextContents();
            const outcome = { cells, saved, exchanges };
            if (reference)
                assert.deepEqual(outcome, reference, `${mode} uses the same board, save and exchange log`);
            else
                reference = outcome;

            await reloadToStart(page);
            await page.getByRole("button", { name: /^Continue · Rome · Turn 0 / }).click();
            await battle.getByRole("button", { name: "Save and load", exact: true }).click();
            assert.equal(await menu.getByLabel("Shot pause (seconds)").inputValue(), "0.75");
            assert.equal(await menu.getByLabel("Attack pause (seconds)").inputValue(), "0.9");
            assert.equal(await button("Skip playback").count(), 0, "restore does not replay the battle opening");
        } finally {
            await page.close();
        }
    }
    console.log("Normal playback, Skip and reduced motion agree on the live board, native save and final exchange log.");
}

async function checkBattleArt(openingSave) {
    const page = await browser.newPage({ viewport: { width: 1440, height: 900 }, reducedMotion: "reduce" });
    const screenshots = resolve("rendered/web-proof-screenshots");
    const schemes = ["parchment", "dark", "high-contrast", "slate"];
    mkdirSync(screenshots, { recursive: true });

    try {
        const fixture = threatenedRome(openingSave);
        const [rome, etruria] = ["army-rome", "army-etruria"].map(id => fixture.save.state.armies.find(army => army.id === id));
        rome.units = [{ ...rome.units[0], unitTypeId: "light_cavalry", troops: 6000, quality: 7 }];
        etruria.units = [{ ...etruria.units[0], unitTypeId: "light_infantry", troops: 6000 }];
        const button = name => page.getByRole("button", { name, exact: true });
        const battle = page.getByRole("dialog", { name: "Tactical battle" });
        const board = battle.getByRole("grid", { name: "Battlefield" });
        const menu = page.getByRole("dialog", { name: "Save and load" });
        const friendly = board.locator(".tactical-cell.friendly");
        const enemy = board.locator(".tactical-cell.enemy");
        const cell = (x, y) => board.getByRole("button", { name: new RegExp(`^Column ${x}, row ${y},`) });
        const position = async unit => {
            const label = await unit.getAttribute("aria-label");
            const [, x, y] = label.match(/^Column (\d+), row (\d+),/);
            return [Number(x), Number(y)];
        };
        const waitForSprites = () => page.waitForFunction(() => {
            const sprites = document.querySelectorAll(".tactical-grid img");
            return sprites.length === 2 && [...sprites].every(image => image.complete && image.naturalWidth === 32);
        });
        const capture = async (stage, requiresTarget) => {
            for (const scheme of schemes) {
                await battle.getByRole("button", { name: "Save and load", exact: true }).click();
                await menu.getByLabel("Colour scheme").selectOption(scheme);
                await menu.getByRole("button", { name: "Close menu", exact: true }).click();
                await page.waitForFunction(value => document.documentElement.dataset.scheme === value, scheme);
                await waitForSprites();
                assert.equal(await friendly.locator(".tactical-counter").evaluate(element => getComputedStyle(element).borderRadius), "50%");
                assert.equal(await enemy.locator(".tactical-counter").evaluate(element => getComputedStyle(element).borderRadius), "0px");
                assert.match(await friendly.evaluate(element => getComputedStyle(element.parentElement).backgroundImage), /battle\/ground\.bmp/);
                assert.match(await friendly.getAttribute("aria-label"), /selected/);
                if (requiresTarget) {
                    assert.match(await enemy.getAttribute("aria-label"), /target/);
                    const [x, y] = await position(friendly);
                    const [ex, ey] = await position(enemy);
                    // Enter the target by keyboard from the same row or column.
                    const from = x === ex ? friendly : cell(x, ey);
                    await from.press(x === ex ? (ey > y ? "ArrowDown" : "ArrowUp") : (ex > x ? "ArrowRight" : "ArrowLeft"));
                    await board.locator(".tactical-cell.target:focus-visible").waitFor();
                    const marker = await enemy.evaluate(element => {
                        const style = getComputedStyle(element);
                        const canvas = document.createElement("canvas");
                        canvas.width = canvas.height = 1;
                        const context = canvas.getContext("2d", { willReadFrequently: true });
                        const channels = color => {
                            context.clearRect(0, 0, 1, 1);
                            context.fillStyle = color;
                            context.fillRect(0, 0, 1, 1);
                            return [...context.getImageData(0, 0, 1, 1).data];
                        };
                        const rings = style.boxShadow === "none" ? [] : style.boxShadow.split(/,(?![^(]*\))/)
                            .map(layer => layer.match(/^(.*?)\s+(-?[\d.]+px)\s+(-?[\d.]+px)\s+(-?[\d.]+px)\s+(-?[\d.]+px)(\s+inset)?$/))
                            .filter(Boolean)
                            .map(([, color, , , , spread]) => ({ color: channels(color), spread: parseFloat(spread) }))
                            .filter(ring => ring.spread >= 2)
                            .map(ring => ring.color);
                        return {
                            style: style.outlineStyle, width: parseFloat(style.outlineWidth), outline: channels(style.outlineColor), rings };
                    });
                    assert.equal(marker.style, "dashed");
                    assert.ok(marker.width >= 2, "the target outline is at least two pixels wide");
                    assert.equal(marker.outline[3], 255, "the target outline is painted in an opaque colour");
                    assert.ok(marker.rings.some(ring => ring[3] === 255 && ring.some((channel, index) => channel !== marker.outline[index])),
                        "the keyboard focus ring is painted in an opaque colour of its own");
                }
                await page.screenshot({ path: resolve(screenshots, `battle-${stage}-${scheme}.png`) });
            }
        };

        await openItaly(page);
        await button("Begin").click();
        await button("Menu").click();
        await page.getByLabel("Import save file").setInputFiles({
            name: "battle-art.json", mimeType: "application/json", buffer: Buffer.from(JSON.stringify(fixture))
        });
        await page.getByText("Saved game imported.", { exact: true }).waitFor();
        await selectTacticalTarget(page);
        await button("Attack Etruscans").click();
        await waitForSprites();
        await friendly.click();
        const [defenderColumn] = await position(enemy);
        await cell(defenderColumn, 3).click();
        await battle.getByText(/placed at/).waitFor();
        await capture("placement", false);

        await battle.getByRole("button", { name: "End half-round", exact: true }).click();
        let targeted = false;
        for (let round = 0; round < 6 && !targeted; round++) {
            await friendly.click();
            const [x, y] = await position(friendly);
            const [ex, ey] = await position(enemy);
            const moves = Number((await battle.getByText(/^Moves: \d+$/).textContent()).split(":")[1]);
            const gap = Math.max(Math.abs(ex - x), Math.abs(ey - y));
            const approach = Math.min(gap - 1, moves - 1);
            if (approach > 0) {
                const advance = (start, end) => start + Math.sign(end - start) * Math.min(Math.abs(end - start), approach);
                await cell(advance(x, ex), advance(y, ey)).click();
                await battle.getByText(/moved to|refused:/i).waitFor();
            }
            const [afterX, afterY] = await position(friendly);
            if (Math.max(Math.abs(ex - afterX), Math.abs(ey - afterY)) === 1) {
                await enemy.click();
                targeted = (await enemy.getAttribute("aria-label")).includes(", target");
            }
            if (!targeted)
                await battle.getByRole("button", { name: "End half-round", exact: true }).click();
        }
        assert.ok(targeted, "the art fixture reached a legal melee target");
        await capture("melee-target", true);
    } finally {
        await page.close();
    }
    console.log("Authored counters, selection and the keyboard-focused melee target passed across all four colour schemes.");
}

async function compareBalanceSheet(page, reference) {
    const fields = [
        ["taxes", "Tax income"], ["tribute", "Tax base quarter share"], ["trade", "Trade income"], ["income", "Income total"],
        ["administration", "City and wealth upkeep"], ["fleets", "Ship upkeep"], ["recruits", "Recruitment slot upkeep"],
        ["regulars", "Regulars' upkeep"], ["mercenaries", "Mercenaries' pay"], ["expenditure", "Expenditure total"],
        ["treasury", "Treasury"], ["debt", "Debt limit"]
    ];
    const lines = normalizeLines(reference).split("\n");
    for (const [key, label] of fields) {
        const line = lines.find(line => line.startsWith(`  ${label}:`) || line.startsWith(`  ${label} (`));
        assert.ok(line, `desktop reference contains ${label}`);
        const expected = Number(line.slice(line.lastIndexOf(":") + 1));
        const displayed = await page.locator(`[data-fact="balance.${key}"] dd`).textContent();
        assert.equal(Number(displayed.replaceAll(",", "")), expected, `browser and desktop agree on ${label}`);
    }
    console.log("All 12 balance-sheet figures match the desktop reference.");
}

async function checkNationStatus(page, state, openingCamera) {
    const button = name => page.getByRole("button", { name, exact: true });
    const fact = (panel, key) => panel.locator(`[data-nation-fact="${key}"] dd`);
    const nationStatus = page.getByText("Nation status", { exact: true });
    await nationStatus.click();
    const own = page.getByLabel("Rome status", { exact: true });
    await own.waitFor();
    const rome = state.nations.find(nation => nation.id === "rome");
    assert.equal(await fact(own, "treasury").textContent(), `${rome.treasury.toLocaleString("en-US")} talents`);
    assert.equal(await fact(own, "mobilized").textContent(), `${rome.mobilizedPercent}%`);
    await button("Show capital of Rome").waitFor();
    await page.getByText("Regiments in training", { exact: true }).waitFor();
    await nationStatus.click();

    const etruscans = page.getByRole("button", { name: /^Etruscans ·/ });
    await etruscans.click();
    const diplomacy = page.getByRole("region", { name: "Diplomacy" });
    const rival = diplomacy.getByLabel("Etruscans status", { exact: true });
    await rival.waitFor();
    const etruria = state.nations.find(nation => nation.id === "etruria");
    const capital = state.cities.find(city => city.id === etruria.capitalCityId);
    assert.equal(await fact(rival, "capital").textContent(), capital.name);
    assert.equal(await fact(rival, "tax_rate").textContent(), `${etruria.taxRatePercent}%`);
    assert.equal(await fact(rival, "cities").textContent(), String(state.cities.filter(city => city.owner === etruria.id).length));
    assert.equal(await fact(rival, "treasury").count() + await fact(rival, "mobilized").count(), 0);
    assert.equal(await diplomacy.getByText("Regiments in training", { exact: true }).count(), 0);
    assert.deepEqual(await readCamera(page), openingCamera, "opening a nation keeps the camera in place");
    await button("Show capital of Etruscans").click();
    await page.waitForFunction(({ x, y }) => {
        const camera = window.ic2Map.readCamera(document.querySelector(".map-viewport"));
        return camera.x === x + .5 && camera.y === y + .5;
    }, capital);
    await button("Previous view").click();
    assert.deepEqual(await readCamera(page), openingCamera, "capital jumps are reversible using Previous view");
    await etruscans.click();
    await diplomacy.waitFor({ state: "detached" });
    assert.ok(await button("Undo").isDisabled());
    console.log("Nation facts preserve desktop visibility and capital links preserve camera history.");
}

async function checkStartScreenLoad(openingSave) {
    const page = await newInstantPage();
    const errors = [];
        page.on("pageerror", error => errors.push(error.message));
        try {
            await page.goto(url);
        const start = page.getByRole("heading", { name: "Choose a campaign", exact: true });
        await start.waitFor({ timeout: 60000 });
        const italy = page.locator(".campaign-card").filter({ has: page.getByText("Italy, 500 BC", { exact: true }) });
        const classical = page.locator(".campaign-card").filter({ has: page.getByText("Classical Mediterranean, 270 BC", { exact: true }) });
        const begin = page.getByRole("button", { name: "Begin", exact: true });
        const load = page.getByRole("button", { name: "Load a saved game", exact: true });
        const dialog = page.getByRole("dialog", { name: "Load a saved game" });
        const realm = page.getByRole("heading", { name: "Realm", exact: true });
        const group = title => dialog.locator(".save-group").filter({ has: page.getByRole("heading", { name: title, exact: true }) });
        const quit = async () => {
            await page.getByRole("button", { name: "Menu", exact: true }).click();
            await page.getByRole("button", { name: "Quit to campaign start" }).click();
            await start.waitFor();
        };

        await load.click();
        await dialog.getByText("This browser holds no saved game yet.", { exact: true }).waitFor();
        await page.keyboard.press("Escape");
        await dialog.waitFor({ state: "hidden" });
        await page.waitForFunction(() => document.activeElement?.getAttribute("data-save") === "open",
            null, { timeout: 5000 });

        // Two campaigns' saves: Italy's slot 1 holds the opening save, and a new Classical game writes its autosave.
        await page.evaluate(text => window.ic2.saves.put({
            summary: { campaign: "italy-500bc", slot: 1, name: "Opening", nation: "Rome", turn: 0, year: 500, battle: false },
            text, preferences: null
        }), openingSave);
        await classical.click();
        await begin.click();
        await realm.waitFor();
        await page.waitForFunction(() => window.ic2.saves.read("mediterranean-270bc", 0)?.summary.turn === 0);
        const classicalSave = await page.evaluate(() => window.ic2.saves.read("mediterranean-270bc", 0).text);
        await quit();

        // The panel lists both campaigns in the catalog's order (#2174: the desktop Classical world first,
        // the Italy campaigns last), and the other campaign's save opens although its card is selected.
        await italy.click();
        await load.click();
        await dialog.waitFor();
        assert.deepEqual(await dialog.locator("h3").allTextContents(), ["Classical Mediterranean, 270 BC", "Italy, 500 BC"]);
        assert.equal(await group("Italy, 500 BC").getByRole("button", { name: "Load slot 1" }).count(), 1);
        assert.match(await group("Italy, 500 BC").textContent(), /Opening\s*Rome · Turn 0 · 500 BC/);
        assert.equal(await group("Classical Mediterranean, 270 BC").getByRole("button", { name: "Load slot 1" }).count(), 0,
            "an empty slot is not listed");
        await group("Classical Mediterranean, 270 BC").getByRole("button", { name: "Load autosave" }).click();
        await page.getByText("Saved campaign reloaded.", { exact: true }).waitFor();
        await realm.waitFor();
        assert.equal(await page.locator(".campaign-title").textContent(), "Classical Mediterranean, 270 BC");
        assert.equal(await page.evaluate(() => window.ic2.saves.read("mediterranean-270bc", 0).text), classicalSave);
        assert.equal(await page.evaluate(() => window.ic2.saves.read("mediterranean-270bc", 1)), null,
            "loading a save starts no new game");

        // A file import takes the campaign from the file, not from the selected card.
        await quit();
        await classical.click();
        await load.click();
        await dialog.getByLabel("Import save file").setInputFiles({
            name: "opening.json", mimeType: "application/json", buffer: Buffer.from(openingSave)
        });
        await page.getByText("Saved game imported.", { exact: true }).waitFor();
        await realm.waitFor();
        assert.equal(await page.locator(".campaign-title").textContent(), "Italy, 500 BC",
            "the file decides the campaign");
        await page.getByRole("button", { name: "Save", exact: true }).click();
        await page.getByText("Saved in this browser.", { exact: true }).waitFor();
        assert.equal(await page.evaluate(() => window.ic2.saves.read("italy-500bc", 1).text), openingSave);

        await quit();
        await load.click();
        const unknown = JSON.parse(openingSave);
        unknown.save.scenarioId = "unknown-campaign";
        await dialog.getByLabel("Import save file").setInputFiles({
            name: "unknown.json", mimeType: "application/json", buffer: Buffer.from(JSON.stringify(unknown))
        });
        await dialog.getByText(/which this build does not offer/).waitFor();
        assert.ok(await dialog.isVisible(), "a refused import leaves the dialog open");
        await page.keyboard.press("Escape");
        await dialog.waitFor({ state: "hidden" });
        assert.deepEqual(errors, []);
        console.log("The start screen loads any campaign's save and imports a file without starting a new game.");
    } finally {
        await page.close();
    }
}

// #2169: the browser plays the desktop's ten authored sound cues, through the desktop's own cue lists.
async function checkSound() {
    const page = await newInstantPage();
    const errors = [];
    page.on("pageerror", error => errors.push(error.message));
    try {
        await openItaly(page);
        await page.getByRole("button", { name: "Begin", exact: true }).click();
        await page.getByRole("heading", { name: "Realm", exact: true }).waitFor();

        const served = await page.evaluate(async () => Promise.all(
            ["unit_move", "fleet_move", "battle", "battle_arrows", "battle_javelin", "battle_melee",
                "city_captured", "siege_failed", "fleet_sunk", "nation_conquered"].map(async name => {
                const response = await fetch(`sfx/${name}.wav`);
                const bytes = new Uint8Array(await response.arrayBuffer());
                return {
                    name, status: response.status, type: response.headers.get("content-type"),
                    header: String.fromCharCode(...bytes.subarray(0, 4)) + String.fromCharCode(...bytes.subarray(8, 12))
                };
            })));
        for (const file of served) {
            assert.equal(file.status, 200, `${file.name}.wav is served`);
            assert.match(file.type, /^audio\/(wav|x-wav|wave|vnd\.wave)/, `${file.name}.wav is served as audio`);
            assert.equal(file.header, "RIFFWAVE", `${file.name}.wav is a RIFF WAVE file`);
        }

        // The opening lap's computer attack on Rome sounds the battle cue; a computer-owned move stays silent.
        // Under Instant the opening lap is published by the first submission, so the check ends the turn.
        await page.evaluate(() => window.ic2Sound.clear());
        await page.getByRole("button", { name: /End turn/ }).click();
        await page.waitForFunction(() => window.ic2Sound.log().some(([key, what]) => key === "sfx.battle" && what === "ended"),
            null, { timeout: 30000 });
        const opening = await page.evaluate(() => window.ic2Sound.log());
        assert.ok(!opening.some(([key]) => key === "sfx.unit_move" || key === "sfx.fleet_move"),
            "a computer-owned army or fleet makes no step sound");

        // Steps queue one after another and a second cue for a playing key is dropped, never restarted.
        await page.evaluate(() => {
            window.ic2Sound.clear();
            window.ic2Sound.play(["sfx.unit_move", "sfx.unit_move", "sfx.unit_move", "sfx.city_captured", "sfx.city_captured"]);
        });
        await page.waitForFunction(() => {
            const log = window.ic2Sound.log();
            return log.filter(([key, what]) => key === "sfx.unit_move" && what === "ended").length === 3 &&
                log.filter(([key, what]) => key === "sfx.city_captured" && what === "ended").length === 1;
        }, null, { timeout: 20000 });
        const played = await page.evaluate(() => window.ic2Sound.log());
        assert.deepEqual(played.filter(([key]) => key === "sfx.unit_move").map(([, what]) => what),
            ["started", "ended", "started", "ended", "started", "ended"], "steps play one at a time");
        assert.deepEqual(played.filter(([key]) => key === "sfx.city_captured").map(([, what]) => what),
            ["started", "ended"], "the second cue for a playing key is dropped");

        // The preference lives in the menu and survives a reload.
        const menu = page.getByRole("dialog", { name: "Save and load" });
        await page.getByRole("button", { name: "Menu", exact: true }).click();
        await menu.locator("#sound").selectOption("Off");
        await page.evaluate(() => {
            window.ic2Sound.clear();
            window.ic2Sound.play(["sfx.battle"]);
        });
        await page.waitForTimeout(500);
        assert.deepEqual(await page.evaluate(() => window.ic2Sound.log()), [], "sound off plays nothing");
        await page.reload();
        await page.getByRole("heading", { name: "Choose a campaign", exact: true }).waitFor({ timeout: 60000 });
        assert.equal(await page.evaluate(() => window.ic2Sound.enabled()), false, "sound off survives a reload");
        await page.locator(".campaign-card").filter({ has: page.getByText("Italy, 500 BC", { exact: true }) }).click();
        await page.getByRole("button", { name: "Begin", exact: true }).click();
        await page.getByRole("heading", { name: "Realm", exact: true }).waitFor();
        await page.getByRole("button", { name: "Menu", exact: true }).click();
        assert.equal(await menu.locator("#sound").inputValue(), "Off");
        await menu.locator("#sound").selectOption("On");
        await page.evaluate(() => {
            window.ic2Sound.clear();
            window.ic2Sound.play(["sfx.battle"]);
        });
        await page.waitForFunction(() => window.ic2Sound.log().some(([, what]) => what === "ended"), null, { timeout: 20000 });
        assert.deepEqual(errors, []);
        console.log("The ten authored cues are served, the desktop's cue list drives them, and the Sound setting holds.");
    } finally {
        await page.close();
    }
}
