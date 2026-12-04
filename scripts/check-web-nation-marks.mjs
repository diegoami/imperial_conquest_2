import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import "../web/IC2.Web/wwwroot/nation-marks.js";

const { colours, forNations } = globalThis.ic2NationMarks;

// Machado, Oliveira and Fernandes (2009), complete L-cone and M-cone absence.
const conditions = {
    Protanopia: [
        [.152286, 1.052583, -.204868],
        [.114503, .786281, .099216],
        [-.003882, -.048116, 1.051998]
    ],
    Deuteranopia: [
        [.367322, .860646, -.227968],
        [.280085, .672501, .047413],
        [-.011820, .042940, .968881]
    ]
};
const dot = (row, colour) => row.reduce((sum, coefficient, index) => sum + coefficient * colour[index], 0);
function linear(hex) {
    return hex.slice(1).match(/../g).map(byte => {
        const channel = parseInt(byte, 16) / 255;
        return channel <= .04045 ? channel / 12.92 : ((channel + .055) / 1.055) ** 2.4;
    });
}

function oklab(rgb) {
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
}

const minimum = 8;
assert.equal(new Set(colours).size, 16, "sixteen distinct colour tokens");

// #2040: the swatches are now seen as piece fields shaded ±30 % toward white/black
// (godot/Assets/MarkerShading.cs) and as badge fills, sitting directly on the desktop's
// terrain colours. Measure every band and the terrain context; the pass/fail threshold
// stays on the swatch pairs that AC-10 defines.
const terrain = {
    sea: "#1f3d6e", shallows: "#2b5390", plain: "#70995c", forest: "#386940",
    desert: "#c2ad73", mountains: "#7d7882", river: "#5482b5"
};
const srgb = hex => hex.slice(1).match(/../g).map(byte => parseInt(byte, 16) / 255);
const hexify = rgb => "#" + rgb.map(value =>
    Math.round(Math.max(0, Math.min(1, value)) * 255).toString(16).padStart(2, "0")).join("");
const mix = (from, to, amount) => hexify(srgb(from).map((c, i) => c + (srgb(to)[i] - c) * amount));
const bands = {
    "badge": colours,
    "piece top": colours.map(colour => mix(colour, "#ffffff", .3)),
    "piece bottom": colours.map(colour => mix(colour, "#000000", .3))
};

for (const [name, matrix] of Object.entries(conditions)) {
    const simulated = list => list.map(colour => oklab(matrix.map(row => Math.max(0, Math.min(1, dot(row, linear(colour)))))));
    let closest = { distance: Infinity };
    const swatches = simulated(colours);
    for (const [i, sample] of swatches.entries()) {
        for (let j = i + 1; j < swatches.length; j++) {
            const distance = Math.hypot(...sample.map((value, axis) => value - swatches[j][axis])) * 100;
            if (distance < closest.distance)
                closest = { distance, first: colours[i], second: colours[j] };
        }
    }
    console.log(`${name}: minimum ΔOK ${closest.distance.toFixed(2)} (${closest.first}, ${closest.second}), threshold ${minimum}`);
    assert.ok(closest.distance >= minimum, `${name} swatches must remain separated`);
    const context = [];
    for (const [band, list] of Object.entries(bands)) {
        const samples = simulated(list);
        let bandClosest = Infinity;
        for (const [i, sample] of samples.entries())
            for (let j = i + 1; j < samples.length; j++)
                bandClosest = Math.min(bandClosest,
                    Math.hypot(...sample.map((value, axis) => value - samples[j][axis])) * 100);
        context.push(`${band} ${bandClosest.toFixed(2)}`);
    }
    const ground = simulated(Object.values(bands).flat());
    let terrainClosest = Infinity;
    let terrainPair = "";
    for (const sample of ground)
        for (const [groundName, colour] of Object.entries(terrain)) {
            const distance = Math.hypot(...sample.map((value, axis) =>
                value - simulated([colour])[0][axis])) * 100;
            if (distance < terrainClosest) {
                terrainClosest = distance;
                terrainPair = groundName;
            }
        }
    context.push(`closest to terrain ${terrainClosest.toFixed(2)} (${terrainPair}, edge and halo keep pieces readable)`);
    console.log(`${name}: over the terrain — ${context.join(", ")}`);
}

const italy = JSON.parse(readFileSync(new URL("../data/worlds/italy-500bc.json", import.meta.url), "utf8")).nations;
const mediterranean = JSON.parse(readFileSync(new URL("../data/worlds/mediterranean-270bc.json", import.meta.url), "utf8")).nations;
for (const nations of [italy, mediterranean]) {
    const tokens = [...forNations(nations).values()];
    assert.equal(new Set(tokens.map(nation => nation.colour)).size, nations.length);
    assert.equal(new Set(tokens.map(nation => nation.mark)).size, nations.length);
    assert.ok(tokens.every(nation => /^[A-Z]{1,3}$/.test(nation.mark)));
}
console.log("Every seat in both nation sets has its own initials and swatch.");
