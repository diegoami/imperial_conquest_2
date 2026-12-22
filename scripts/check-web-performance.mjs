import assert from "node:assert/strict";
import { mkdirSync, writeFileSync } from "node:fs";
import { createRequire } from "node:module";
import { cpus, platform } from "node:os";
import { dirname, resolve } from "node:path";
import { selectTacticalTarget, threatenedRome } from "./check-web-tactical-fixture.mjs";

const [url, modulesRoot, output, mode] = process.argv.slice(2);
if (!url || !modulesRoot || !output || (mode && mode !== "--gate"))
    throw new Error("Usage: node scripts/check-web-performance.mjs <url> <playwright-root> <receipt.json> [--gate]");

const require = createRequire(resolve(modulesRoot, "package.json"));
const { chromium } = require("playwright");
const browser = await chromium.launch({ channel: process.env.IC2_BROWSER_CHANNEL });
const viewport = { width: 1440, height: 900 };
const battleBoard = { columns: 14, rows: 12, slotsPerSide: 20, emptyIcon: 50 };
const attempts = [];

try {
    for (let run = 1; run <= 3; run++) {
        const { startup, map } = await measureStartupAndMap();
        attempts.push({ run, ...startup, ...map, tactical: await measureTacticalPlayback() });
    }
} finally {
    await browser.close();
}

const quickest = attempts.reduce((best, attempt) => attempt.beginToInteractiveMs < best.beginToInteractiveMs ? attempt : best);
const smoothest = attempts.reduce((best, attempt) => attempt.meanFps > best.meanFps ? attempt : best);
const steadiest = attempts.reduce((best, attempt) => attempt.tactical.meanPlaybackFps > best.tactical.meanPlaybackFps ? attempt : best);
const receipt = {
    browser: browser.version(), browserChannel: process.env.IC2_BROWSER_CHANNEL ?? null, platform: platform(), processor: cpus()[0]?.model,
    viewport,
    coldNavigationMs: quickest.coldNavigationMs, beginToInteractiveMs: quickest.beginToInteractiveMs, beginToProgressMs: quickest.beginToProgressMs,
    width: smoothest.width, height: smoothest.height, forces: smoothest.forces, frames: smoothest.frames,
    meanFps: smoothest.meanFps, p95FrameMs: smoothest.p95FrameMs,
    tactical: steadiest.tactical,
    attempts
};
mkdirSync(dirname(resolve(output)), { recursive: true });
writeFileSync(output, JSON.stringify(receipt, null, 2) + "\n");
console.log(JSON.stringify(receipt));
for (const attempt of attempts) {
    assert.deepEqual([attempt.width, attempt.height, attempt.forces], [400, 220, 300]);
    if (attempt.beginToInteractiveMs > 1000)
        assert.ok(attempt.beginToProgressMs !== null && attempt.beginToProgressMs <= 1000,
            `Run ${attempt.run}: slow startup shows the campaign progress line within one second of Begin`);
}
if (mode === "--gate") {
    assert.ok(receipt.beginToInteractiveMs <= 10000, "The quickest of three runs reaches the first interactive map within 10 seconds");
    assert.ok(receipt.meanFps >= 30, "The smoothest of three runs sustains at least 30 fps on the 300-force Classical map");
    assert.ok(receipt.tactical.meanPlaybackFps >= 30, "The steadiest of three runs sustains at least 30 playback frames per second on the 40-sprite tactical board");
}

