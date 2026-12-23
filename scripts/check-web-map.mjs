import assert from "node:assert/strict";

export async function traceMapDrawing(page) {
    await page.addInitScript(() => {
        const trace = window.mapDrawing = {};
        const icons = new WeakMap();
        let nextIcon = 0;
        function record(name, capture) {
            const original = CanvasRenderingContext2D.prototype[name];
            CanvasRenderingContext2D.prototype[name] = function (...args) {
                capture(this, args);
                return original.apply(this, args);
            };
        }
        const main = ctx => ctx.canvas.matches(".map-viewport");
        record("fillRect", (ctx, [x, y, w, h]) => {
            if (main(ctx) && x === 0 && y === 0 && w === ctx.canvas.clientWidth && h === ctx.canvas.clientHeight)
                Object.assign(trace, { labels: [], strokes: [], selection: null, icons: [], fields: [], minimapDots: [] });
            if (ctx.canvas.matches(".minimap canvas") && w <= 8)
                trace.minimapDots?.push({ x, y, w, h, fill: ctx.fillStyle });
        });
        // Gradient-filled Path2D fills are marker fields; identity separates the shapes (#2045).
        const fields = new WeakMap();
        let nextField = 0;
        record("fill", (ctx, args) => {
            if (!main(ctx) || !args.length || !(args[0] instanceof Path2D) ||
                !(ctx.fillStyle instanceof CanvasGradient))
                return;
            if (!fields.has(args[0]))
                fields.set(args[0], ++nextField);
            trace.fields?.push(fields.get(args[0]));
        });
        record("beginPath", ctx => {
            if (main(ctx))
                trace.lineSegments = 0;
        });
        record("lineTo", ctx => {
            if (main(ctx))
                trace.lineSegments++;
        });
        record("stroke", (ctx, args) => {
            if (!main(ctx))
                return;
            if (args.length && ctx.lineWidth === 2.5) {
                if (!icons.has(args[0]))
                    icons.set(args[0], ++nextIcon);
                trace.icons?.push(icons.get(args[0]));
                return;
            }
            if (args.length && fields.has(args[0]))
                return; // a marker field's own edge, not an ownership boundary (#2045)
            trace.strokes?.push({ segments: trace.lineSegments, path: args.length > 0 });
        });
        record("strokeRect", (ctx, args) => {
            if (ctx.canvas.matches(".minimap canvas"))
                trace.minimapRect = args;
        });
        record("strokeText", (ctx, [text, x, y]) => {
            if (!main(ctx))
                return;
            const metrics = ctx.measureText(text);
            trace.labels.push({
                text, x: x - 1.5, y: y - 1.5, w: metrics.width + 3,
                h: metrics.fontBoundingBoxAscent + metrics.fontBoundingBoxDescent + 3
            });
        });
        record("arc", (ctx, [x, y, radius]) => {
            if (main(ctx) && radius >= 15)
                trace.selection = { x: x - radius, y: y - radius, w: radius * 2, h: radius * 2 };
        });
    });
}

export function readCamera(page) {
    return page.locator(".map-viewport").evaluate(canvas => window.ic2Map.readCamera(canvas));
}

export async function checkBattleMap(page, camera) {
    const map = page.locator(".map-viewport");
    const beforePins = await map.evaluate(canvas => window.ic2Map.readPins(canvas));
    for (const key of ["Home", "f", "Backspace", "e", "n"])
        await page.keyboard.press(key);
    assert.deepEqual(await readCamera(page), camera, "campaign shortcuts are inactive on the battle board");
    assert.deepEqual(await map.evaluate(canvas => window.ic2Map.readPins(canvas)), beforePins,
        "battle keyboard input leaves campaign report pins alone");
}

export async function openTownOrder(page, name, touch = false) {
    const orders = page.locator(".town-orders");
    const summaries = [orders.locator(":scope > summary"), orders.locator("details > summary").filter({ hasText: name })];
    for (const summary of summaries) {
        if (!(await summary.evaluate(element => element.parentElement.open))) {
            if (touch)
                await summary.tap();
            else
                await summary.click();
        }
    }
}

const afterFrame = page => page.evaluate(() =>
    new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve))));
const drawing = page => page.evaluate(() => window.mapDrawing);
const overlaps = (a, b) =>
    a.x < b.x + b.w && b.x < a.x + a.w && a.y < b.y + b.h && b.y < a.y + a.h;

async function clickMinimap(page, tile, size) {
    const box = await page.locator(".minimap canvas").boundingBox();
    const scale = Math.min(box.width / size.width, box.height / size.height);
    await page.mouse.click(
        box.x + (box.width - size.width * scale) / 2 + (tile.x + .5) * scale,
        box.y + (box.height - size.height * scale) / 2 + (tile.y + .5) * scale
    );
    await afterFrame(page);
}

async function assertMinimap(page, size) {
    const main = await page.locator(".map-viewport").boundingBox();
    const mini = await page.locator(".minimap canvas").boundingBox();
    const camera = await readCamera(page);
    const scale = Math.min(mini.width / size.width, mini.height / size.height);
    const padX = (mini.width - size.width * scale) / 2;
    const padY = (mini.height - size.height * scale) / 2;
    const [x, y, w, h] = (await drawing(page)).minimapRect;
    const actual = [(x - padX) / scale, (y - padY) / scale, (x + w - padX) / scale, (y + h - padY) / scale];
    const expected = [
        Math.max(0, camera.x - main.width / 2 / camera.scale),
        Math.max(0, camera.y - main.height / 2 / camera.scale),
        Math.min(size.width, camera.x + main.width / 2 / camera.scale),
        Math.min(size.height, camera.y + main.height / 2 / camera.scale)
    ];
    for (const [index, edge] of actual.entries())
        assert.ok(Math.abs(edge - expected[index]) <= 1, `minimap edge ${index} agrees within one tile`);
}

