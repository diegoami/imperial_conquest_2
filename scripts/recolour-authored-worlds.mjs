// #2177: the authored worlds' own hues sit too close together to tell two nations apart (Epirus and Rome in
// Mediterranean, 280 BC are the scenario's two antagonists). Every authored world takes the browser's v0.13.0
// sixteen-swatch palette (what web/IC2.Web/wwwroot/nation-marks.js carried before #2170), the one built and
// checked for colour-vision separation, assigned per world as close as possible to the hue each nation had;
// the figure becomes the desktop's contrast ink for the new field (godot/Assets/MarkerTint.cs) and the battle
// triple becomes (field, white, figure). The original-derived classical-mediterranean world is left alone, and
// a world that already keeps its nations apart is not touched.
//
// Usage: node scripts/recolour-authored-worlds.mjs [--check]

import assert from "node:assert/strict";
import { readFileSync, readdirSync, writeFileSync } from "node:fs";

const check = process.argv[2] === "--check";
assert.ok(process.argv.length === 2 || (check && process.argv.length === 3),
    "Usage: node scripts/recolour-authored-worlds.mjs [--check]");

const palette = [
    "#dc654f", "#181878", "#f8f8d8", "#a848f8", "#c8a8f8", "#783818", "#f8b818", "#485888",
    "#a878b8", "#2818c8", "#d8c8b8", "#e8f868", "#c898a8", "#b84848", "#a888f8", "#d89828"
];
// classical-mediterranean is parsed from the original game's data file; mediterranean-270bc-classical is
// generated from mediterranean-270bc by scripts/generate-web-campaign-catalog.mjs.
const excluded = new Set(["classical-mediterranean.json", "mediterranean-270bc-classical.json"]);
// A variant world reuses its base world's nations as they are, colours included: ItalyBarbarianCampaignTests
// pins the barbarian variant to Italy's nation records, and a player should not see a nation change colour
// between the Near East world and its r2 revision.
const bases = new Map([
    ["italy-500bc-barbarians.json", "italy-500bc.json"],
    ["near-east-1350bc-r2.json", "near-east-1350bc.json"],
    ["near-east-750bc-r2.json", "near-east-750bc.json"]
]);
const first = ["mediterranean-270bc.json", "italy-500bc.json", "near-east-1350bc.json", "near-east-750bc.json"];
const minimum = 8;
const preferencePenalty = 25;

// Machado, Oliveira and Fernandes (2009), complete L-cone and M-cone absence, as in check-web-nation-marks.mjs.
const conditions = [
    [[1, 0, 0], [0, 1, 0], [0, 0, 1]],
    [[.152286, 1.052583, -.204868], [.114503, .786281, .099216], [-.003882, -.048116, 1.051998]],
    [[.367322, .860646, -.227968], [.280085, .672501, .047413], [-.011820, .042940, .968881]]
];
const dot = (row, colour) => row.reduce((sum, coefficient, index) => sum + coefficient * colour[index], 0);
const linear = hex => hex.slice(1).match(/../g).map(byte => {
    const channel = parseInt(byte, 16) / 255;
    return channel <= .04045 ? channel / 12.92 : ((channel + .055) / 1.055) ** 2.4;
});
const oklab = rgb => {
    const responses = [
        [.4122214708, .5363325363, .0514459929],
        [.2119034982, .6806995451, .1073969566],
        [.0883024619, .2817188376, .6299787005]
    ].map(row => Math.cbrt(dot(row, rgb)));
    return [
        [.2104542553, .7936177850, -.0040720468],
        [1.9779984951, -2.4285922050, .4505937099],
        [.0259040371, .7827717662, -.8086757660]
    ].map(row => dot(row, responses));
};
const simulated = (matrix, hex) => oklab(matrix.map(row => Math.max(0, Math.min(1, dot(row, linear(hex))))));
const distance = (first, second) => Math.min(...conditions.map(matrix =>
    Math.hypot(...simulated(matrix, first).map((value, axis) => value - simulated(matrix, second)[axis])) * 100));
const ink = hex => {
    const [r, g, b] = hex.slice(1).match(/../g).map(byte => parseInt(byte, 16));
    return (.2126 * r + .7152 * g + .0722 * b) / 255 >= .5 ? "#000000" : "#ffffff";
};