async function measureStartupAndMap() {
    const page = await browser.newPage({ viewport });
    try {
        await page.goto(url);
        await page.getByRole("button", { name: /Classical Mediterranean, 270 BC/ }).click({ timeout: 60000 });
        const begin = page.getByRole("button", { name: "Begin", exact: true });
        await begin.evaluate(button => {
            window.ic2StartupMeasurement = new Promise(resolve => {
                button.addEventListener("click", () => {
                    const clicked = performance.now();
                    let beginToProgressMs = null;
                    function sample() {
                        const now = performance.now();
                        const status = document.querySelector(".start-screen [role='status']");
                        if (beginToProgressMs === null && status?.textContent.trim() === "Preparing the campaign…" &&
                            status.checkVisibility({ checkOpacity: true, checkVisibilityCSS: true }))
                            beginToProgressMs = Math.round(now - clicked);

                        // The renderer writes this label at the end of its first map draw.
                        if (document.querySelector(".map-controls output")?.textContent === "L3 Local") {
                            resolve({
                                coldNavigationMs: Math.round(now),
                                beginToInteractiveMs: Math.round(now - clicked),
                                beginToProgressMs
                            });
                        } else {
                            requestAnimationFrame(sample);
                        }
                    }
                    requestAnimationFrame(sample);
                }, { capture: true, once: true });
            });
        });
        await begin.click();
        await page.getByText("L3 Local", { exact: true }).waitFor();
        const startup = await page.evaluate(() => window.ic2StartupMeasurement);

        const fixture = new URL("map-performance-test.html", url).href;
        await page.route(fixture, route => route.fulfill({
            contentType: "text/html",
            body: `<!doctype html><link rel="stylesheet" href="app.css">
            <script src="nation-marks.js"></script><script src="map.js"></script>
            <section class="map" style="width:1100px;height:812px">
                <canvas class="map-viewport"></canvas>
                <div class="map-controls"><button data-camera="in">+</button><button data-camera="out">-</button>
                    <button data-camera="fit">Fit</button><button data-camera="selection">Centre</button><output></output></div>
                <button class="minimap"><canvas></canvas></button><output class="map-tile" hidden></output>
            </section>`
        }));
        await page.goto(fixture);
        const map = await page.evaluate(async () => {
            const path = "data/worlds/mediterranean-270bc";
            const [world, sidecar] = await Promise.all([
                fetch(path + ".json").then(response => response.json()),
                fetch(path + ".terrain.b64").then(response => response.text())
            ]);
            const { width, height } = world;
            const raw = atob(sidecar);
            const terrain = Uint8Array.from({ length: width * height }, (_, index) => raw.charCodeAt(index * 2));
            const tileTypes = world.tileTypes.map(tile => ({ ...tile, water: tile.passableByFleets, cost: 1 }));
            const armies = [];
            const fleets = [];
            const occupied = new Set(world.cities.map(city => city.y * width + city.x));
            for (let index = 0; armies.length + fleets.length < 300; index++) {
                const cell = (65537 * index + 91) % terrain.length;
                if (occupied.has(cell))
                    continue;
                const force = { id: `force-${index}`, x: cell % width, y: Math.floor(cell / width),
                    nation: world.nations[index % world.nations.length].id, strength: 3200 };
                (terrain[cell] <= 1 ? fleets : armies).push(force);
                occupied.add(cell);
            }
            const canvas = document.querySelector(".map-viewport");
            const root = canvas.closest(".map");
            window.ic2Map.init(root, canvas, width, height, terrain, tileTypes);
            window.ic2Map.update(canvas, {
                capital: { x: 180, y: 75 }, selectedId: armies[0].id, nations: world.nations,
                cities: world.cities.map(city => ({ ...city,
                    capital: world.nations.some(nation => nation.capitalCityId === city.id), garrison: 0 })),
                armies, fleets
            });
            const bounds = canvas.getBoundingClientRect();
            const durations = [];
            let previous = 0;
            await new Promise(resolve => {
                let frame = 0;
                function drive(time) {
                    if (frame >= 20)
                        durations.push(time - previous);
                    previous = time;
                    window.ic2Map.jump(canvas, 170 + frame % 53, 68 + frame % 31);
                    if (frame % 8 === 0) {
                        canvas.dispatchEvent(new WheelEvent("wheel", { cancelable: true, clientX: bounds.left + 350,
                            clientY: bounds.top + 220, deltaY: frame % 64 < 32 ? -100 : 100 }));
                    }
                    if (++frame < 200)
                        requestAnimationFrame(drive);
                    else
                        resolve();
                }
                requestAnimationFrame(drive);
            });
            const total = durations.reduce((sum, duration) => sum + duration, 0);
            durations.sort((a, b) => a - b);
            return { width, height, forces: armies.length + fleets.length, frames: durations.length,
                meanFps: +(durations.length * 1000 / total).toFixed(1),
                p95FrameMs: +durations[Math.floor(durations.length * .95)].toFixed(1) };
        });
        return { startup, map };
    } finally {
        await page.close();
    }
}