export async function checkMap(page) {
    const canvas = page.locator(".map-viewport");
    const box = await canvas.boundingBox();
    const zoom = page.getByRole("status", { name: "Map zoom" });
    const button = name => page.getByRole("button", { name, exact: true });
    const world = await page.evaluate(async () => {
        const response = await fetch("data/worlds/italy-500bc.json");
        const { width, height, cities, nations } = await response.json();
        return {
            width, height, rhegium: cities.find(city => city.id === "rhegium"),
            nations: nations.map(nation => ({ id: nation.id, colorHex: nation.colorHex, glyphColorHex: nation.glyphColorHex }))
        };
    });

    // AC-05: use a deliberately off-centre wheel point clear of the controls.
    assert.equal(await zoom.textContent(), "L3 Local");
    const opening = await readCamera(page);
    assert.deepEqual(opening, { x: 99.5, y: 105.5, scale: 32 });
    const initialDrawing = await drawing(page);
    assert.ok(initialDrawing.labels.some(label => label.text === "Roma"), "the capital is legible on opening");
    assert.ok(initialDrawing.labels.some(label => label.text.startsWith("Army of Rome")), "the army is legible on opening");

    // #2167/#2168: every marker's field is centred on its tile (a force on a city sits on the city's lower
    // right), and its size follows the desktop's tier, read from the saved state rather than the marker.
    const markers = await page.evaluate(() => window.ic2Map.readMarkers(document.querySelector(".map-viewport")));
    // #2170/#2177: the map draws each nation in the world's own pair, not the colour a save was written with.
    const drawn = await page.evaluate(() => window.ic2Map.readNations(document.querySelector(".map-viewport")));
    const romeInWorld = world.nations.find(nation => nation.id === "rome");
    assert.deepEqual(drawn.find(nation => nation.id === "rome"),
        { id: "rome", mark: "RO", colour: romeInWorld.colorHex.toLowerCase(), ink: romeInWorld.glyphColorHex.toLowerCase(),
            textInk: drawn.find(nation => nation.id === "rome").textInk },
        "Rome is drawn in the world's own field and figure colours");
    const saved = JSON.parse(await page.evaluate(() => window.ic2.saves.read("italy-500bc", 0).text)).save.state;
    const cityTiles = new Set(saved.cities.map(city => city.y * world.width + city.x));
    const capitals = new Set(saved.nations.map(nation => nation.capitalCityId));
    const cityScale = city => capitals.has(city.id) ? 1.25 : city.populationThousands >= 100 ? 1.1
        : city.populationThousands >= 50 ? 1 : city.populationThousands >= 25 ? .9 : .8;
    const forceScale = (kind, strength) => kind === "fleet"
        ? (strength >= 50 ? 1.2 : strength >= 25 ? 1 : .8)
        : (strength >= 50000 ? 1.2 : strength >= 25000 ? 1 : .8);
    assert.ok(markers.some(marker => marker.capital) && markers.filter(marker => marker.kind === "city").length > 20);
    for (const marker of markers) {
        const onCity = marker.kind !== "city" && cityTiles.has(marker.y * world.width + marker.x);
        // Marker boxes are in the canvas's own coordinates, as the renderer draws them.
        const expectedX = box.width / 2 + (marker.x + .5 - opening.x) * opening.scale + (onCity ? 13 : 0);
        const expectedY = box.height / 2 + (marker.y + .5 - opening.y) * opening.scale + (onCity ? 9 : 0);
        assert.ok(Math.abs(marker.box.x + marker.box.w / 2 - expectedX) <= .01 &&
            Math.abs(marker.box.y + (marker.box.h - 8) / 2 - expectedY) <= .01,
            `${marker.kind} ${marker.id} is centred on its tile: ${JSON.stringify(marker.box)}`);
        if (marker.kind === "city") {
            const city = saved.cities.find(candidate => candidate.id === marker.id);
            assert.equal(marker.scale, cityScale(city), `${city.name} is drawn at its tier`);
            continue;
        }
        if (marker.count !== 1)
            continue;
        const force = marker.kind === "fleet"
            ? saved.fleets.find(candidate => candidate.id === marker.id)
            : saved.armies.find(candidate => candidate.id === marker.id);
        const strength = marker.kind === "fleet" ? force.ships : force.units.reduce((sum, unit) => sum + unit.troops, 0);
        assert.equal(marker.strength, strength, `${marker.id} shows its real strength`);
        assert.equal(marker.scale, forceScale(marker.kind, strength), `${marker.id} is drawn at its tier`);
    }
    assert.equal(new Set(markers.filter(marker => marker.kind === "city").map(marker => marker.scale)).size >= 2, true,
        "cities are not all the same size");
    const offset = { x: 92, y: 73 };
    await page.mouse.move(box.x + box.width / 2 + offset.x, box.y + box.height / 2 + offset.y);
    await page.mouse.wheel(0, -100);
    await page.getByText("L4 Tile").waitFor();
    const tileCamera = await readCamera(page);
    for (const axis of ["x", "y"]) {
        const worldPoint = opening[axis] + offset[axis] / opening.scale;
        assert.ok(Math.abs((worldPoint - tileCamera[axis]) * tileCamera.scale - offset[axis]) <= 2,
            "wheel zoom preserves the world point under the pointer");
    }
    assert.match(await page.getByLabel("Tile details").textContent(), /\d+ move/);
    const tileDrawing = await drawing(page);
    assert.ok(tileDrawing.strokes.some(stroke => stroke.segments > 20), "L4 shows the tile grid");
    assert.ok(tileDrawing.labels.some(label => label.text.includes("garrison")), "L4 shows garrison detail");
    await page.keyboard.press("Backspace");
    assert.deepEqual(await readCamera(page), opening, "Backspace restores both centre and zoom");

    // AC-06: pan does not pick a destination. Clamp and compare the visible rectangle to
    // the minimap's actual stroke geometry, converting its edges back to world tiles.
    await page.mouse.move(box.x + box.width / 2, box.y + box.height / 2);
    await page.mouse.down();
    await page.mouse.move(box.x + box.width / 2 - 96, box.y + box.height / 2, { steps: 4 });
    await page.mouse.up();
    assert.equal((await readCamera(page)).x, opening.x + 3, "drag pans by the requested screen distance");
    assert.equal(await page.locator("#order-cost").count(), 0, "drag does not draft a move");
    await clickMinimap(page, { x: 0, y: 0 }, world);
    const edge = await readCamera(page);
    assert.ok(Math.abs(box.width / 2 - edge.x * edge.scale - 16) < .01, "camera clamps to the left frame");
    assert.ok(Math.abs(box.height / 2 - edge.y * edge.scale - 16) < .01, "camera clamps to the top frame");
    await assertMinimap(page, world);
    await page.keyboard.press("f");
    await page.getByText("L1 Whole").waitFor();
    assert.deepEqual(await readCamera(page), {
        x: world.width / 2, y: world.height / 2,
        scale: Math.min((box.width - 32) / world.width, (box.height - 32) / world.height)
    });
    await assertMinimap(page, world);
    const whole = await drawing(page);
    assert.ok(!whole.strokes.some(stroke => stroke.path), "L1 draws no ownership boundaries");
    assert.ok(!whole.labels.some(label => label.text === "Rhegium"), "L1 hides non-capital names");
    assert.ok(whole.labels.some(label => label.text === "Roma"), "L1 keeps the player's capital readable");

    // AC-07/09: centre and restore. Use the same coordinate jump that report links can call.
    await button("Zoom in").click();
    await page.getByText("L2 Region").waitFor();
    await clickMinimap(page, world.rhegium, world);
    const region = await readCamera(page);
    const mini = await page.locator(".minimap canvas").boundingBox();
    const tilePerPixel = Math.max(world.width / mini.width, world.height / mini.height);
    assert.ok(Math.abs(region.x - world.rhegium.x - .5) <= tilePerPixel &&
        Math.abs(region.y - world.rhegium.y - .5) <= tilePerPixel,
        `minimap centres within one pixel of the chosen location: ${JSON.stringify(region)}`);
    await assertMinimap(page, world);
    const regionDrawing = await drawing(page);
    assert.ok(!regionDrawing.strokes.some(stroke => stroke.path), "L2 draws no ownership boundaries");
    assert.ok(!regionDrawing.labels.some(label => label.text === "Mylae"), "L2 omits minor city names");
    await button("Centre selection").click();
    assert.deepEqual(await readCamera(page), { x: 100.5, y: 105.5, scale: region.scale });
    await page.keyboard.press("Backspace");
    assert.deepEqual(await readCamera(page), region);

    for (const level of ["L2 Region", "L3 Local"]) {
        if (level === "L3 Local")
            await button("Zoom in").click();
        await page.getByText(level).waitFor();
        const view = await drawing(page);
        assert.ok(!view.strokes.some(stroke => stroke.path), `${level} draws no ownership boundaries`);
        assert.ok(view.labels.some(label => label.text === "Rhegium"), "Rhegium is labelled");
        assert.ok(view.labels.some(label => label.text === "Locri"), "a nearby city is labelled");
        if (level === "L3 Local")
            assert.ok(view.labels.some(label => label.text === "Mylae"), "L3 adds minor city names");
        for (const [index, label] of view.labels.entries()) {
            assert.ok(view.labels.slice(index + 1).every(other => !overlaps(label, other)), `no label overlaps ${label.text}`);
        }
    }
    const rhegiumLocal = await readCamera(page);
    await canvas.evaluate(element => window.ic2Map.jump(element, 100, 105));
    await afterFrame(page);
    const rome = await drawing(page);
    assert.ok(rome.selection && rome.labels.some(label => label.text === "Roma"));
    assert.ok(rome.labels.every(label => !overlaps(label, rome.selection)), "labels clear the visible selection");
    await page.keyboard.press("Backspace");
    assert.deepEqual(await readCamera(page), rhegiumLocal, "Backspace restores the view after a coordinate jump");
    await page.keyboard.press("Home");
    assert.deepEqual(await readCamera(page), opening);

    // AC-08: hovering and choosing a destination only affect the map's overlays.
    const destination = { x: box.x + box.width / 2 + 2 * opening.scale, y: box.y + box.height / 2 };
    await page.mouse.move(destination.x, destination.y);
    assert.deepEqual(await readCamera(page), opening, "hover preserves the camera");
    await page.mouse.click(destination.x, destination.y);
    await page.waitForFunction(() => document.querySelector("#order-cost")?.textContent.includes("(101, 105)"));
    assert.deepEqual(await readCamera(page), opening, "choosing a destination preserves the camera");
    console.log("Italy map camera and layers passed AC-05 through AC-09 for the W2 controls.");
}

