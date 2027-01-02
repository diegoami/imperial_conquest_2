import assert from "node:assert/strict";
import { execFileSync } from "node:child_process";
import { performance } from "node:perf_hooks";
import { mkdirSync, writeFileSync } from "node:fs";
import { createRequire } from "node:module";
import { resolve } from "node:path";
import { setTimeout as delay } from "node:timers/promises";
import { threatenedRome, selectTacticalTarget } from "../scripts/check-web-tactical-fixture.mjs";

const [modules, baselineApk, testApk, evidence] = process.argv.slice(2);
if (!modules || !baselineApk || !testApk || !evidence)
    throw new Error("Usage: node android/check-emulator.mjs <modules> <baseline-apk> <test-apk> <evidence>");
const { _android } = createRequire(resolve(modules, "package.json"))("playwright");
mkdirSync(evidence, { recursive: true });

const app = "io.github.diegoami.openimperialconquest";
const adb = (...args) => execFileSync("adb", args, { encoding: "utf8", timeout: 90000 }).trim();
const devices = await _android.devices();
const device = process.env.ANDROID_SERIAL
    ? devices.find(device => device.serial() === process.env.ANDROID_SERIAL)
    : devices.length === 1 ? devices[0] : null;
const metrics = {};
const pageErrors = [];
const appActivity = app + "/.GameActivity";
const button = (page, name) => page.getByRole("button", { name, exact: true });
const selectCampaign = (page, id) => page.locator(`[data-campaign-thumbnail="${id}"]`).locator("..").click();
const savedText = (page, id, slot = 0) => page.evaluate(async ({ id, slot }) =>
    (await ic2.saves.read(id, slot))?.text, { id, slot });