// The Hungarian algorithm: the cheapest one-to-one assignment of rows to columns (rows <= columns).
function assign(cost) {
    const n = cost.length, m = cost[0].length;
    const u = new Array(n + 1).fill(0), v = new Array(m + 1).fill(0);
    const p = new Array(m + 1).fill(0), way = new Array(m + 1).fill(0);
    for (let i = 1; i <= n; i++) {
        p[0] = i;
        let j0 = 0;
        const minv = new Array(m + 1).fill(Infinity), used = new Array(m + 1).fill(false);
        do {
            used[j0] = true;
            const i0 = p[j0];
            let delta = Infinity, j1 = 0;
            for (let j = 1; j <= m; j++) {
                if (used[j])
                    continue;
                const current = cost[i0 - 1][j - 1] - u[i0] - v[j];
                if (current < minv[j]) {
                    minv[j] = current;
                    way[j] = j0;
                }
                if (minv[j] < delta) {
                    delta = minv[j];
                    j1 = j;
                }
            }
            for (let j = 0; j <= m; j++) {
                if (used[j]) {
                    u[p[j]] += delta;
                    v[j] -= delta;
                } else {
                    minv[j] -= delta;
                }
            }
            j0 = j1;
        } while (p[j0] !== 0);
        do {
            const j1 = way[j0];
            p[j0] = p[j1];
            j0 = j1;
        } while (j0);
    }
    const result = new Array(n);
    for (let j = 1; j <= m; j++) {
        if (p[j] > 0)
            result[p[j] - 1] = j - 1;
    }
    return result;
}

const figure = nation => {
    const expected = ink(nation.colorHex);
    const glyphOk = nation.glyphColorHex == null || nation.glyphColorHex.toLowerCase() === expected;
    const triple = nation.battleColorsHex == null ||
        (nation.battleColorsHex.length === 3 && nation.battleColorsHex[0].toLowerCase() === nation.colorHex.toLowerCase() &&
            nation.battleColorsHex[1].toLowerCase() === "#ffffff" && nation.battleColorsHex[2].toLowerCase() === expected);
    return glyphOk && triple;
};
const closest = nations => {
    let worst = Infinity;
    for (let i = 0; i < nations.length; i++) {
        for (let j = i + 1; j < nations.length; j++) {
            worst = Math.min(worst, distance(nations[i].colorHex, nations[j].colorHex));
        }
    }
    return worst;
};

const files = readdirSync("data/worlds").filter(file => file.endsWith(".json") && !excluded.has(file))
    .sort((a, b) => (first.indexOf(a) + 1 || 99) - (first.indexOf(b) + 1 || 99) || a.localeCompare(b));
const preferred = new Map();
const assigned = new Map();
let changedFiles = 0;
for (const file of files) {
    const path = `data/worlds/${file}`;
    const raw = readFileSync(path, "utf8");
    const world = JSON.parse(raw);
    const nations = world.nations;
    assert.ok(nations.length <= palette.length, `${file}: more nations than palette colours`);
    const worst = closest(nations);
    if (worst >= minimum && nations.every(figure)) {
        console.log(`${file}: ${nations.length} nations, minimum ${worst.toFixed(2)} — left as it is`);
        continue;
    }
    if (check) {
        assert.fail(`${file}: minimum distance ${worst.toFixed(2)} (needs ${minimum}) or a figure that is not the contrast ink`);
    }
    // A variant keeps its base world's slots for the nations they share and fills the rest from what is free.
    const fixed = new Map();
    const base = bases.get(file);
    if (base) {
        for (const [id, slot] of assigned.get(base) ?? []) {
            if (nations.some(nation => nation.id === id))
                fixed.set(id, slot);
        }
    }
    const freeNations = nations.filter(nation => !fixed.has(nation.id));
    const freeSlots = palette.map((_, slot) => slot).filter(slot => ![...fixed.values()].includes(slot));
    assert.ok(freeNations.length <= freeSlots.length, `${file}: not enough free palette colours`);
    const cost = freeNations.map(nation => freeSlots.map(slot =>
        distance(nation.colorHex, palette[slot]) + (preferred.has(nation.id) && preferred.get(nation.id) !== slot ? preferencePenalty : 0)));
    const chosen = freeNations.length === 0 ? [] : assign(cost);
    const slots = new Map(fixed);
    freeNations.forEach((nation, index) => slots.set(nation.id, freeSlots[chosen[index]]));
    let moved = 0;
    for (const nation of nations) {
        const colour = palette[slots.get(nation.id)];
        if (colour !== nation.colorHex.toLowerCase())
            moved++;
        nation.colorHex = colour;
        nation.glyphColorHex = ink(colour);
        nation.battleColorsHex = [colour, "#FFFFFF", nation.glyphColorHex];
        preferred.set(nation.id, slots.get(nation.id));
    }
    assigned.set(file, slots);
    writeFileSync(path, JSON.stringify(world, null, 2) + "\n");
    changedFiles++;
    console.log(`${file}: ${nations.length} nations, ${moved} recoloured${base ? ` (${fixed.size} kept from ${base})` : ""}, minimum ${worst.toFixed(2)} -> ${closest(nations).toFixed(2)}`);
}
console.log(check ? `All ${files.length} authored worlds keep their nations at least ${minimum} apart.`
    : `${changedFiles} of ${files.length} authored worlds recoloured.`);