export async function checkReferenceWorld(page, url) {
    const fixture = new URL("map-reference-test.html", url).href;
    await page.route(fixture, route => route.fulfill({
        contentType: "text/html",
        body: `<!doctype html><link rel="stylesheet" href="app.css"><script src="nation-marks.js"></script><script src="map.js"></script>
        <section class="map" style="width:1100px;height:812px">
            <canvas class="map-viewport"></canvas>
            <div class="map-controls">
                <button data-camera="in">Zoom in</button><button data-camera="out">Zoom out</button>
                <button data-camera="fit">Fit map</button><button data-camera="selection">Centre selection</button>
                <output aria-label="Map zoom"></output>
            </div>
            <button class="minimap"><canvas></canvas></button>
            <output class="map-tile" hidden></output>
        </section>`
    }));
    await page.goto(fixture);
    const size = { width: 400, height: 220 };
    await page.locator(".map").evaluate((root, { width, height }) => {
        const canvas = root.querySelector(".map-viewport");
        const terra = new Uint8Array(width * height).fill(2);
        window.ic2Map.init(root, canvas, width, height, terra, [
            { id: "plain", code: 2, name: "Plain", cost: 1, water: false }
        ]);
        const city = (id, name, x, y, capital) =>
            ({ id, name, x, y, owner: "rome", capital, populationThousands: 12, garrison: 0 });
        window.ic2Map.update(canvas, {
            capital: { x: 202, y: 110 },
            selectedId: "army-test",
            destination: { x: 201, y: 109 },
            nations: [
                { id: "rome", name: "Rome", colorHex: "#B71C1C" },
                { id: "carthage", name: "Carthage", colorHex: "#00479d" }
            ],
            cities: [
                city("a", "Capital", 202, 110, true), city("b", "Eastern City", 204, 110, false),
                city("c", "Port", 205, 114, false), city("d", "Western City", 196, 109, false),
                { id: "e", name: "Northern Town", x: 200, y: 106, owner: "carthage", capital: false,
                    populationThousands: 12, garrison: 0 }
            ],
            armies: [{ id: "army-test", x: 201, y: 109, nation: "rome", strength: 3000 }],
            fleets: [{ id: "fleet-test", x: 205, y: 114, nation: "rome", strength: 20 }]
        });
    }, size);
    await afterFrame(page);
    const markers = await page.locator(".map-viewport").evaluate(canvas => {
        const frame = canvas.getBoundingClientRect();
        const camera = window.ic2Map.readCamera(canvas);
        const x = frame.left + frame.width / 2 + (205.5 - camera.x) * camera.scale;
        const y = frame.top + frame.height / 2 + (114.5 - camera.y) * camera.scale;
        // #2167: the town is centred on the tile and the fleet sits on its lower right, so the town's
        // left half and the fleet's own centre are inspected separately.
        return [[-8, 0], [13, 9]].map(([dx, dy]) => window.ic2Map.hit(canvas, x + dx, y + dy));
    });
    assert.deepEqual(markers, [
        { x: 205, y: 114, kind: "city", id: "c" },
        { x: 205, y: 114, kind: "fleet", id: "fleet-test" }
    ], "the town and fleet glyphs on the same tile can be inspected separately");
    for (const [level, control] of [
        ["L3 Local", null], ["L4 Tile", "Zoom in"], ["L3 Local", "Zoom out"], ["L2 Region", "Zoom out"]
    ]) {
        if (control)
            await page.getByRole("button", { name: control }).click();
        await page.getByText(level).waitFor();
        const { labels, selection, icons, strokes, fields } = await drawing(page);
        assert.ok(!strokes.some(stroke => stroke.path), `${level} draws no ownership boundaries`);
        assert.equal(new Set(fields).size, 3,
            `${level} draws three distinct marker fields: town plates, the army token and the fleet hull`);
        assert.equal(new Set(icons).size, 4, `town, capital, army and fleet have distinct silhouettes at ${level}`);
        assert.ok(labels.length >= 3 && selection, "dense test scene draws names and a selected force");
        assert.ok(labels.every(label => !overlaps(label, selection)), `labels avoid the selected force at ${level}`);
    }
    // Terrain only, no nation tint (#2040): two plain tiles owned by different nations sample
    // the same pixel; the town piece is filled with its owner's colour over it.
    await page.getByRole("button", { name: "Zoom in" }).click();
    await page.getByText("L3 Local").waitFor();
    const samples = await page.locator(".map-viewport").evaluate(canvas => {
        const frame = canvas.getBoundingClientRect();
        const camera = window.ic2Map.readCamera(canvas);
        const ctx = canvas.getContext("2d");
        const tilePixel = (x, y, dx = 0, dy = 0) => {
            const px = Math.round(frame.left + frame.width / 2 + (x + .5 - camera.x) * camera.scale + dx);
            const py = Math.round(frame.top + frame.height / 2 + (y + .5 - camera.y) * camera.scale + dy);
            const data = ctx.getImageData(px, py, 1, 1).data;
            return [data[0], data[1], data[2]];
        };
        const channels = hex => [0, 2, 4].map(i => parseInt(hex.replace("#", "").slice(i, i + 2), 16));
        const shade = (hex, target, amount) => channels(hex)
            .map((c, i) => Math.round(c + (channels(target)[i] - c) * amount));
        const field = (hex, t) => {
            const top = shade(hex, "#ffffff", .3), bottom = shade(hex, "#000000", .3);
            return top.map((c, i) => Math.round(c + (bottom[i] - c) * t));
        };
        // #2167: a town is centred on its tile and its name hangs below its pill, so a plain tile is
        // sampled at its lower edge, clear of the name of the town above it. The field is sampled beside
        // the figure near its top edge, from the marker's own box and size tier.
        const markers = window.ic2Map.readMarkers(canvas);
        const markerField = (id, dx) => {
            const marker = markers.find(candidate => candidate.kind === "city" && candidate.id === id);
            const px = Math.round(marker.box.x + marker.box.w / 2 + dx * marker.scale);
            const py = Math.round(marker.box.y + 2.5);
            const data = ctx.getImageData(px, py, 1, 1).data;
            return { rgb: [data[0], data[1], data[2]], t: (py - marker.box.y) / (24 * marker.scale) };
        };
        return {
            plain: tilePixel(204, 111, 0, 12),
            rivalPlain: tilePixel(200, 107, 0, 12),
            romeTown: markerField("b", 10),
            carthageTown: markerField("e", -10)
        };
    });
    assert.deepEqual(samples.plain, samples.rivalPlain,
        "two plain tiles owned by different nations sample the same colour");
    assert.deepEqual(samples.plain, [0x70, 0x99, 0x5c], "plain ground is the terrain colour, not a nation tint");
    for (const [name, actual, hex] of [
        ["Rome", samples.romeTown, "#B71C1C"],
        ["Carthage", samples.carthageTown, "#00479d"]
    ]) {
        // #2170: the field takes the world's own colorHex, shaded like the desktop marker.
        const channels = hex => [0, 2, 4].map(i => parseInt(hex.replace("#", "").slice(i, i + 2), 16));
        const shade = (from, target, amount) => channels(from)
            .map((c, i) => Math.round(c + (channels(target)[i] - c) * amount));
        const top = shade(hex, "#ffffff", .3), bottom = shade(hex, "#000000", .3);
        const expected = top.map((c, i) => Math.round(c + (bottom[i] - c) * actual.t));
        const drift = Math.max(...actual.rgb.map((c, i) => Math.abs(c - expected[i])));
        assert.ok(drift <= 5, `the ${name} town piece is filled with its nation's colour (drift ${drift}: ${JSON.stringify(actual)} against ${JSON.stringify(expected)})`);
    }
    // The map terrain does not change with the scheme (#2041): the same plain tile samples
    // identically after switching to Parchment and re-reading the chrome tokens.
    const groundUnderScheme = await page.locator(".map-viewport").evaluate(canvas => {
        document.documentElement.dataset.scheme = "parchment";
        window.ic2Map.retheme();
        const frame = canvas.getBoundingClientRect();
        const camera = window.ic2Map.readCamera(canvas);
        const data = canvas.getContext("2d").getImageData(
            Math.round(frame.left + frame.width / 2 + (204.5 - camera.x) * camera.scale),
            Math.round(frame.top + frame.height / 2 + (111.5 - camera.y) * camera.scale + 12), 1, 1).data;
        document.documentElement.dataset.scheme = "dark";
        window.ic2Map.retheme();
        return [data[0], data[1], data[2]];
    });
    assert.deepEqual(groundUnderScheme, samples.plain,
        "the plain ground keeps its terrain colour under another scheme");
    // The minimap carries one dot per city in its owner's colour (#2170: the world's own colorHex), capitals larger.
    const cities = [
        { id: "a", x: 202, y: 110, capital: true, fill: "#b71c1c" },
        { id: "b", x: 204, y: 110, capital: false, fill: "#b71c1c" },
        { id: "c", x: 205, y: 114, capital: false, fill: "#b71c1c" },
        { id: "d", x: 196, y: 109, capital: false, fill: "#b71c1c" },
        { id: "e", x: 200, y: 106, capital: false, fill: "#00479d" }
    ];
    const dotProbe = await page.locator(".minimap canvas").evaluate(canvas => {
        const box = canvas.getBoundingClientRect();
        const scale = Math.min(box.width / 400, box.height / 220);
        const left = (box.width - 400 * scale) / 2;
        const top = (box.height - 220 * scale) / 2;
        const dots = (window.mapDrawing.minimapDots ?? []).map(dot => ({
            ...dot, centreX: dot.x + dot.w / 2, centreY: dot.y + dot.h / 2
        }));
        return { scale, left, top, dots };
    });
    const dotAt = city => {
        const x = dotProbe.left + (city.x + .5) * dotProbe.scale;
        const y = dotProbe.top + (city.y + .5) * dotProbe.scale;
        return dotProbe.dots.find(dot => dot.fill === city.fill &&
            Math.hypot(dot.centreX - x, dot.centreY - y) <= 1.2);
    };
    for (const city of cities)
        assert.ok(dotAt(city), `city ${city.id} has a minimap dot in its nation's colour`);
    assert.ok(dotAt(cities[0]).w > dotAt(cities[1]).w, "the capital's minimap dot is larger than a town's");
    await page.getByRole("button", { name: "Fit map" }).click();
    await page.getByText("L1 Whole").waitFor();
    assert.equal(new Set((await drawing(page)).icons).size, 3, "overview chips distinguish capitals, armies and fleets");
    assert.deepEqual(await readCamera(page), { x: 200, y: 110, scale: (1100 - 32) / 400 });
    await assertMinimap(page, size);
    console.log("The 400 × 220 reference fit and selected-force label clearance passed.");
}

export async function checkClassicalCampaign(page, url) {
    await page.goto(url);
    const classical = page.getByRole("button", { name: /Classical Mediterranean, 270 BC/ });
    await classical.click();
    assert.match(await classical.textContent(), /15 seats/);
    assert.equal(await page.locator("#seat option").count(), 15);
    assert.equal(await page.locator("#seat").inputValue(), "rome");
    await page.getByRole("button", { name: "Begin", exact: true }).click();
    await page.getByText("L3 Local", { exact: true }).waitFor();
    assert.deepEqual(await readCamera(page), { x: 179.5, y: 41.5, scale: 32 });
    await page.waitForFunction(() => window.ic2.saves.read("mediterranean-270bc", 0)?.summary.year === 270);
    const openingSave = await page.evaluate(() => window.ic2.saves.read("mediterranean-270bc", 0).text);
    const canvas = page.locator(".map-viewport");
    const box = await canvas.boundingBox();
    await page.getByRole("button", { name: "Show rome-strait-army", exact: true }).click();
    const strait = await readCamera(page);
    assert.deepEqual(strait, { x: 206.5, y: 77.5, scale: 32 });
    await afterFrame(page);
    for (const level of ["L3 Local", "L2 Region"]) {
        if (level === "L2 Region")
            await page.getByRole("button", { name: "Zoom out", exact: true }).click();
        await page.getByText(level, { exact: true }).waitFor();
        const view = await drawing(page);
        assert.ok(view.labels.some(label => label.text === "Messana"));
        for (const [index, label] of view.labels.entries())
            assert.ok(view.labels.slice(index + 1).every(other => !overlaps(label, other)), `Messana label ${label.text} is clear`);
        if (view.selection)
            assert.ok(view.labels.every(label => !overlaps(label, view.selection)), "labels clear the selected Roman detachment");
    }
    await page.keyboard.press("Backspace");
    assert.deepEqual(await readCamera(page), strait);

    const clickCarrier = () => page.mouse.click(box.x + box.width / 2 - strait.scale,
        box.y + box.height / 2 + strait.scale);
    const selectedForce = page.locator("#force");
    await clickCarrier();
    const selectFleet = page.getByRole("button", { name: "Select fleet", exact: true });
    await selectFleet.waitFor();
    assert.equal(await selectedForce.inputValue(), "rome-strait-army", "the boarding preview preserves the army selection");
    await selectFleet.click();
    assert.equal(await selectedForce.inputValue(), "rome-strait-fleet", "the fleet remains selectable");
    await selectedForce.selectOption("rome-strait-army");
    await clickCarrier();
    await page.getByRole("button", { name: "Embark army", exact: true }).click();
    await page.getByText(/naval.embark-army accepted/).waitFor();
    assert.equal(await selectedForce.inputValue(), "rome-strait-fleet", "boarding selects the carrier");
    await page.getByRole("button", { name: /End turn/ }).click();
    await page.locator("#report-count").waitFor();
    await page.getByRole("button", { name: "Close report", exact: true }).click();
    await page.locator("#force").selectOption("rome-strait-fleet");
    assert.match(await page.locator('[data-fact="fleet.repair"]').textContent(), /\d+%/);
    assert.match(await page.locator('[data-fact="fleet.supply"]').textContent(), /tons.*%/);
    await page.getByRole("heading", { name: "Army aboard", exact: true }).waitFor();
    assert.match(await page.getByLabel("Army aboard", { exact: true }).textContent(), /4,600/);
    const scuttle = page.getByText("Scuttle fleet", { exact: true });
    await scuttle.click();
    await page.getByText("A fleet cannot be scuttled while it is carrying an army.", { exact: true }).waitFor();
    assert.equal(await page.getByRole("button", { name: "Confirm scuttle", exact: true }).count(), 0);
    await scuttle.click();
    await checkForceRemoval(page, {
        forceId: "rome-strait-army", collection: "armies", title: "Disband carried army",
        cityId: "rhegium", confirm: "Confirm disband", kind: "armies.disband-army", carrierId: "rome-strait-fleet"
    });
    await page.getByRole("heading", { name: "Army aboard", exact: true }).waitFor();
    const fleetCamera = await readCamera(page);
    const click = (x, y) => page.mouse.click(
        box.x + box.width / 2 + (x + .5 - fleetCamera.x) * fleetCamera.scale,
        box.y + box.height / 2 + (y + .5 - fleetCamera.y) * fleetCamera.scale
    );
    await click(204, 79);
    await page.waitForFunction(() => document.querySelector("#order-cost")?.textContent.includes("(204, 79)"));
    await click(204, 79);
    await page.locator("#order-cost").waitFor({ state: "detached" });
    const chooseLanding = page.getByRole("button", { name: "Choose landing tile", exact: true });
    const hint = page.locator(".map-order").filter({ hasText: "Choose a highlighted landing tile." });
    await chooseLanding.click();
    await hint.waitFor();
    await page.keyboard.press("Escape");
    await hint.waitFor({ state: "hidden" });
    await chooseLanding.click();
    await hint.waitFor();
    await click(204, 79);
    await page.getByText("Choose a highlighted landing tile near the fleet.", { exact: true }).waitFor();
    await click(203, 79);
    await page.getByRole("button", { name: "Land army", exact: true }).waitFor();
    await page.getByRole("heading", { name: "Army aboard", exact: true }).waitFor();
    await click(203, 79);
    await page.getByText(/naval.disembark-army accepted/).waitFor();
    assert.deepEqual(await readCamera(page), fleetCamera, "moving and landing preserve the camera");
    await page.getByRole("button", { name: "Save", exact: true }).click();
    await page.getByText("Saved in this browser.", { exact: true }).waitFor();
    const saves = await page.evaluate(() => {
        const classical = window.ic2.saves.read("mediterranean-270bc", 1);
        const army = JSON.parse(classical.text).save.state.armies.find(army => army.id === "rome-strait-army");
        return { year: classical.summary.year, x: army.x, y: army.y, italy: window.ic2.saves.read("italy-500bc", 1)?.summary.year };
    });
    assert.deepEqual(saves, { year: 270, x: 203, y: 79, italy: 500 });
    console.log("Classical 270 BC browser opening, Messana labels, Strait crossing and campaign save isolation passed.");
    await checkForceSupport(page);
    await checkForceOrganization(page);
    await checkUnitManagement(page);
    await page.locator("#force").selectOption("rome-strait-army");
    await page.getByText("Disband army", { exact: true }).click();
    await page.getByText("An army must be near its own city to disband.", { exact: true }).waitFor();
    assert.equal(await page.getByRole("button", { name: "Confirm disband", exact: true }).count(), 0);
    await page.locator("#force").selectOption("rome-army-1");
    await checkForceRemoval(page, {
        forceId: "rome-army-1", collection: "armies", title: "Disband army",
        cityId: "rome", confirm: "Confirm disband", kind: "armies.disband-army"
    });
    await page.locator("#force").selectOption("rome-strait-fleet");
    await checkForceRemoval(page, {
        forceId: "rome-strait-fleet", collection: "fleets", title: "Scuttle fleet",
        cityId: "rhegium", confirm: "Confirm scuttle", kind: "naval.scuttle-fleet"
    });
    console.log("Browser army disband, carried army disband, and fleet scuttle preserve previews, recover resources and support Undo.");
    await checkStackedEmbark(page, openingSave);
    await checkMercenaryHiring(page, openingSave);
    await checkRecruitmentQueue(page, openingSave);
    await checkShipbuilding(page, openingSave);
    await checkFortification(page, openingSave);
    await checkDockedFleetRefusal(page, openingSave);
    await checkNavalBattleReport(page, openingSave);
    await checkPowerlessSiegeRefusal(page, openingSave);
    await checkSiegeReport(page, openingSave);
    await checkStormReport(page, openingSave);
    await checkFleetLaunchReport(page, openingSave);
}