const camera = page => page.locator(".map-viewport").evaluate(canvas => ic2Map.readCamera(canvas));
assert.ok(device, "Select a single booted emulator with ANDROID_SERIAL.");
assert.ok(device.serial().startsWith("emulator-"), "This test clears app data. Use an emulator.");
async function connect() {
    const pid = adb("shell", "pidof", app);
    const webView = await device.webView({ socketName: "webview_devtools_remote_" + pid }, { timeout: 90000 });
    const page = await webView.page();
    currentPage = page;
    page.setDefaultTimeout(90000);
    page.on("pageerror", error => pageErrors.push(error.message));
    return page;
}
adb("shell", "cmd", "connectivity", "airplane-mode", "enable");
adb("shell", "svc", "wifi", "disable");
assert.equal(adb("shell", "settings", "get", "global", "airplane_mode_on"), "1");
adb("shell", "wm", "user-rotation", "lock", "0");
adb("shell", "wm", "size", "720x1560");
adb("shell", "wm", "density", "320");
console.log(adb("install", "-r", "-d", baselineApk));
assert.equal(adb("shell", "pm", "clear", app), "Success");
console.log(adb("shell", "dumpsys", "webviewupdate"));
const start = performance.now();
console.log(adb("shell", "am", "start", "-W", "-n", appActivity));
let currentPage;
try {
    let page = await connect();
    await page.getByRole("button", { name: "Begin", exact: true }).waitFor({ timeout: 180000 });
    metrics.coldLaunchMs = Math.round(performance.now() - start);
    metrics.phone = await dimensions(page);
    metrics.userAgent = await page.evaluate(() => navigator.userAgent);
    console.log("Cold launch to chooser", metrics.coldLaunchMs, "ms", metrics.phone, metrics.userAgent);
    assert.equal(await page.locator(".campaign-card").count(), 20);
    const wasmAndTypes = await page.evaluate(async () => {
        const entry = performance.getEntriesByType("resource").find(r => /dotnet\.native\..*\.wasm/.test(r.name));
        if (!entry) throw new Error("The .NET native WASM request was not observed.");
        const result = await fetch(entry.name);
        const types = Object.fromEntries(await Promise.all(
            ["app.css", "app.js", "data/campaign-catalog.json", "battle/ground.bmp", "sfx/battle.wav", "fonts/Cinzel.ttf"]
                .map(async path => [path, (await fetch(path)).headers.get("Content-Type")])
        ));
        const wasm = await WebAssembly.compileStreaming(result.clone());
        return { wasm: wasm instanceof WebAssembly.Module, type: result.headers.get("Content-Type"), types, secure: isSecureContext };
    });
    assert(wasmAndTypes.secure && wasmAndTypes.wasm);
    assert.match(wasmAndTypes.type, /^application\/wasm/);
    assert.match(wasmAndTypes.types["app.css"], /^text\/css/);
    assert.match(wasmAndTypes.types["app.js"], /^text\/javascript/);
    assert.match(wasmAndTypes.types["data/campaign-catalog.json"], /^application\/json/);
    assert.match(wasmAndTypes.types["battle/ground.bmp"], /^image\/bmp/);
    assert.match(wasmAndTypes.types["sfx/battle.wav"], /^audio\/wav/);
    assert.match(wasmAndTypes.types["fonts/Cinzel.ttf"], /^font\/ttf/);
    assert.equal(await page.evaluate(async () => (await fetch("/outside-assets")).status), 403);
    console.log("Local assets", wasmAndTypes);
    await selectCampaign(page, "italy-500bc");
    const opening = performance.now();
    await page.getByRole("button", { name: "Begin", exact: true }).click();
    await page.getByRole("heading", { name: "Realm", exact: true }).waitFor();
    await page.waitForFunction(async () => !!await ic2.saves.read("italy-500bc", 0));
    await waitForMapPaint(page);
    metrics.italyOpeningMs = Math.round(performance.now() - opening);
    captureDisplay("phone-campaign.png");
    const saved = await page.evaluate(async () => (await ic2.saves.read("italy-500bc", 0)).text);
    console.log("Italy and autosave ms", Math.round(performance.now() - opening), "save bytes", saved.length);
    adb("shell", "am", "force-stop", app);
    adb("shell", "am", "start", "-W", "-n", appActivity);
    page = await connect();
    await page.getByRole("button", { name: /^Continue ·/ }).click({ timeout: 180000 });
    await page.getByText("Saved campaign reloaded.", { exact: true }).waitFor();
    assert.equal(await page.evaluate(async () => (await ic2.saves.read("italy-500bc", 0)).text), saved);
    console.log("Process-death reload passed.");
    console.log(adb("install", "-r", testApk));
    adb("shell", "am", "start", "-W", "-n", appActivity);
    page = await connect();
    await checkPickerBack(page);
    await page.getByRole("button", { name: /^Continue ·/ }).click({ timeout: 180000 });
    await page.getByText("Saved campaign reloaded.", { exact: true }).waitFor();
    assert.equal(await page.evaluate(async () => (await ic2.saves.read("italy-500bc", 0)).text), saved);
    console.log("In-place APK upgrade preserved the exact campaign save.");
    assert.ok(await page.evaluate(() => ic2.isAndroid()), "The native save bridge is available.");
    const failures = [];
    await check("phone-and-files", failures, () => checkPhoneAndFiles(page, saved));
    await check("tactical-and-recovery", failures, async () => checkTactical(await restartGame(), saved));
    await check("tablet-demo-and-catalog", failures, async () => checkTabletDemoAndCatalog(await restartGame()));
    assert.deepEqual(pageErrors, [], "WebView JavaScript errors");
    if (failures.length) throw new AggregateError(failures, "Android emulator checks failed");
} catch (error) {
    await reportFailure("emulator");
    throw error;
} finally {
    writeFileSync(resolve(evidence, "metrics.json"), JSON.stringify(metrics, null, 2) + "\n");
    await device.close();
}

async function check(name, failures, run) {
    try {
        await run();
    } catch (error) {
        console.error(name, error);
        failures.push(error);
        await reportFailure(name);
    }
}

