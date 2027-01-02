// Designed campaign data for #2198. No game RNG or original game files required.
import assert from "node:assert/strict";
import { readFileSync, writeFileSync } from "node:fs";

const worlds = [
  "china-230bc",
  "china-350bc",
  "diadochi-301bc",
  "diadochi-323bc",
  "india-185bc",
  "india-325bc",
  "italy-500bc-barbarians",
  "italy-500bc",
  "mediterranean-218bc",
  "mediterranean-270bc-classical",
  "mediterranean-270bc",
  "mediterranean-280bc",
  "mediterranean-431bc",
  "near-east-1350bc-r2",
  "near-east-750bc-r2",
  "persia-480bc",
  "persia-550bc",
  "near-east-1350bc",
  "near-east-750bc"
];
const check = process.argv[2] === "--check";
assert.ok(process.argv.length === 2 || (check && process.argv.length === 3));

function generate(source) {
    const { cities } = JSON.parse(source);
    // Start with a major town of every owner, then the remaining towns by population.
    const ordered = cities.slice().sort((a, b) => b.populationThousands - a.populationThousands);
    const centres = [...new Set(ordered.map(c => c.owner))].map(id => ordered.find(c => c.owner === id));
    const sites = centres.concat(ordered.filter(c => !centres.includes(c)));
    const kinds = [
        ["light_infantry", 1800, 9], ["light_cavalry", 800, 4], ["heavy_infantry", 1600, 3],
        ["archers", 600, 3], ["heavy_cavalry", 500, 1]
    ].flatMap(([type, base, count]) => Array(count).fill([type, base]));
    // Shuffle the mix separately from city order so a returning site can offer another type.
    let seed = 2198;
    function draw(bound) {
        seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0;
        return Math.floor(seed / 4294967296 * bound);
    }
    const deck = Array(10).fill(kinds).flat();
    for (let i = deck.length - 1; i > 0; i--) {
        const j = draw(i + 1);
        [deck[i], deck[j]] = [deck[j], deck[i]];
    }
    const rows = deck.map(([unitTypeId, base], i) => {
        const { x, y } = sites[i % sites.length];
        return JSON.stringify({ x, y, label: 1 + draw(51), unitTypeId,
            troopsBase: base + 100 * draw(1 + base / 100), qualityBase: 5 + draw(5) });
    });
    const table = '\n  "mercenaryTemplates": [\n    ' + rows.join(',\n    ') + '\n  ],';
    const note = '\n    "mercenaryTemplates": "designed: scripts/author-mercenaries.mjs distributes 200 offers across local city tiles.",';
    const result = source.replace(/\n  "mercenaryTemplates": \[[\s\S]*?\n  \],/, "")
        .replace(note, "")
        .replace('\n  "cities": [', table + '\n  "cities": [')
        .replace('\n  "_provenance": {', '\n  "_provenance": {' + note);
    assert.equal(JSON.parse(result).mercenaryTemplates.length, 200);
    // The browser catalog generator also emits this derived world with two-space indentation.
    return JSON.parse(result).id === "mediterranean-270bc-classical"
        ? JSON.stringify(JSON.parse(result), null, 2) + "\n" : result;
}

for (const id of worlds) {
    const path = `data/worlds/${id}.json`;
    const source = readFileSync(path, "utf8");
    const result = generate(source);
    if (check) assert.ok(result === source, `Regenerate mercenaries in ${id}`);
    else if (result !== source) writeFileSync(path, result);
}