async function checkPowerlessSiegeRefusal(page, openingSave) {
    const button = name => page.getByRole("button", { name, exact: true });
    const fixture = JSON.parse(openingSave);
    const state = fixture.save.state;
    const city = state.cities.find(candidate => candidate.id === "messana");
    const army = state.armies.find(candidate => candidate.id === "rome-strait-army");
    Object.assign(army, { x: city.x - 1, y: city.y, coveredTileCode: 2, morale: 100,
        units: [{ ...army.units[0], unitTypeId: "heavy_infantry", troops: 79 }] });
    const rome = state.relations.nationIds.indexOf(army.nation);
    const defender = state.relations.nationIds.indexOf(city.owner);
    state.relations.matrix[rome][defender] = state.relations.matrix[defender][rome] = 0;
    await button("Menu").click();
    await page.getByLabel("Import save file").setInputFiles({
        name: "powerless-siege.json", mimeType: "application/json", buffer: Buffer.from(JSON.stringify(fixture))
    });
    await page.getByText("Saved game imported.", { exact: true }).waitFor();
    await button(`Show ${army.id}`).click();
    const camera = await readCamera(page);
    const box = await page.locator(".map-viewport").boundingBox();
    await page.mouse.click(box.x + box.width / 2 + camera.scale, box.y + box.height / 2);
    const target = page.getByRole("region", { name: "Order confirmation" });
    await target.waitFor();
    assert.equal(await target.getByRole("button", { name: "Besiege Messana" }).count(), 0);
    assert.match(await target.textContent(), /This army has no siege strength/);
    await button("Save").click();
    await page.getByText("Saved in this browser.", { exact: true }).waitFor();
    const saved = await page.evaluate(() => JSON.parse(window.ic2.saves.read("mediterranean-270bc", 1).text).save.state);
    assert.deepEqual(saved, state, "a refused siege changes neither diplomacy nor the campaign");
    console.log("A powerless siege at peace shows the refusal before any declaration or order.");
}

async function checkDockedFleetRefusal(page, openingSave) {
    const button = name => page.getByRole("button", { name, exact: true });
    const fixture = JSON.parse(openingSave);
    const state = fixture.save.state;
    const attacker = state.fleets.find(fleet => fleet.id === "rome-strait-fleet");
    const defender = state.fleets.find(fleet => fleet.id === "carthage-fleet-1");
    Object.assign(attacker, { x: defender.x - 1, y: defender.y, coveredTileCode: 0 });
    const rome = state.relations.nationIds.indexOf(attacker.nation);
    const carthage = state.relations.nationIds.indexOf(defender.nation);
    state.relations.matrix[rome][carthage] = state.relations.matrix[carthage][rome] = 0;
    await button("Menu").click();
    await page.getByLabel("Import save file").setInputFiles({
        name: "docked-fleet-refusal.json", mimeType: "application/json", buffer: Buffer.from(JSON.stringify(fixture))
    });
    await page.getByText("Saved game imported.", { exact: true }).waitFor();
    await button(`Show ${attacker.id}`).click();
    const camera = await readCamera(page);
    const box = await page.locator(".map-viewport").boundingBox();
    await page.mouse.click(box.x + box.width / 2 + camera.scale, box.y + box.height / 2);
    const target = page.getByRole("region", { name: "Order confirmation" });
    await target.waitFor();
    assert.equal(await target.getByRole("button", { name: "Attack Carthage" }).count(), 0);
    assert.match(await target.textContent(), /cannot attack a fleet docked at its own city/i);
    await button("Save").click();
    await page.getByText("Saved in this browser.", { exact: true }).waitFor();
    const saved = await page.evaluate(() => JSON.parse(window.ic2.saves.read("mediterranean-270bc", 1).text).save.state);
    assert.deepEqual(saved, state, "a protected fleet changes neither diplomacy nor the campaign");
    console.log("A docked neutral fleet shows the port refusal before any attack or war confirmation.");
}

async function checkFleetLaunchReport(page, openingSave) {
    const button = name => page.getByRole("button", { name, exact: true });
    const fixture = JSON.parse(openingSave);
    const state = fixture.save.state;
    const port = state.cities.find(city => city.id === "rhegium");
    const fleetId = "rome-launch-report";
    state.fleets.push({ id: fleetId, nation: port.owner, x: 0, y: 0, moves: 0, ships: 12, conditionPercent: 0,
        money: 0, supplyTons: 0, constructionTicksRemaining: 1, buildCityId: port.id, carriedArmyId: null, coveredTileCode: null });
    await button("Menu").click();
    await page.getByLabel("Import save file").setInputFiles({
        name: "launch-report.json", mimeType: "application/json", buffer: Buffer.from(JSON.stringify(fixture))
    });
    await page.getByText("Saved game imported.", { exact: true }).waitFor();
    await page.getByRole("button", { name: /End turn/ }).click();
    const announcement = page.locator("[data-report-entry]").filter({ hasText: `Rome finishes a new fleet at ${port.name}.` });
    await announcement.waitFor();
    await page.waitForFunction(() => window.ic2.saves.read("mediterranean-270bc", 0)?.summary.turn === 1);
    const bookkeeping = page.locator("[data-report-entry]").filter({ hasText: `Fleet launched · Fleet Id ${fleetId}` });
    const bookkeepingNumber = Number(await bookkeeping.getAttribute("data-report-entry"));
    const number = Number(await announcement.getAttribute("data-report-entry"));
    const pins = await page.locator(".map-viewport").evaluate(canvas => window.ic2Map.readPins(canvas));
    assert.ok(!pins.some(pin => pin.number === bookkeepingNumber), "the bookkeeping row never pins the unlaunched position");
    assert.ok(await bookkeeping.evaluate(row => row.closest("details")?.open === false), "the bookkeeping row is folded");
    assert.deepEqual(pins.find(pin => pin.number === number), { number, x: port.x, y: port.y });
    await announcement.getByRole("button", { name: `Show event ${number} on map`, exact: true }).click();
    await page.waitForFunction(({ x, y }) => {
        const view = window.ic2Map.readCamera(document.querySelector(".map-viewport"));
        return view.x === x + .5 && view.y === y + .5;
    }, { x: port.x, y: port.y });
    const launched = await page.evaluate(id => JSON.parse(window.ic2.saves.read("mediterranean-270bc", 0).text)
        .save.state.fleets.find(fleet => fleet.id === id), fleetId);
    assert.ok(launched && launched.constructionTicksRemaining == null &&
        Math.max(Math.abs(launched.x - port.x), Math.abs(launched.y - port.y)) === 1);
    console.log("Fleet launch announcements link to the port while the bookkeeping entry stays folded and unpinned.");
}

async function checkStormReport(page, openingSave) {
    const button = name => page.getByRole("button", { name, exact: true });
    const fixture = JSON.parse(openingSave);
    const fleet = fixture.save.state.fleets.find(piece => piece.id === "rome-strait-fleet");
    fleet.conditionPercent = 39;
    await button("Menu").click();
    await page.getByLabel("Import save file").setInputFiles({
        name: "storm-report.json", mimeType: "application/json", buffer: Buffer.from(JSON.stringify(fixture))
    });
    await page.getByText("Saved game imported.", { exact: true }).waitFor();
    await page.getByRole("button", { name: /End turn/ }).click();
    const card = page.locator("[data-report-entry]").filter({ hasText: "A fleet belonging to Rome is lost at sea." });
    await card.waitFor();
    await page.waitForFunction(() => window.ic2.saves.read("mediterranean-270bc", 0)?.summary.turn === 1);
    const number = Number(await card.getAttribute("data-report-entry"));
    const pins = await page.locator(".map-viewport").evaluate(canvas => window.ic2Map.readPins(canvas));
    assert.deepEqual(pins.find(pin => pin.number === number), { number, x: fleet.x, y: fleet.y });
    await card.getByRole("button", { name: `Show event ${number} on map`, exact: true }).click();
    await page.waitForFunction(({ x, y }) => {
        const view = window.ic2Map.readCamera(document.querySelector(".map-viewport"));
        return view.x === x + .5 && view.y === y + .5;
    }, { x: fleet.x, y: fleet.y });
    await button("Save").click();
    await page.getByText("Saved in this browser.", { exact: true }).waitFor();
    const remaining = await page.evaluate(() => JSON.parse(window.ic2.saves.read("mediterranean-270bc", 1).text).save.state.fleets);
    assert.ok(!remaining.some(piece => piece.id === fleet.id), "the pin marks the site after the fleet disappears");
    console.log("Storm loss reports retain the exact sea tile and link to it after the fleet is removed.");
}