async function reportFailure(name) {
    if (!currentPage || currentPage.isClosed())
        return;
    try {
        captureDisplay(`failure-${name}.png`);
        const status = await currentPage.locator(".tactical-header, .start-screen > [role='status'], #result")
            .allTextContents({ timeout: 5000 });
        console.error("Game status", status.filter(Boolean).slice(0, 5), "JavaScript errors", pageErrors);
    } catch {
        // Preserve the original test error if the emulator or the activity has already exited.
    }
}

async function restartGame() {
    adb("shell", "wm", "user-rotation", "lock", "0");
    adb("shell", "am", "force-stop", app);
    adb("shell", "am", "start", "-W", "-n", appActivity);
    const page = await connect();
    await button(page, "Begin").waitFor();
    return page;
}

async function checkPickerBack(page) {
    const resumedActivity = () => adb("shell", "dumpsys", "activity", "activities")
        .match(/^\s*(?:topResumedActivity|mResumedActivity)\s*[:=]\s*(ActivityRecord\{[^\n]+)/m)?.[1];
    const loadDialog = page.getByRole("dialog", { name: "Load a saved game" });
    await button(page, "Load a saved game").click();
    await loadDialog.getByText("Last safe state", { exact: true }).waitFor();
    await button(loadDialog, "Recover last safe state").waitFor();
    adb("shell", "input", "keyevent", "4");
    await loadDialog.waitFor({ state: "hidden" });
    assert.ok(resumedActivity()?.includes(appActivity), "Back closes the load dialog within the game.");

    adb("shell", "input", "keyevent", "4");
    const deadline = performance.now() + 10000;
    let activity;
    do {
        activity = resumedActivity();
        if (activity && !activity.includes(appActivity)) break;
        await delay(250);
    } while (performance.now() < deadline);
    assert.ok(activity && !activity.includes(appActivity), "Back at the campaign picker backgrounds the game.");
    adb("shell", "am", "start", "-W", "-n", appActivity);
    await button(page, "Begin").waitFor();
    assert.ok(await loadDialog.isHidden(), "Returning from Android keeps the campaign picker open.");
    console.log("Back dismissed the load dialog, then returned to Android from the campaign picker.");
}

async function dimensions(page) {
    return page.evaluate(() => ({ width: innerWidth, height: innerHeight, dpr: devicePixelRatio }));
}

function captureDisplay(name) {
    const png = execFileSync("adb", ["exec-out", "screencap", "-p"], { timeout: 15000, maxBuffer: 8 * 1024 * 1024 });
    assert.equal(png.subarray(0, 8).toString("hex"), "89504e470d0a1a0a", "Android display screenshot is a PNG");
    writeFileSync(resolve(evidence, name), png);
}

async function waitForMapPaint(page) {
    await page.waitForFunction(() => {
        const canvas = document.querySelector(".map-viewport");
        if (!canvas || canvas.width !== Math.round(canvas.clientWidth * devicePixelRatio) ||
            canvas.height !== Math.round(canvas.clientHeight * devicePixelRatio))
            return false;
        const { width, height } = canvas;
        const { data } = canvas.getContext("2d").getImageData(0, 0, width, height);
        const samples = new Set([0.2, 0.4, 0.6, 0.8].flatMap(x => [0.2, 0.5, 0.8].map(y => {
            const index = 4 * (Math.floor(y * height) * width + Math.floor(x * width));
            return data.subarray(index, index + 4).join(",");
        })));
        return samples.size > 1 && !samples.has("0,0,0,0");
    });
}

async function checkPhoneAndFiles(page, italyOpening) {
    await button(page, "Menu").click();
    const menu = page.getByRole("dialog", { name: "Save and load" });
    await menu.getByLabel("Map turn playback").selectOption("0");
    await menu.getByLabel("Shot pause (seconds)").fill("0.3");
    await menu.getByLabel("Shot pause (seconds)").press("Tab");
    assert.equal(await menu.getByLabel("Map turn playback").inputValue(), "0");
    await menu.getByRole("button", { name: "Save slot 1", exact: true }).click();
    await menu.getByText("Saved on this device.").waitFor();
    assert.equal(await savedText(page, "italy-500bc", 1), italyOpening);
    await checkSaveCommitFailure(menu);
    adb("shell", "input", "keyevent", "4");
    await menu.waitFor({ state: "hidden" });
    assert.ok(await button(page, "Menu").isVisible(), "Back closes the menu");

    await button(page, "Close dock").click();
    await page.locator("#campaign-dock").waitFor({ state: "hidden" });
    await checkTouchMap(page);
    console.log("Phone-sized WebView passed system Back, two-finger pan and pinch.");
    const phone = await dimensions(page);
    adb("shell", "wm", "user-rotation", "lock", "1");
    await page.waitForFunction(() => innerWidth > innerHeight, null, { timeout: 20000 });
    await noOverflow(page);
    assert.equal(await savedText(page, "italy-500bc"), italyOpening);
    metrics.landscape = await dimensions(page);
    await waitForMapPaint(page);
    captureDisplay("phone-landscape.png");
    adb("shell", "wm", "user-rotation", "lock", "0");
    await page.waitForFunction(width => innerWidth === width && innerHeight > innerWidth, phone.width, { timeout: 20000 });
    console.log("Phone rotated through the safe-area layout with its exact save intact.", metrics.landscape);

    await button(page, "Next idle army").click();
    await button(page, "Close dock").click();
    await page.locator("#campaign-dock").waitFor({ state: "hidden" });
    const map = page.locator(".map-viewport");
    const box = await map.boundingBox();
    const view = await camera(page);
    const destination = [box.x + box.width / 2 + (101.5 - view.x) * view.scale,
        box.y + box.height / 2 + (105.5 - view.y) * view.scale];
    const cdp = await page.context().newCDPSession(page);
    await touch(cdp, [destination], []);
    await page.locator("#order-cost").waitFor();
    await touch(cdp, [destination], []);
    await page.waitForFunction(async () => {
        const save = await ic2.saves.read("italy-500bc", 0);
        const army = JSON.parse(save.text).save.state.armies.find(army => army.id === "army-rome");
        return army.x === 101 && army.y === 105;
    });
    await cdp.detach();
    await page.getByRole("button", { name: /^End turn/ }).click();
    await page.waitForFunction(async () => (await ic2.saves.read("italy-500bc", 0))?.summary.turn > 0);
    const afterTurn = await savedText(page, "italy-500bc");
    await button(page, "Menu").click();
    await button(page, "Export save").click();
    await tapSystemFilePicker(node => /resource-id="[^"]+:id\/action_menu_save"/.test(node) ||
        /text="Save"[^>]*clickable="true"/i.test(node));
    await menu.getByText("Saved game exported.").waitFor();
    await button(page, "Quit to campaign start").click();
    await button(page, "Load a saved game").click();
    await page.locator('label[for="save-import"]').click();
    const exportedFile = node => /text="italy-500bc-turn-\d+\.json"/.test(node);
    const imported = page.getByText("Saved game imported.", { exact: true }).filter({ visible: true });
    await tapSystemFilePicker(exportedFile);
    try {
        await imported.waitFor({ timeout: 12000 });
    } catch (error) {
        const activity = adb("shell", "dumpsys", "activity", "activities");
        if (!/(?:mResumedActivity|topResumedActivity).*documentsui/i.test(activity))
            throw error;
        await tapSystemFilePicker(exportedFile);
        await imported.waitFor({ timeout: 12000 });
    }
    assert.equal(await savedText(page, "italy-500bc"), afterTurn);
    console.log("Native export and re-import matched the played campaign save.");
}

