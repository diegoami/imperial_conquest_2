import assert from "node:assert/strict";
import { mkdirSync, writeFileSync } from "node:fs";
import { createRequire } from "node:module";
import { cpus, platform } from "node:os";
import { dirname, resolve } from "node:path";

const [url, modulesRoot, output, mode] = process.argv.slice(2);
if (!url || !modulesRoot || !output || (mode && mode !== "--gate"))
    throw new Error("Usage: node scripts/check-web-performance.mjs <url> <playwright-root> <receipt.json> [--gate]");

const require = createRequire(resolve(modulesRoot, "package.json"));
const { chromium } = require("playwright");
const browser = await chromium.launch({ channel: process.env.IC2_BROWSER_CHANNEL });
const viewport = { width: 1440, height: 900 };

try {
    const page = await browser.newPage({ viewport });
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
    const measurements = await page.evaluate(async () => {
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
    const receipt = {
        browser: browser.version(), platform: platform(), processor: cpus()[0]?.model,
        viewport, ...startup, ...measurements
    };
    mkdirSync(dirname(resolve(output)), { recursive: true });
    writeFileSync(output, JSON.stringify(receipt, null, 2) + "\n");
    console.log(JSON.stringify(receipt));
    assert.deepEqual([receipt.width, receipt.height, receipt.forces], [400, 220, 300]);
    if (receipt.beginToInteractiveMs > 1000)
        assert.ok(receipt.beginToProgressMs !== null && receipt.beginToProgressMs <= 1000,
            "Slow startup shows the campaign progress line within one second of Begin");
    if (mode === "--gate") {
        assert.ok(receipt.beginToInteractiveMs <= 10000, "Begin reaches the first interactive map within 10 seconds");
        assert.ok(receipt.meanFps >= 30, "300-force Classical map sustains at least 30 fps");
    }
} finally {
    await browser.close();
}