async function checkSiegeReport(page, openingSave) {
    const button = name => page.getByRole("button", { name, exact: true });
    const readSave = () => page.evaluate(() => window.ic2.saves.read("mediterranean-270bc", 1).text);
    for (const [troops, captured] of [[900, false], [50000, true]]) {
        const fixture = JSON.parse(openingSave);
        const state = fixture.save.state;
        const attacker = state.armies.find(army => army.id === "rome-strait-army");
        const city = state.cities.find(candidate => candidate.id === "messana");
        Object.assign(attacker, { x: city.x - 1, y: city.y, coveredTileCode: 2, morale: 100,
            units: [{ ...attacker.units[0], troops }] });
        await button("Menu").click();
        await page.getByLabel("Import save file").setInputFiles({
            name: "siege-report.json", mimeType: "application/json", buffer: Buffer.from(JSON.stringify(fixture))
        });
        await page.getByText("Saved game imported.", { exact: true }).waitFor();
        await button(`Show ${attacker.id}`).click();
        const camera = await readCamera(page);
        const box = await page.locator(".map-viewport").boundingBox();
        await page.mouse.click(box.x + box.width / 2 + camera.scale, box.y + box.height / 2);
        await button("Besiege Messana").click();
        const card = page.locator("[data-report-entry]").filter({ hasText: /Siege at Messana/ });
        await card.waitFor();
        await button("Save").click();
        await page.getByText("Saved in this browser.", { exact: true }).waitFor();
        const afterSiege = await readSave();
        const after = JSON.parse(afterSiege).save.state;
        assert.equal(after.cities.find(candidate => candidate.id === city.id).owner, captured ? attacker.nation : city.owner);
        const surviving = after.armies.find(army => army.id === attacker.id)?.units.reduce((total, unit) => total + unit.troops, 0) ?? 0;
        const losses = troops - surviving;
        assert.ok(losses > 0);
        const report = await card.textContent();
        assert.ok(report.includes(captured ? "Rome captured Messana." : "Messana held."), report);
        assert.ok(report.includes(`Rome lost ${losses} ${losses === 1 ? "troop" : "troops"}`), report);
        await card.getByRole("button", { name: /Show event \d+ on map/ }).click();
        await page.waitForFunction(({ x, y }) => {
            const view = window.ic2Map.readCamera(document.querySelector(".map-viewport"));
            return view.x === x + .5 && view.y === y + .5;
        }, { x: city.x, y: city.y });
        await page.keyboard.press("Backspace");
        assert.deepEqual(await readCamera(page), camera);
        const owner = captured ? "Rome" : "Mamertines";
        await card.getByRole("button", { name: "Inspect Messana", exact: true }).press("Enter");
        await page.getByRole("heading", { name: `Messana · ${owner}`, exact: true }).waitFor();
        assert.equal(await page.locator('[data-fact="city.controlled_by"] dd').textContent(), owner);
        assert.equal(await page.locator(".town-orders").count(), captured ? 1 : 0);
        assert.deepEqual(await readCamera(page), { ...camera, x: city.x + .5, y: city.y + .5 });
        await button("Save").click();
        await page.getByText("Saved in this browser.", { exact: true }).waitFor();
        assert.equal(await readSave(), afterSiege, "inspecting the besieged city leaves the saved campaign unchanged");
        await button("Report").click();
        await card.waitFor();
    }
    console.log("Siege reports match the outcome and losses, and open the city dock without changing campaign state.");
}

async function checkNavalBattleReport(page, openingSave) {
    const button = name => page.getByRole("button", { name, exact: true });
    const fixture = JSON.parse(openingSave);
    const state = fixture.save.state;
    const attacker = state.fleets.find(fleet => fleet.id === "rome-strait-fleet");
    const defender = state.fleets.find(fleet => fleet.nation === "carthage" && !fleet.carriedArmyId);
    const cargo = state.armies.find(army => army.id === "rome-strait-army");
    const siegeArmies = ["rome-siege-report", "rome-second-siege-report"];
    for (const id of siegeArmies)
        state.armies.push({ ...cargo, id, x: 203, y: 78, coveredTileCode: 2 });
    Object.assign(attacker, { x: 204, y: 79, ships: 50, conditionPercent: 100, carriedArmyId: cargo.id });
    Object.assign(defender, { x: 205, y: 79, ships: 32, conditionPercent: 100 });
    Object.assign(cargo, { x: attacker.x, y: attacker.y, moves: 0, coveredTileCode: null, aboardFleetId: attacker.id });
    const nationIndex = id => state.relations.nationIds.indexOf(id);
    const setRelation = (a, b, code) => {
        state.relations.matrix[nationIndex(a)][nationIndex(b)] = state.relations.matrix[nationIndex(b)][nationIndex(a)] = code;
    };
    for (const id of state.relations.nationIds.filter(id => id !== "carthage")) {
        if (state.relations.matrix[nationIndex("carthage")][nationIndex(id)] === 2)
            setRelation("carthage", id, 0);
    }
    setRelation("rome", "carthage", 0);
    setRelation("rome", "syracuse", 1);
    setRelation("rome", "mamertines", 0);
    setRelation("carthage", "syracuse", 2);
    setRelation("syracuse", "mamertines", 2);
    await button("Menu").click();
    await page.getByLabel("Import save file").setInputFiles({
        name: "naval-battle-report.json", mimeType: "application/json", buffer: Buffer.from(JSON.stringify(fixture))
    });
    await page.getByText("Saved game imported.", { exact: true }).waitFor();
    const warning = "This declares war on Carthage and Syracuse. It ends trade with Syracuse.";
    await page.getByRole("button", { name: /Carthage · Peace/ }).click();
    const diplomacy = page.getByRole("region", { name: "Diplomacy" });
    await diplomacy.getByRole("button", { name: "Declare war…", exact: true }).click();
    assert.ok(await diplomacy.getByText(warning, { exact: true }).isVisible(), "the diplomacy warning names the new wars and ended trade");
    await button("Save").click();
    await page.getByText("Saved in this browser.", { exact: true }).waitFor();
    const readSave = () => page.evaluate(() => JSON.parse(window.ic2.saves.read("mediterranean-270bc", 1).text).save.state);
    assert.deepEqual(await readSave(), state, "previewing the declaration changes no campaign state");
    await diplomacy.getByRole("button", { name: "Cancel", exact: true }).click();
    await button(`Show ${attacker.id}`).click();
    const camera = await readCamera(page);
    const box = await page.locator(".map-viewport").boundingBox();
    await page.mouse.click(box.x + box.width / 2 + camera.scale, box.y + box.height / 2);
    await page.getByRole("region", { name: "Order confirmation" }).getByText(warning, { exact: true }).waitFor();
    await button("Attack Carthage").click();
    const card = page.locator("[data-report-entry]").filter({ hasText: /Naval battle · Rome and Carthage · Rome won/ });
    await card.waitFor();
    await button("Save").click();
    await page.getByText("Saved in this browser.", { exact: true }).waitFor();
    const after = await readSave();
    const romeRelations = after.relations.matrix[nationIndex("rome")];
    assert.deepEqual(["carthage", "syracuse", "mamertines"].map(id => romeRelations[nationIndex(id)]), [3, 3, 0],
        "the target and its direct ally enter the war, and the second-hop ally stays at peace");
    const remainingShips = id => after.fleets.find(fleet => fleet.id === id)?.ships ?? 0;
    const countTroops = army => army?.units.reduce((total, unit) => total + unit.troops, 0) ?? 0;
    const romanShipsLost = attacker.ships - remainingShips(attacker.id);
    const carthaginianShipsLost = defender.ships - remainingShips(defender.id);
    const romanTroopsLost = countTroops(cargo) - countTroops(after.armies.find(army => army.id === cargo.id));
    assert.ok(romanShipsLost > 0 && carthaginianShipsLost > 0 && romanTroopsLost > 0, "the fixture loses ships and troops");
    const ships = lost => `${lost} ${lost === 1 ? "ship" : "ships"}`;
    const text = await card.textContent();
    assert.ok(text.includes(`Rome lost ${ships(romanShipsLost)}`), text);
    assert.ok(text.includes(`Carthage lost ${ships(carthaginianShipsLost)}`), text);
    assert.ok(text.includes(`Rome lost ${romanTroopsLost} troops aboard`), text);
    await card.getByRole("button", { name: /Show event \d+ on map/ }).click();
    await page.waitForFunction(({ x, y }) => {
        const view = window.ic2Map.readCamera(document.querySelector(".map-viewport"));
        return view.x === x + .5 && view.y === y + .5;
    }, { x: defender.x, y: defender.y });
    const siege = page.locator("[data-report-entry]").filter({ hasText: /Siege at Messana/ });
    for (const id of siegeArmies) {
        await button("Close report").click();
        await button("Realm").click();
        await button(`Show ${id}`).click();
        await page.mouse.click(box.x + box.width / 2 + camera.scale, box.y + box.height / 2);
        await button("Besiege Messana").click();
        await siege.waitFor();
    }
    const history = page.getByLabel("Report history");
    assert.deepEqual(await history.locator("option").allTextContents(), [
        "Turn 0 · Besiege Messana (2)", "Turn 0 · Besiege Messana (1)", "Turn 0 · Attack Carthage"
    ]);
    await history.selectOption({ label: "Turn 0 · Attack Carthage" });
    await card.waitFor();
    assert.equal(await siege.count(), 0);
    console.log("Naval battle results and same-turn history labels passed.");
}