async function checkSaveCommitFailure(menu) {
    const slot = "files/campaign-saves/italy-500bc.3.json";
    const blocker = slot + "/block-rename";
    // A nonempty directory at the destination lets the write succeed and makes AtomicFile's rename fail.
    adb("shell", "run-as", app, "mkdir", "-p", blocker);
    try {
        await button(menu, "Save slot 3").click();
        await menu.getByText(/^Could not save on this device\./).waitFor();
        assert.ok(await button(menu, "Load slot 3").isDisabled());
    } finally {
        adb("shell", "run-as", app, "rmdir", blocker, slot);
    }
    console.log("A failed save rename reported an error and left the slot empty.");
}

async function checkTactical(page, italyOpening) {
    await button(page, "Load a saved game").click();
    const menu = page.getByRole("dialog", { name: "Save and load" });
    await page.locator("#save-import").setInputFiles({
        name: "authored-tactical-proof.json",
        mimeType: "application/json",
        buffer: Buffer.from(JSON.stringify(threatenedRome(italyOpening)))
    });
    await page.getByRole("dialog", { name: "Load a saved game" }).waitFor({ state: "hidden" });
    await page.getByText("Saved game imported.", { exact: true }).filter({ visible: true }).waitFor();
    await page.waitForFunction(async () => {
        const save = await ic2.saves.read("italy-500bc", 0);
        const army = JSON.parse(save.text).save.state.armies.find(army => army.id === "army-rome");
        return army.units[0].troops === 1000;
    });
    const beforeBattle = await savedText(page, "italy-500bc");
    await selectTacticalTarget(page);
    await button(page, "Attack Etruscans").click();
    const battle = page.getByRole("dialog", { name: "Tactical battle" });
    const grid = battle.getByRole("grid", { name: "Battlefield" });
    await grid.waitFor();
    await battle.getByRole("button", { name: "End half-round", exact: true })
        .and(page.locator("button:enabled")).waitFor();
    const friendly = grid.getByRole("button", { name: /Friendly:/ }).first();
    const cell = await friendly.boundingBox();
    assert.ok(cell.width >= 44 && cell.height >= 44, "the battlefield uses touch-sized tiles");
    await friendly.click();
    await grid.getByRole("button", { name: /Friendly: .*selected$/ }).waitFor();
    await grid.getByRole("button", { name: "Column 2, row 3, empty", exact: true }).click();
    await battle.getByText(/placed at \(1,2\)/).waitFor();
    const occupied = grid.getByRole("button", { name: /^Column 2, row 3, Friendly: .*selected$/ });
    await occupied.waitFor();
    captureDisplay("phone-tactical-battle.png");
    const pid = adb("shell", "pidof", app);
    adb("shell", "input", "keyevent", "3");
    await delay(700);
    const resumedActivity = adb("shell", "dumpsys", "activity", "activities")
        .split("\n").findLast(line => line.includes("mResumedActivity"));
    assert.ok(!resumedActivity?.includes(app), "Home backgrounds the game");
    adb("shell", "am", "start", "-W", "-n", appActivity);
    await occupied.waitFor();
    assert.equal(adb("shell", "pidof", app), pid);
    assert.equal(await savedText(page, "italy-500bc"), beforeBattle,
        "backgrounding combat retains the last safe campaign checkpoint");
    await button(page, "Save and load").click();
    await button(page, "Save slot 2").click();
    await menu.getByText("Saved on this device.").waitFor();
    const battleSave = await savedText(page, "italy-500bc", 2);
    adb("shell", "am", "force-stop", app);
    adb("shell", "am", "start", "-W", "-n", appActivity);
    page = await connect();
    await page.getByRole("button", { name: /^Continue ·/ }).click();
    await page.getByRole("grid", { name: "Battlefield" }).waitFor();
    assert.equal(await savedText(page, "italy-500bc", 2), battleSave);
    const phase = await page.locator(".tactical-header [role='status']").first().textContent();
    await button(page, "End half-round").click();
    await page.waitForFunction(before =>
        !document.querySelector(".tactical-header") ||
        document.querySelector(".tactical-header [role='status']")?.textContent !== before, phase);
    if (await button(page, "Surrender").isVisible()) {
        await button(page, "Surrender").click();
        await button(page, "Confirm surrender").click();
    }
    await page.getByRole("heading", { name: "Battle ended", exact: true }).waitFor();
    const result = page.getByRole("dialog", { name: "Tactical battle" });
    await result.getByRole("button", { name: "Continue", exact: true }).click();
    await result.waitFor({ state: "hidden" });
    console.log("Placed a unit, backgrounded the battle, reloaded a named tactical save, and played a half-round.");

    await button(page, "Menu").click();
    await button(page, "Quit to campaign start").click();
    await page.getByRole("button", { name: /^Recover last safe state ·/ }).click();
    await page.getByText("Saved campaign reloaded.", { exact: true }).waitFor();
    await waitForMapPaint(page);
    console.log("Explicit recovery loaded the last safe campaign state.");
}

