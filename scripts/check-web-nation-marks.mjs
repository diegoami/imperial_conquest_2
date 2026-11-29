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
for (const [name, matrix] of Object.entries(conditions)) {
    const simulated = colours.map(colour => oklab(matrix.map(row => Math.max(0, Math.min(1, dot(row, linear(colour)))))));
    let closest = { distance: Infinity };
    for (const [i, sample] of simulated.entries()) {
        for (let j = i + 1; j < simulated.length; j++) {
            const distance = Math.hypot(...sample.map((value, axis) => value - simulated[j][axis])) * 100;
            if (distance < closest.distance)
                closest = { distance, first: colours[i], second: colours[j] };
        }
    }
    console.log(`${name}: minimum ΔOK ${closest.distance.toFixed(2)} (${closest.first}, ${closest.second}), threshold ${minimum}`);
    assert.ok(closest.distance >= minimum, `${name} swatches must remain separated`);
}

const italy = JSON.parse(readFileSync(new URL("../data/worlds/italy-500bc.json", import.meta.url), "utf8")).nations;
const mediterranean = ["Rome", "Carthage", "Syracuse", "Mamertines", "Epirus", "Macedon", "Aetolia",
    "Athens", "Sparta", "Pergamon", "Ptolemaic Egypt", "Seleucid Kingdom", "Illyria", "Rhodes", "Massalia", "Barbarians"]
    .map(name => ({ id: name.toLowerCase().replaceAll(" ", "-"), name }));
for (const nations of [italy, mediterranean]) {
    const tokens = [...forNations(nations).values()];
    assert.equal(new Set(tokens.map(nation => nation.colour)).size, nations.length);
    assert.equal(new Set(tokens.map(nation => nation.mark)).size, nations.length);
    assert.ok(tokens.every(nation => /^[A-Z]{1,3}$/.test(nation.mark)));
}
console.log("Every seat in both nation sets has its own initials and swatch.");