async function checkFortification(page, openingSave) {
    const button = name => page.getByRole("button", { name, exact: true });
    const treasuryChange = () => page.locator(".treasury-change").textContent();
    const opening = JSON.parse(openingSave).save.state;
    const city = opening.cities.find(candidate => candidate.id === "rome");
    const nation = state => state.nations.find(candidate => candidate.id === city.owner);
    await button("Menu").click();
    await page.getByLabel("Import save file").setInputFiles({
        name: "fortification-quote.json", mimeType: "application/json", buffer: Buffer.from(openingSave)
    });
    await page.getByText("Saved game imported.", { exact: true }).waitFor();
    assert.equal(await treasuryChange(), "(0 this turn)", "a native import starts the comparison at its loaded balance");
    await button(`Show ${city.name}`).click();
    const panel = page.getByRole("region", { name: "Fortification" });
    assert.ok(!(await panel.isVisible()), "fortification controls are hidden on first selecting a city");
    await openTownOrder(page, "Fortification");
    const field = key => panel.locator(`[data-fortification="${key}"] dd`);
    const size = panel.getByRole("slider", { name: "Fortification points", exact: true });
    const order = button("Fortify city");
    const { cityOrders } = await page.evaluate(async () => (await fetch("data/rulesets/mediterranean-270bc.json")).json());
    const rule = cityOrders.orders.find(candidate => candidate.id === "fortify");
    const cap = cityOrders.fortifyWeeklyPointCap;
    assert.equal(await size.getAttribute("max"), String(rule.maxPercent - city.fortificationCode));
    assert.ok(await order.isDisabled());
    const stage = async () => {
        await button("Increase fortification by 10").click();
        await button("Increase Fortification points").click();
        await button("Increase Fortification points").click();
    };
    await stage();
    const points = Number(await size.inputValue());
    assert.equal(points, 12);
    const cost = points * city.populationThousands * rule.costPerPointPerPopulationThousand;
    const talents = amount => `${amount.toLocaleString("en-US")} talents`;
    assert.equal(await field("current").textContent(), `${city.fortificationCode}%`);
    assert.equal(await field("target").textContent(), `${city.fortificationCode + points}%`);
    assert.equal(await field("time").textContent(), `${Math.ceil(points / cap)} turns`);
    assert.equal(await field("cost").textContent(), talents(cost));
    assert.equal(await field("treasury").textContent(), talents(nation(opening).treasury - cost));
    const save = async () => {
        await button("Save").click();
        await page.getByText("Saved in this browser.", { exact: true }).waitFor();
        return page.evaluate(() => JSON.parse(window.ic2.saves.read("mediterranean-270bc", 1).text).save.state);
    };
    const before = await save();
    assert.deepEqual(before, opening, "the fortification preview does not charge the city or treasury");
    const accept = async () => {
        await order.click();
        await page.locator("#result").filter({ hasText: "city.order accepted." }).waitFor();
        await field("pending").waitFor();
    };
    await accept();
    assert.equal(await treasuryChange(), `(-${cost} this turn)`, "the treasury change matches the paid order");
    assert.equal(await field("pending").textContent(), String(points));
    assert.equal(await order.count(), 0, "a second order is unavailable while construction is active");
    const ordered = await save();
    assert.equal(ordered.cities.find(candidate => candidate.id === city.id).fortificationCode,
        city.fortificationCode + points * rule.inProgressEncodingRadix);
    assert.equal(nation(ordered).treasury, nation(before).treasury - cost);
    await button("Undo").click();
    await page.locator("#result").filter({ hasText: "Your last strategic action was undone." }).waitFor();
    assert.equal(await treasuryChange(), "(0 this turn)", "Undo restores the treasury change");
    assert.deepEqual(await save(), before, "Undo restores the city and treasury");
    await stage();
    await accept();
    await save();
    await button("Reload save").click();
    await page.getByText("Saved campaign reloaded.", { exact: true }).waitFor();
    assert.equal(await treasuryChange(), `(-${cost} this turn)`, "a mid-turn slot restores its starting balance");
    await page.getByRole("button", { name: /End turn/ }).click();
    await page.locator("#report-count").waitFor();
    assert.equal(await treasuryChange(), "(0 this turn)", "a new turn starts a new treasury comparison");
    await button("Close report").click();
    assert.match(await page.locator('[data-fact="city.fortification"] dd').textContent(), /under construction/);
    await openTownOrder(page, "Fortification");
    await field("pending").waitFor();
    assert.equal(await field("pending").textContent(), String(points - cap));
    assert.equal(await field("current").textContent(), `${city.fortificationCode + cap}%`);
    assert.equal(await field("time").textContent(), "1 turn");
    console.log("Fortification progress and treasury change through payment, Undo, reload and End turn passed.");
}

async function checkShipbuilding(page, openingSave) {
    const button = name => page.getByRole("button", { name, exact: true });
    const opening = JSON.parse(openingSave).save.state;
    const port = opening.cities.find(city => city.id === "rhegium");
    await button("Menu").click();
    await page.getByLabel("Import save file").setInputFiles({
        name: "shipbuilding-quote.json", mimeType: "application/json", buffer: Buffer.from(openingSave)
    });
    await page.getByText("Saved game imported.", { exact: true }).waitFor();
    await page.locator(".realm-towns > summary").click();
    await button(`Show ${port.name}`).click();
    await openTownOrder(page, "Shipbuilding");
    const section = page.getByRole("region", { name: "Shipbuilding" });
    const slider = section.getByRole("slider", { name: "Ships", exact: true });
    const build = section.getByRole("button", { name: "Build fleet", exact: true });
    const quote = field => section.locator(`[data-shipbuilding="${field}"] dd`);
    const ruleset = await page.evaluate(async () => (await fetch("data/rulesets/mediterranean-270bc.json")).json());
    const { naval, economy } = ruleset;
    assert.equal(await slider.getAttribute("min"), String(naval.orderMinShips));
    assert.equal(await slider.getAttribute("max"), String(naval.orderMaxShips));
    await slider.press("End");
    assert.equal(await slider.inputValue(), String(naval.orderMaxShips));
    await slider.press("Home");
    await button("Increase Ships").click();
    await button("Increase ships by 10").click();
    await button("Decrease ships by 10").click();
    const ships = naval.orderMinShips + 1;
    assert.equal(await slider.inputValue(), String(ships));
    const initialCost = ships * naval.buildCostPerShip;
    const talents = amount => `${amount.toLocaleString("en-US")} talents`;
    assert.equal(await quote("initial").textContent(), talents(initialCost));
    assert.equal(await quote("upkeep").textContent(), talents(ships * economy.shipUpkeepPerQuarter));
    assert.equal(await quote("capacity").textContent(), `${(ships * naval.transportTroopsPerShip).toLocaleString("en-US")} troops`);
    assert.equal(await quote("duration").textContent(), `${naval.constructionTicks} weeks`);
    const nation = state => state.nations.find(candidate => candidate.id === port.owner);
    assert.equal(await quote("treasury").textContent(), talents(nation(opening).treasury - initialCost));
    const save = async () => {
        await button("Save").click();
        await page.getByText("Saved in this browser.", { exact: true }).waitFor();
        return page.evaluate(() => JSON.parse(window.ic2.saves.read("mediterranean-270bc", 1).text).save.state);
    };
    const before = await save();
    assert.deepEqual(before, opening, "sizing and quoting a fleet doesn't change the campaign");
    await build.click();
    const result = page.locator("#result");
    await result.filter({ hasText: "naval.order-fleet accepted." }).waitFor();
    await section.getByText(`${ships} ships under construction · ${naval.constructionTicks} weeks remaining`, { exact: true }).waitFor();
    assert.match(await page.locator(".town-orders > summary").textContent(), /Fleet under construction/);
    assert.equal(await build.count(), 0, "a busy port can only show the active order");
    const after = await save();
    const fleet = after.fleets.find(candidate => !before.fleets.some(original => original.id === candidate.id));
    assert.deepEqual([fleet.ships, fleet.buildCityId, fleet.constructionTicksRemaining],
        [ships, port.id, naval.constructionTicks]);
    assert.equal(nation(after).treasury, nation(before).treasury - initialCost);
    await button("Undo").click();
    await result.filter({ hasText: "Your last strategic action was undone." }).waitFor();
    assert.deepEqual(await save(), before, "Undo restores the port and treasury");
    console.log("Shipbuilding sizing, quoted costs, busy port, and Undo passed.");
}

async function checkRecruitmentQueue(page, openingSave) {
    const button = name => page.getByRole("button", { name, exact: true });
    const native = JSON.parse(openingSave);
    const state = native.save.state;
    const nation = campaign => campaign.nations.find(piece => piece.id === "rome");
    const army = campaign => campaign.armies.find(piece => piece.id === "rome-army-1");
    const city = state.cities.find(piece => piece.id === "rome");
    const training = { targetCityId: city.id, unitTypeId: "heavy_infantry", troops: 1200, stateCode: 4 };
    const ready = { ...training, troops: 1600, stateCode: 24 };
    const otherCity = { ...training, targetCityId: "rhegium", troops: 1300 };
    nation(state).recruitmentSlots = [otherCity, training, ready];
    await button("Menu").click();
    await page.getByLabel("Import save file").setInputFiles({
        name: "recruitment-queue.json", mimeType: "application/json", buffer: Buffer.from(JSON.stringify(native))
    });
    await page.getByText("Saved game imported.", { exact: true }).waitFor();
    await button("Orders").click();
    await page.locator("#force").selectOption(army(state).id);
    const canvas = page.locator(".map-viewport");
    await canvas.press("ArrowRight");
    await canvas.press("ArrowDown");
    await canvas.press("Enter");
    assert.match(await page.locator(".town-orders > summary").textContent(), /2 regiments queued/);
    await openTownOrder(page, "Recruitment");
    const panel = page.getByRole("list", { name: `Regiments at ${city.name}` });
    const row = index => panel.locator(`[data-recruitment-slot="${index}"]`);
    await panel.waitFor();
    assert.equal(await row(0).count(), 0, "a queue slot from the other city is omitted");
    assert.match(await row(1).textContent(), /Training · \d+ weeks/);
    assert.equal(await row(1).getByRole("button", { name: "Mobilize", exact: true }).count(), 0);
    assert.match(await row(2).textContent(), /Ready · /);
    const save = async () => {
        await button("Save").click();
        await page.getByText("Saved in this browser.", { exact: true }).waitFor();
        return page.evaluate(() => JSON.parse(window.ic2.saves.read("mediterranean-270bc", 1).text).save.state);
    };
    const before = await save();
    const result = page.locator("#result");
    const confirmation = page.getByRole("region", { name: "Recruitment order confirmation" });
    const undo = async () => {
        await button("Undo").click();
        await result.filter({ hasText: "Your last strategic action was undone." }).waitFor();
        assert.deepEqual(await save(), before);
    };
    const disband = row(1).getByRole("button", { name: "Disband recruit", exact: true });
    await disband.click();
    await confirmation.getByText(/recruitment cost is forfeited/).waitFor();
    await confirmation.getByRole("button", { name: "Cancel", exact: true }).click();
    await confirmation.waitFor({ state: "detached" });
    assert.deepEqual(await save(), before);
    await disband.click();
    await button("Confirm disband recruit").click();
    await result.filter({ hasText: "recruitment.disband-recruitment-slot accepted." }).waitFor();
    const afterDisband = nation(await save());
    assert.deepEqual(afterDisband.recruitmentSlots, [otherCity, ready]);
    assert.equal(afterDisband.treasury, nation(before).treasury);
    assert.ok(afterDisband.mobilizedPercent < nation(before).mobilizedPercent);
    await undo();

    await row(2).getByRole("button", { name: "Mobilize", exact: true }).click();
    await confirmation.getByText(/join rome-army-1/).waitFor();
    assert.deepEqual(await save(), before, "mobilization preview leaves the queue and army unchanged");
    await button("Confirm mobilize").click();
    await result.filter({ hasText: "recruitment.mobilize-recruit-slot accepted." }).waitFor();
    const afterMobilize = await save();
    assert.deepEqual(nation(afterMobilize).recruitmentSlots, [otherCity, training]);
    const built = army(afterMobilize).units.at(-1);
    assert.deepEqual([built.unitTypeId, built.troops], [ready.unitTypeId, ready.troops]);
    await undo();
    console.log("City queue readiness, slot-safe disbanding, mobilization preview, and Undo passed.");
}