async function checkTabletDemoAndCatalog(page) {
    await page.evaluate(() => ic2.battleMode.put("Instant"));
    await page.reload();
    await button(page, "Begin").waitFor();
    adb("shell", "wm", "size", "1200x1920");
    adb("shell", "wm", "density", "240");
    await page.waitForFunction(() => innerWidth >= 768);
    metrics.tablet = await dimensions(page);
    await selectCampaign(page, "classical-mediterranean");
    const started = performance.now();
    await button(page, "Begin").click();
    await page.getByRole("heading", { name: "Realm", exact: true }).waitFor();
    await waitForMapPaint(page);
    metrics.tabletClassicalOpeningMs = Math.round(performance.now() - started);
    await noOverflow(page);
    captureDisplay("tablet-campaign.png");
    if (await button(page, "Close dock").isVisible())
        await button(page, "Close dock").click();
    metrics.tabletMapFrame = await mapFrameSample(page);
    await button(page, "Menu").click();
    await button(page, "Quit to campaign start").click();

    await button(page, "Watch Strategist demo").click();
    await button(page, "Pause").waitFor();
    const progress = page.getByRole("region", { name: "Strategist progress" });
    const turn = Number(await progress.locator("#turn").textContent());
    await page.waitForFunction(previous => Number(document.querySelector(".demo-progress #turn")?.textContent) > previous, turn);
    await button(page, "Pause").click();
    await button(page, "Resume").waitFor();
    const turnDelay = await progress.locator(".demo-pace output").textContent();
    await progress.locator(".demo-settings summary").click();
    await progress.getByLabel("Battle speed").selectOption("200");
    assert.equal(await progress.locator(".demo-pace output").textContent(), turnDelay);
    await button(page, "Increase turn delay").click();
    assert.equal(await progress.getByLabel("Battle speed").inputValue(), "200");
    await waitForMapPaint(page);
    captureDisplay("tablet-strategist.png");
    await button(page, "Play a campaign").click();
    await button(page, "Begin").waitFor();
    console.log("Strategist demo advanced offline and exposes independent presentation speeds.");
    await checkCatalog(page);
}