async function measureTacticalPlayback() {
    const page = await browser.newPage({ viewport, reducedMotion: "reduce" });
    try {
        const button = name => page.getByRole("button", { name, exact: true });
        const battle = page.getByRole("dialog", { name: "Tactical battle" });
        const menu = page.getByRole("dialog", { name: "Save and load" });
        const board = battle.getByRole("grid", { name: "Battlefield" });
        const openMenu = () => battle.getByRole("button", { name: "Save and load", exact: true }).click();
        const importText = text => page.getByLabel("Import save file").setInputFiles({
            name: "board-performance.json", mimeType: "application/json", buffer: Buffer.from(text)
        });

        await page.goto(url);
        // The campaign list opens on the desktop's own Classical Faithful world (#2174); this check plays Italy.
        await page.locator(".campaign-card").filter({ has: page.getByText("Italy, 500 BC", { exact: true }) }).click();
        await button("Begin").click();
        await page.waitForFunction(() => window.ic2.saves.read("italy-500bc", 0)?.summary.turn === 0);
        const opening = await page.evaluate(() => window.ic2.saves.read("italy-500bc", 0).text);
        const fixture = threatenedRome(opening);
        for (const id of ["army-rome", "army-etruria"]) {
            const army = fixture.save.state.armies.find(candidate => candidate.id === id);
            army.units = Array.from({ length: battleBoard.slotsPerSide }, (_, index) => ({
                ...army.units[0], troops: 1000, name: `${id} Battalion ${index + 1}`
            }));
        }
        await button("Menu").click();
        await importText(JSON.stringify(fixture));
        await page.getByText("Saved game imported.", { exact: true }).waitFor();
        await selectTacticalTarget(page);
        await button("Attack Etruscans").click();
        await openMenu();
        await menu.getByRole("button", { name: "Save slot 1", exact: true }).click();
        await menu.getByText("Saved in this browser.", { exact: true }).waitFor();
        const native = await page.evaluate(() => window.ic2.saves.read("italy-500bc", 1).text);
        await importText(packBattlefield(native));
        await battle.getByText("Saved game imported.", { exact: true }).waitFor();
        await page.waitForFunction(() => {
            const sprites = document.querySelectorAll(".tactical-grid img");
            return sprites.length === 40 && [...sprites].every(image => image.complete && image.naturalWidth === 32);
        });
        assert.equal(await board.getByRole("gridcell").count(), battleBoard.columns * battleBoard.rows);
        await openMenu();
        const attackPause = menu.getByLabel("Attack pause (seconds)");
        await attackPause.fill("0.9");
        await attackPause.press("Tab");
        await menu.getByRole("button", { name: "Close menu", exact: true }).click();
        await page.emulateMedia({ reducedMotion: "no-preference" });

        const samples = [];
        for (const column of [13, 12, 11]) {
            const unit = board.getByRole("button", { name: /Friendly:.*army-rome Battalion 1,/ });
            await unit.evaluate(element => {
                const times = [];
                let acceptedAt;
                element.addEventListener("click", () => { acceptedAt = performance.now(); }, { once: true });
                const observer = new MutationObserver(records => {
                    if (records.some(record => record.target.matches(".tactical-pose")))
                        times.push(performance.now());
                });
                observer.observe(document.querySelector(".tactical-grid"), {
                    attributes: true, attributeFilter: ["style"], subtree: true
                });
                window.tacticalPerformanceSample = () => {
                    observer.disconnect();
                    return { updates: times.slice(1).map((time, index) => time - times[index]), acceptedAt };
                };
            });
            await unit.click();
            await board.getByRole("button", { name: /Friendly:.*army-rome Battalion 1,.*selected$/ }).waitFor();
            const selectionFinished = await page.evaluate(() => performance.now());
            await board.getByRole("button", { name: `Column ${column + 1}, row 3, empty`, exact: true }).click();
            await battle.getByText(`Unit 0 placed at (${column},2).`, { exact: true }).waitFor();
            const metrics = await page.evaluate(() => window.tacticalPerformanceSample());
            assert.ok(Number.isFinite(metrics.acceptedAt), "the populated board records selection feedback");
            assert.ok(metrics.updates.length > 1, "the populated board renders intermediate movement frames");
            samples.push({ updates: metrics.updates, selectionMs: +(selectionFinished - metrics.acceptedAt).toFixed(1) });
        }
        const intervals = samples.flatMap(sample => sample.updates).sort((a, b) => a - b);
        const average = intervals.reduce((sum, duration) => sum + duration, 0) / intervals.length;
        return {
            columns: battleBoard.columns, rows: battleBoard.rows, visibleSprites: 40, placements: samples.length, attackPauseSeconds: 0.9,
            playbackFrames: intervals.length + samples.length,
            meanPlaybackFps: +(1000 / average).toFixed(1),
            p95PlaybackFrameMs: +intervals[Math.floor(intervals.length * .95)].toFixed(1),
            selectionMs: samples.map(sample => sample.selectionMs)
        };
    } finally {
        await page.close();
    }
}

function packBattlefield(native) {
    // The opening lines can stack. Spread this benchmark's 40 units over legal home-row cells.
    const saved = JSON.parse(native);
    const battle = saved.save.battle;
    const { columns, rows, slotsPerSide, emptyIcon } = battleBoard;
    const sides = [battle.slots.slice(0, slotsPerSide), battle.slots.slice(slotsPerSide)];
    for (const side of sides)
        assert.equal(side.filter(unit => unit.troops > 0).length, slotsPerSide, "the benchmark starts with two complete armies");
    const iconAt = unit => battle.grid[unit.x * rows + unit.y];
    const codes = sides.map(side => side.map(iconAt).find(icon => Number.isInteger(icon) && icon !== emptyIcon));
    assert.ok(codes.every(Number.isInteger));
    battle.grid.fill(emptyIcon);
    sides.forEach((side, allegiance) => {
        side.forEach((unit, index) => {
            const row = Math.floor(index / columns);
            unit.x = index % columns;
            unit.y = allegiance === 0 ? row : rows - 1 - row;
            battle.grid[unit.x * rows + unit.y] = codes[allegiance];
        });
    });
    // Preserve the full native 64-bit draw state through JavaScript's JSON number conversion.
    const draw = native.match(/"drawState"\s*:\s*(\d+)/)?.[1];
    assert.ok(draw);
    battle.drawState = "raw-draw-state";
    return JSON.stringify(saved).replace('"raw-draw-state"', draw);
}