async function checkMercenaryHiring(page, openingSave) {
    const button = name => page.getByRole("button", { name, exact: true });
    const native = JSON.parse(openingSave);
    const state = native.save.state;
    const army = state.armies.find(piece => piece.id === "rome-army-1");
    const rome = state.cities.find(city => city.id === "rome");
    army.money = 30;
    const offer = { slotIndex: 3, x: rome.x, y: rome.y, nameLabel: 1, unitTypeId: "heavy_cavalry", troops: 960, quality: 9 };
    state.mercenaryPool = [offer, { ...offer, slotIndex: 4, nameLabel: 2, troops: 5000 }];
    await button("Menu").click();
    await page.getByLabel("Import save file").setInputFiles({
        name: "mercenary-hire.json", mimeType: "application/json", buffer: Buffer.from(JSON.stringify(native))
    });
    await page.getByText("Saved game imported.", { exact: true }).waitFor();
    await button("Orders").click();
    await page.locator("#force").selectOption(army.id);
    await page.getByText("Recruit mercenaries", { exact: true }).click();
    const offers = page.getByRole("group", { name: `Offers at ${rome.name}` });
    const hire = button("Hire mercenary unit");
    assert.equal(await hire.count(), 0, "hiring requires an explicit offer choice");
    await offers.locator('[data-mercenary-slot="4"]').click();
    await page.getByText("Your army has too little money to pay these mercenaries.", { exact: true }).waitFor();
    assert.equal(await hire.count(), 0);
    await offers.locator('[data-mercenary-slot="3"]').click();
    const details = page.getByLabel("Mercenary offer details", { exact: true });
    await details.getByText("34 talents", { exact: true }).waitFor();
    await details.getByText("27 talents", { exact: true }).waitFor();
    const save = async () => {
        await button("Save").click();
        await page.getByText("Saved in this browser.", { exact: true }).waitFor();
        return page.evaluate(() => JSON.parse(window.ic2.saves.read("mediterranean-270bc", 1).text).save.state);
    };
    const before = await save();
    assert.deepEqual(before.mercenaryPool, state.mercenaryPool, "choosing an offer leaves the pool intact");
    await hire.click();
    const result = page.locator("#result");
    await result.filter({ hasText: "recruitment.hire-mercenary accepted." }).waitFor();
    await offers.locator('[data-mercenary-slot="3"]').waitFor({ state: "detached" });
    const after = await save();
    const hiredArmy = after.armies.find(piece => piece.id === army.id);
    assert.equal(hiredArmy.units.length, army.units.length + 1);
    const hired = hiredArmy.units.at(-1);
    assert.deepEqual([hired.unitTypeId, hired.troops, hired.quality, hired.mercenaryLabel],
        [offer.unitTypeId, offer.troops, offer.quality, offer.nameLabel]);
    assert.equal(hiredArmy.money, army.money, "hiring checks the purse without charging it");
    assert.deepEqual(after.nations, before.nations, "hiring leaves the treasury and recruitment queues unchanged");
    assert.deepEqual(after.mercenaryPool.map(slot => slot.slotIndex), [4]);
    await button("Undo").click();
    await result.filter({ hasText: "Your last strategic action was undone." }).waitFor();
    assert.deepEqual(await save(), before, "one Undo restores both the offer and the army");
    console.log("Mercenary offer costs, purse refusal, immediate hiring, and Undo passed.");
}

async function checkStackedEmbark(page, openingSave) {
    const button = name => page.getByRole("button", { name, exact: true });
    const native = JSON.parse(openingSave);
    const fleet = native.save.state.fleets.find(piece => piece.id === "rome-strait-fleet");
    native.save.state.fleets.push({ ...fleet, id: "rome-small-transport", ships: 5 });
    const port = native.save.state.cities.find(city => city.id === "rhegium");
    native.save.state.mercenaryPool = [
        { slotIndex: 9, x: port.x, y: port.y, nameLabel: 1, unitTypeId: "heavy_cavalry", troops: 960, quality: 9 }
    ];
    await button("Menu").click();
    await page.getByLabel("Import save file").setInputFiles({
        name: "embark-stack.json", mimeType: "application/json", buffer: Buffer.from(JSON.stringify(native))
    });
    await page.getByText("Saved game imported.", { exact: true }).waitFor();
    for (const id of ["rome-strait-fleet", "rome-small-transport"])
        assert.ok(await button(`Fleet near Rhegion · 25 moves · ${id}`).isVisible());
    await button("Orders").click();
    const force = page.locator("#force");
    await force.selectOption("rome-strait-army");
    await button("Centre selection").click();
    const view = await readCamera(page);
    const box = await page.locator(".map-viewport").boundingBox();
    const clickStack = () => page.mouse.click(box.x + box.width / 2 + (fleet.x + .5 - view.x) * view.scale,
        box.y + box.height / 2 + (fleet.y + .5 - view.y) * view.scale);
    await clickStack();
    await button("Board rome-small-transport").click();
    await page.getByText("The army is too large for this fleet.", { exact: true }).waitFor();
    assert.equal(await button("Embark army").count(), 0);
    assert.equal(await force.inputValue(), "rome-strait-army");
    await clickStack();
    await button("Board rome-strait-fleet").click();
    await button("Embark army").click();
    await page.getByRole("heading", { name: "Army aboard", exact: true }).waitFor();
    assert.equal(await force.inputValue(), "rome-strait-fleet");
    console.log("Stacked transports remain selectable and use the scenario's fleet-capacity rule.");
    await page.getByText("Recruit mercenaries for carried army", { exact: true }).click();
    await page.locator('[data-mercenary-slot="9"]').click();
    await button("Hire mercenary unit").click();
    await page.locator("#result").filter({ hasText: "recruitment.hire-mercenary accepted." }).waitFor();
    await page.getByLabel("Army aboard", { exact: true }).getByText("5,560", { exact: true }).waitFor();
    assert.equal(await force.inputValue(), "rome-strait-fleet");
    console.log("A selected fleet can hire for its carried army from an adjacent port.");
}

async function checkForceRemoval(page, { forceId, collection, title, cityId, confirm, kind, carrierId }) {
    const button = name => page.getByRole("button", { name, exact: true });
    const save = async () => {
        await button("Save").click();
        await page.getByText("Saved in this browser.", { exact: true }).waitFor();
        return page.evaluate(() => JSON.parse(window.ic2.saves.read("mediterranean-270bc", 1).text).save.state);
    };
    const before = await save();
    const force = before[collection].find(piece => piece.id === forceId);
    const city = before.cities.find(piece => piece.id === cityId);
    assert.ok(force && city, `expected the removal fixture to contain ${forceId} and ${cityId}`);
    const nation = state => state.nations.find(piece => piece.id === force.nation);
    const summary = page.getByText(title, { exact: true });
    const panel = page.locator("details").filter({ has: summary });
    await summary.click();
    const preview = panel.getByText(city.name, { exact: true });
    await preview.waitFor();
    assert.deepEqual(await save(), before, "opening the confirmation leaves the save unchanged");
    await panel.getByRole("button", { name: "Cancel", exact: true }).click();
    await preview.waitFor({ state: "hidden" });
    assert.deepEqual(await save(), before, "cancel leaves the force and resources intact");
    await summary.click();
    await panel.getByRole("button", { name: confirm, exact: true }).click();
    const result = page.locator("#result");
    await result.filter({ hasText: `${kind} accepted.` }).waitFor();
    const after = await save();
    assert.equal(after[collection].some(piece => piece.id === forceId), false);
    assert.equal(nation(after).treasury, nation(before).treasury + force.money);
    assert.equal(after.cities.find(piece => piece.id === cityId).supplyTons, city.supplyTons + force.supplyTons);
    if (carrierId)
        assert.ok(after.fleets.find(piece => piece.id === carrierId).carriedArmyId == null, "the carrier survives without cargo");
    await button("Undo").click();
    await result.filter({ hasText: "Your last strategic action was undone." }).waitFor();
    assert.deepEqual(await save(), before, "Undo restores the force and both resource balances");
}