async function checkCatalog(page) {
    const { campaigns, files } = await page.evaluate(async () => (await fetch("data/campaign-catalog.json")).json());
    const loaded = new Set();
    const record = request => {
        const input = new URL(request.url()).pathname.match(/\/data\/(?:worlds|scenarios|rulesets)\/[^/]+$/);
        if (input) loaded.add(input[0].slice(1));
    };
    page.on("request", record);
    for (const campaign of campaigns) {
        await selectCampaign(page, campaign.id);
        const seats = await page.locator("#seat option").evaluateAll(options => options.map(option => option.value));
        assert.deepEqual(seats, campaign.seats.map(seat => seat.id));
        await button(page, "Begin").click();
        await page.getByRole("heading", { name: "Realm", exact: true }).waitFor();
        await page.waitForFunction(async id => !!await ic2.saves.read(id, 0), campaign.id);
        const save = JSON.parse(await savedText(page, campaign.id)).save;
        assert.deepEqual([save.scenarioId, save.worldId, save.rulesetId], [campaign.id, campaign.worldId, campaign.rulesetId]);
        await button(page, "Menu").click();
        await button(page, "Quit to campaign start").click();
        console.log("Opened offline:", campaign.title);
    }
    page.off("request", record);
    const statuses = await page.evaluate(async files => Promise.all(files.map(async file =>
        (await fetch(file)).status)), files);
    assert.ok(statuses.every(status => status === 200));
    metrics.campaigns = campaigns.length;
    metrics.campaignRequestsObserved = loaded.size;
}

