import assert from "node:assert/strict";
import { readFileSync, readdirSync } from "node:fs";
import "../web/IC2.Web/wwwroot/nation-marks.js";

const { forNations, parse, luminance, unknown } = globalThis.ic2NationMarks;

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

const hex = rgb => "#" + rgb.map(channel => channel.toString(16).padStart(2, "0")).join("");
const fallbackInk = background => luminance(background) >= .5 ? "#000000" : "#ffffff";
// WCAG 2.x contrast ratio, computed here rather than taken from the module under test.
const wcagLuminance = rgb => .2126 * linear(hex(rgb))[0] + .7152 * linear(hex(rgb))[1] + .0722 * linear(hex(rgb))[2];
const contrast = (first, second) => {
    const [high, low] = [wcagLuminance(first), wcagLuminance(second)].sort((a, b) => b - a);
    return (high + .05) / (low + .05);
};
const simulated = (matrix, colour) => oklab(matrix.map(row => Math.max(0, Math.min(1, dot(row, linear(colour))))));

// The parser is the desktop's (godot/Assets/MarkerTint.cs TryParseHtml): the # optional, 3/4/6/8 digits,
// one-digit channels doubled, anything else refused.
assert.deepEqual(parse("#800080"), [128, 0, 128]);
assert.deepEqual(parse("800080"), [128, 0, 128]);
assert.deepEqual(parse("#F0A8"), [255, 0, 170, 136].slice(0, 3));
assert.deepEqual(parse(" #abc "), [170, 187, 204]);
assert.equal(parse("#12345"), null);
assert.equal(parse("rebeccapurple"), null);
assert.equal(parse(undefined), null);
assert.equal(fallbackInk([255, 255, 255]), "#000000", "black on a light field");
assert.equal(fallbackInk([0, 0, 0]), "#ffffff", "white on a dark field");
assert.equal(unknown.colour, "#999999", "GameMapView.UnknownNationColor");
assert.equal(unknown.ink, "#000000");

const worlds = readdirSync(new URL("../data/worlds/", import.meta.url)).filter(file => file.endsWith(".json"));
const report = [];
for (const file of worlds) {
    const nations = JSON.parse(readFileSync(new URL(`../data/worlds/${file}`, import.meta.url), "utf8")).nations;
    const tokens = [...forNations(nations).values()];
    assert.equal(tokens.length, nations.length, `${file}: one token per nation`);

    // AC-10: every nation keeps its own initials, which is what tells two nations apart when the world's
    // colours give them the same field.
    assert.equal(new Set(tokens.map(nation => nation.mark)).size, nations.length, `${file}: distinct initials`);
    assert.ok(tokens.every(nation => /^[A-Z]{1,3}$/.test(nation.mark)), `${file}: initials are one to three capitals`);

    // #2170: the field and the figure are the desktop's pair for the same nation.
    nations.forEach((nation, index) => {
        const background = parse(nation.colorHex) ?? parse(unknown.colour);
        const ink = parse(nation.glyphColorHex);
        assert.equal(tokens[index].colour, hex(background), `${file} ${nation.id}: the field is the world's colorHex`);
        assert.equal(tokens[index].ink, ink ? hex(ink) : fallbackInk(background), `${file} ${nation.id}: the figure is the world's glyphColorHex`);
        // The initials are text, so their ink must reach WCAG 4.5:1 on the field, as AC-23's axe scan demands.
        const ratio = contrast(parse(tokens[index].colour), parse(tokens[index].textInk));
        assert.ok(ratio >= 4.5, `${file} ${nation.id}: the initials reach ${ratio.toFixed(2)}:1 on ${tokens[index].colour}`);
    });

    // The distances are reported for every world. They are gated for the authored worlds (#2177: they take
    // the designed sixteen-nation palette, whose threshold is 8); the classical world is the original's own
    // data, which the designed palette's threshold does not describe, so it is reported only.
    const colours = tokens.map(nation => nation.colour);
    const shared = colours.length - new Set(colours).size;
    let closest = { distance: Infinity };
    for (const [name, matrix] of Object.entries(conditions)) {
        const samples = colours.map(colour => simulated(matrix, colour));
        for (let i = 0; i < samples.length; i++) {
            for (let j = i + 1; j < samples.length; j++) {
                const distance = Math.hypot(...samples[i].map((value, axis) => value - samples[j][axis])) * 100;
                if (distance < closest.distance)
                    closest = { distance, condition: name, first: colours[i], second: colours[j] };
            }
        }
    }
    if (file !== "classical-mediterranean.json")
        assert.ok(closest.distance >= 8, `${file}: ${closest.first} and ${closest.second} are ${closest.distance.toFixed(2)} apart (${closest.condition}); the minimum is 8`);
    report.push(`${file}: ${nations.length} nations, ${shared} shared field colours, minimum ΔOK ${closest.distance.toFixed(2)}` +
        ` (${closest.condition} ${closest.first} ${closest.second})${file === "classical-mediterranean.json" ? " — the original's colours, reported" : ""}`);
}
console.log(report.join("\n"));
console.log("Every nation in every world carries the desktop's own field and figure colours and its own initials.");