async function checkForceSupport(page) {
    const button = name => page.getByRole("button", { name, exact: true });
    const force = page.locator("#force");
    const readSave = () => page.evaluate(() => window.ic2.saves.read("mediterranean-270bc", 1).text);
    const native = JSON.parse(await readSave());
    const state = native.save.state;
    const army = state.armies.find(army => army.id === "rome-army-1");
    const fleet = state.fleets.find(fleet => fleet.id === "rome-strait-fleet");
    const port = state.cities.find(city => city.id === "rhegium");
    const messana = state.cities.find(city => city.id === "messana");
    Object.assign(army, { supplyTons: 0, money: 100 });
    Object.assign(fleet, { x: 205, y: 78, conditionPercent: 85, supplyTons: 0, money: 100 });
    const relations = state.relations;
    const rome = relations.nationIds.indexOf("rome");
    const mamertines = relations.nationIds.indexOf(messana.owner);
    relations.matrix[rome][mamertines] = relations.matrix[mamertines][rome] = 0;

    await button("Menu").click();
    await page.getByLabel("Import save file").setInputFiles({
        name: "support-check.json", mimeType: "application/json", buffer: Buffer.from(JSON.stringify(native))
    });
    await page.getByText("Saved game imported.", { exact: true }).waitFor();
    await button("Orders").click();
    await force.selectOption(army.id);
    await page.getByText("Supply army", { exact: true }).click();
    const camera = await readCamera(page);
    await button("Take 10 tons").click();
    await page.waitForFunction(() => document.querySelector('[data-fact="army.supply"] dd')?.textContent.startsWith("10 tons"));
    await button("Fund 10").click();
    await page.waitForFunction(() => document.querySelector('[data-fact="army.money"] dd')?.textContent === "110 talents");

    await force.selectOption(fleet.id);
    await page.getByText("Supply fleet", { exact: true }).click();
    const findProvider = async name => {
        const options = await page.locator("#supply-provider option").all();
        for (const option of options)
            if ((await option.textContent()).includes(name))
                return option.getAttribute("value");
        throw new Error(`Supply provider ${name} missing`);
    };
    await page.locator("#supply-provider").selectOption(await findProvider(port.name));
    await button("Take 10 tons").click();
    await page.waitForFunction(() => document.querySelector('[data-fact="fleet.supply"] dd')?.textContent.startsWith("10 tons"));
    await page.locator("#supply-provider").selectOption(await findProvider(messana.name));
    await button("Save").click();
    await page.getByText("Saved in this browser.", { exact: true }).waitFor();
    const beforeStaging = await readSave();
    await button("Add 10 tons").click();
    await page.getByText("10 tons · Cost 2 talents", { exact: true }).waitFor();
    await button("Save").click();
    await page.getByText("Saved in this browser.", { exact: true }).waitFor();
    assert.equal(await readSave(), beforeStaging, "staging a supply purchase leaves the native save unchanged");
    await button("Buy supplies").click();
    await page.waitForFunction(() => document.querySelector('[data-fact="fleet.supply"] dd')?.textContent.startsWith("20 tons"));

    await page.getByText("Repair fleet", { exact: true }).click();
    await page.getByLabel("Repair points").fill("5");
    await page.getByLabel("Repair points").press("Tab");
    await page.getByText("Condition 85% → 90% · Cost 16 talents", { exact: true }).waitFor();
    assert.match(await page.locator('[data-fact="fleet.repair"] dd').textContent(), /85%/);
    await button("Confirm repair").click();
    await page.waitForFunction(() => document.querySelector('[data-fact="fleet.repair"] dd')?.textContent === "90%");
    assert.equal(await page.locator("#moves-left").textContent(), "0");
    assert.deepEqual(await readCamera(page), camera, "supplying and repairing preserve the camera");
    console.log("Army and fleet supply, staged pricing, purse transfers and repair passed.");
}

async function checkForceOrganization(page) {
    const button = name => page.getByRole("button", { name, exact: true });
    const save = async () => {
        await button("Save").click();
        await page.getByText("Saved in this browser.", { exact: true }).waitFor();
        return page.evaluate(() => JSON.parse(window.ic2.saves.read("mediterranean-270bc", 1).text).save.state);
    };
    const initial = await save();
    const force = page.locator("#force");
    for (const kind of ["army", "fleet"]) {
        const collection = kind === "army" ? "armies" : "fleets";
        const parentId = `rome-${kind}-1`;
        const parent = initial[collection].find(piece => piece.id === parentId);
        await force.selectOption(parentId);
        await page.getByText(`Split ${kind}`, { exact: true }).click();
        const stageForce = () => kind === "army"
            ? page.getByRole("group", { name: "Units for the new army" }).locator("label").first().click()
            : button("Increase Ships").click();
        await stageForce();
        await button("Increase Supplies (tons)").click();
        await button("Increase Money (talents)").click();
        assert.deepEqual((await save())[collection], initial[collection], "staging leaves the saved forces unchanged");
        await button("Reset allocation").click();
        assert.ok(await button("Confirm split").isDisabled());
        await stageForce();
        await button("Increase Supplies (tons)").click();
        await button("Increase Money (talents)").click();
        await button("Confirm split").click();
        const accepted = kind === "army" ? "armies.split-army" : "naval.split-fleet";
        await page.locator("#result").filter({ hasText: `${accepted} accepted.` }).waitFor();
        const split = (await save())[collection];
        const child = split.find(piece => !initial[collection].some(before => before.id === piece.id));
        assert.ok(child, `new ${kind} appears in the save`);
        assert.equal(Math.max(Math.abs(child.x - parent.x), Math.abs(child.y - parent.y)), 1);
        assert.equal(child.money, 1);
        assert.equal(child.supplyTons, 1);
        if (kind === "army")
            assert.deepEqual(child.units, [parent.units[0]]);
        else
            assert.equal(child.ships, 1);
        await checkAdjacentTransfer(page, save, kind, collection, parentId, child, split);
        const joinSummary = page.getByText(`Join ${collection}`, { exact: true });
        await joinSummary.click();
        const join = page.locator("details").filter({ has: joinSummary });
        await join.getByText(`${child.id} (${child.x}, ${child.y})`, { exact: true }).waitFor();
        await button("Confirm join").click();
        await force.locator(`option[value="${child.id}"]`).waitFor({ state: "detached" });
        const joined = (await save())[collection];
        const survivor = joined.find(piece => piece.id === parentId);
        assert.equal(joined.length, initial[collection].length);
        assert.equal(survivor.moves, 0);
        assert.equal(survivor.money, parent.money);
        assert.equal(survivor.supplyTons, parent.supplyTons);
        if (kind === "army")
            assert.deepEqual(survivor.units.map(JSON.stringify).sort(), parent.units.map(JSON.stringify).sort());
        else
            assert.equal(survivor.ships, parent.ships);
    }
    console.log("Browser army and fleet split staging, adjacent placement, and join round trips passed.");
}

async function checkAdjacentTransfer(page, save, kind, collection, parentId, child, initial) {
    const name = kind === "army" ? "Transfer units" : "Transfer ships";
    const summary = page.getByText(name, { exact: true });
    const panel = page.locator("details").filter({ has: summary });
    const button = name => panel.getByRole("button", { name, exact: true });
    const confirm = button("Confirm transfer");
    await summary.click();
    await panel.getByText(`${child.id} (${child.x}, ${child.y})`, { exact: true }).waitFor();
    assert.ok(await confirm.isDisabled());
    const stage = async () => {
        if (kind === "army")
            await panel.getByRole("group", { name: "Selected army" }).getByRole("button").first().click();
        else
            await button("Increase Ships").click();
        await button("Decrease Money (talents)").click();
    };
    await stage();
    assert.deepEqual((await save())[collection], initial, "a staged transfer leaves both saves unchanged");
    await button("Reset transfer").click();
    assert.ok(await confirm.isDisabled());
    await stage();
    await confirm.click();
    const command = kind === "army" ? "armies.army-transfer" : "naval.fleet-to-fleet-transfer";
    const status = page.locator("#result").filter({ hasText: `${command} accepted.` });
    await status.waitFor();
    if (kind === "fleet")
        assert.equal((await status.textContent()).split(`${command} accepted.`).length - 1, 2, "both fleet legs committed");
    const before = initial.find(piece => piece.id === parentId);
    const transferred = (await save())[collection];
    const source = transferred.find(piece => piece.id === parentId);
    const destination = transferred.find(piece => piece.id === child.id);
    assert.equal(source.money, before.money + 1);
    assert.equal(destination.money, child.money - 1);
    if (kind === "army") {
        assert.equal(source.units.length, before.units.length - 1);
        assert.deepEqual(destination.units, [...child.units, before.units[0]]);
    } else {
        assert.equal(source.ships, before.ships - 1);
        assert.equal(destination.ships, child.ships + 1);
    }
    await page.getByRole("button", { name: "Undo", exact: true }).click();
    await page.locator("#result").filter({ hasText: "Your last strategic action was undone." }).waitFor();
    assert.deepEqual((await save())[collection], initial, "a single Undo restores both forces");
    console.log(`Browser ${kind} transfer staging, bidirectional confirmation, and undo passed.`);
}

async function checkUnitManagement(page) {
    const armyId = "rome-army-1";
    const save = async () => {
        await page.getByRole("button", { name: "Save", exact: true }).click();
        await page.getByText("Saved in this browser.", { exact: true }).waitFor();
        return page.evaluate(() => JSON.parse(window.ic2.saves.read("mediterranean-270bc", 1).text).save.state);
    };
    const before = await save();
    const original = before.armies.find(army => army.id === armyId).units;
    const source = original.find(unit => unit.unitTypeId === "heavy_infantry");
    const removed = original.find(unit => unit !== source);
    const newName = "First Roman Guard";
    await page.locator("#force").selectOption(armyId);
    const open = page.getByText("Manage units", { exact: true });
    await open.click();
    const editor = page.locator("details").filter({ has: open });
    const button = name => editor.getByRole("button", { name, exact: true });
    const units = editor.getByRole("group", { name: "Units to edit" });
    const unit = name => units.locator("label").filter({ hasText: name });
    const rename = async () => {
        await unit(source.name).click();
        await button("Rename unit").click();
        await editor.getByLabel("New unit name").fill(newName);
        await button("Stage rename").click();
        await unit(newName).waitFor();
    };
    await rename();
    assert.deepEqual(await save(), before, "a renamed unit in the editor doesn't affect the campaign save");
    await button("Discard unit changes").click();
    await unit(source.name).waitFor();
    assert.equal(await unit(newName).count(), 0);
    await rename();

    await unit(newName).click();
    await button("Split unit").click();
    await button("Increase Troops in new unit").click();
    await button("Stage split").click();
    const labels = units.locator("label");
    await labels.nth(original.length).waitFor();
    await unit(newName).click();
    await labels.last().click();
    await button("Stage join").click();
    await labels.nth(original.length).waitFor({ state: "detached" });
    assert.equal(await labels.count(), original.length);
    await unit(removed.name).click();
    await button("Disband units").click();
    await button("Cancel action").click();
    assert.equal(await labels.count(), original.length, "cancel keeps the unit in the staged roster");
    await button("Disband units").click();
    await button("Stage disband").click();
    await unit(removed.name).waitFor({ state: "detached" });
    assert.equal(await labels.count(), original.length - 1);
    assert.deepEqual(await save(), before, "the complete unit draft leaves the active campaign and save unchanged");

    await button("Apply unit changes").click();
    const result = page.locator("#result");
    await result.filter({ hasText: "armies.disband-unit accepted." }).waitFor();
    const output = await result.textContent();
    for (const command of ["rename-unit", "split-unit", "join-units", "disband-unit"])
        assert.ok(output.includes(`armies.${command} accepted.`), `${command} was committed`);
    const after = (await save()).armies.find(army => army.id === armyId).units;
    assert.equal(after.length, original.length - 1);
    assert.equal(after.find(unit => unit.name === newName).troops, source.troops);
    assert.ok(after.every(unit => unit.name !== removed.name));
    await page.getByRole("button", { name: "Undo", exact: true }).click();
    await result.filter({ hasText: "Your last strategic action was undone." }).waitFor();
    assert.deepEqual(await save(), before, "one Undo reverts the entire unit draft");
    console.log("Army unit rename, split, join and disband staged and committed together; discard and Undo passed.");
}