async function noOverflow(page) {
    assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth),
        "The game fits the safe WebView viewport");
}

async function checkTouchMap(page) {
    await noOverflow(page);
    const before = await camera(page);
    const box = await page.locator(".map-viewport").boundingBox();
    const x = box.x + box.width / 2;
    const y = box.y + box.height / 3;
    const cdp = await page.context().newCDPSession(page);
    await touch(cdp, [[x - 45, y], [x + 45, y]], [[x - 65, y], [x + 65, y]]);
    const zoomed = await camera(page);
    assert.ok(zoomed.scale > before.scale, "pinch zooms");
    await touch(cdp, [[x - 45, y], [x + 45, y]], [[x - 10, y + 18], [x + 80, y + 18]]);
    const panned = await camera(page);
    assert.ok(panned.x < zoomed.x && panned.y < zoomed.y, "two-finger drag pans");
    assert.ok(Math.abs(panned.scale - zoomed.scale) < 0.01);
    await cdp.detach();
    await button(page, "Previous view").click();
    await button(page, "Previous view").click();
    assert.deepEqual(await camera(page), before);
    metrics.phoneMapFrame = await mapFrameSample(page);
}

async function touch(cdp, start, end) {
    const send = (type, points) => cdp.send("Input.dispatchTouchEvent", {
        type, touchPoints: points.map(([x, y], id) => ({ x, y, id }))
    });
    await send("touchStart", start);
    if (end.length) await send("touchMove", end);
    await send("touchEnd", []);
}

async function mapFrameSample(page) {
    return page.evaluate(async () => {
        const frame = () => new Promise(resolve => requestAnimationFrame(resolve));
        const gaps = [];
        for (let i = 0; i < 10; i++) {
            const start = await frame();
            document.querySelector(i % 2 ? '[data-camera="out"]' : '[data-camera="in"]').click();
            gaps.push(await frame() - start);
        }
        gaps.sort((a, b) => a - b);
        return { medianMs: gaps[5], slowestMs: gaps.at(-1), samples: gaps.length };
    });
}

async function tapSystemFilePicker(matches) {
    for (let attempt = 0; attempt < 10; attempt++) {
        const dump = "/data/local/tmp/ic2-file-picker.xml";
        try {
            const result = adb("shell", "uiautomator", "dump", dump);
            if (!result.includes("dumped")) {
                await delay(500);
                continue;
            }
            const nodes = adb("shell", "cat", dump).match(/<node\b[^>]+>/g) ?? [];
            const node = nodes.find(matches);
            const bounds = node?.match(/bounds="\[(\d+),(\d+)\]\[(\d+),(\d+)\]"/);
            if (bounds) {
                const [, x1, y1, x2, y2] = bounds.map(Number);
                adb("shell", "input", "tap", Math.floor((x1 + x2) / 2), Math.floor((y1 + y2) / 2));
                return;
            }
        } catch {
            // The picker can be changing windows as Android opens it.
        }
        await delay(500);
    }
    throw new Error("Android Files picker control was not found");
}
