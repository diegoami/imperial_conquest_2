import assert from "node:assert/strict";
import { readFileSync, readdirSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { fileURLToPath } from "node:url";

const root = fileURLToPath(new URL("../", import.meta.url));
const check = process.argv[2] === "--check";
assert.ok(process.argv.length === 2 || (check && process.argv.length === 3),
    "Usage: node scripts/generate-web-campaign-catalog.mjs [--check]");

const classicalPresets = [
    { id: "mediterranean-270bc-faithful", title: "Classical Faithful, 270 BC", rulesetId: "classical-faithful",
        victory: "totalConquest", turnLimit: null, randomSeed: 270,
        brief: "Play the authored Mediterranean opening with the Classical Faithful rules. Conquer every city before the historical end year." },
    { id: "mediterranean-270bc-improved", title: "Classical Improved, 270 BC", rulesetId: "improved",
        victory: "domination", turnLimit: 100, randomSeed: 20250920,
        brief: "Play the authored Mediterranean opening with the Improved rules. Win by domination within 100 turns." }
];
const presetById = new Map(classicalPresets.map(preset => [preset.id, preset]));

// The public allowlist. Add campaigns only after checking their complete source provenance. The two desktop
// Classical scenarios are here by the owner's decision of 2026-12-20 (#2163): their world is parsed from the
// original game's data file, which the package otherwise excludes. The order is the owner's decision of
// 2026-12-22 (#2174): the desktop's own Classical Faithful world first, both Italy campaigns last, every other
// campaign where it was.
const ids = [
    "classical-mediterranean", "example-classical-improved",
    "mediterranean-270bc", ...presetById.keys(),
    "mediterranean-431bc", "mediterranean-280bc", "mediterranean-218bc",
    "near-east-1350bc", "near-east-750bc", "persia-550bc", "persia-480bc",
    "diadochi-323bc", "diadochi-301bc", "india-325bc", "india-185bc",
    "china-350bc", "china-230bc",
    "italy-500bc", "italy-500bc-barbarians"
];
const featured = {
    "italy-500bc": { brief: "Unite Italy as Rome or hold the peninsula against it. The Greek cities and Carthage contest the southern coast." },
    "mediterranean-270bc": {
        title: "Classical Mediterranean, 270 BC",
        brief: "Rome has taken Tarentum. Carthage and Syracuse watch the Strait of Messina, where the Mamertines hold a foothold."
    },
    "classical-mediterranean": {
        title: "Desktop Classical Faithful",
        brief: "The desktop game's own Classical world: 334 cities and sixteen nations under the Classical Faithful rules. Desktop saves of it open here."
    },
    "example-classical-improved": {
        title: "Desktop Classical Improved",
        brief: "The desktop game's own Classical world under the Improved rules, won by domination within 100 turns."
    }
};

const read = path => readFileSync(join(root, path), "utf8");
const json = path => JSON.parse(read(path));
const authoredOpening = json("data/scenarios/mediterranean-270bc.json");
const authoredWorld = json(`data/worlds/${authoredOpening.worldId}.json`);
const barbarians = authoredOpening.barbarians.nationId;
const classicalWorldId = "mediterranean-270bc-classical";
const relations = authoredWorld.startingRelations;
const seats = relations.nationIds.map((id, index) => id === barbarians ? -1 : index).filter(index => index >= 0);
assert.equal(relations.nationIds.length - seats.length, 1, "the authored opening has one arrival faction");
assert.ok([...authoredWorld.cities.map(city => city.owner), ...authoredWorld.startingArmies.map(army => army.nation),
    ...authoredWorld.startingFleets.map(fleet => fleet.nation)].every(owner => owner !== barbarians),
    "removing the off-map faction must not remove any opening force or city");
const classicalWorld = {
    ...authoredWorld,
    id: classicalWorldId,
    nations: authoredWorld.nations.filter(nation => nation.id !== barbarians),
    turnOrder: authoredWorld.turnOrder.filter(id => id !== barbarians),
    startingRelations: {
        nationIds: seats.map(index => relations.nationIds[index]),
        matrix: seats.map(row => seats.map(column => relations.matrix[row][column]))
    },
    _provenance: {
        ...authoredWorld._provenance,
        nations: "The fifteen regular powers of the authored 270 BC world.",
        startingRelations: "The authored 270 BC regular-power relations, with the off-map arrival faction omitted.",
        classicalPresets: "The standalone Faithful and Improved browser openings share the authored terrain and regular-power opening. They omit the off-map arrivals to match the desktop presets and prevent a first-turn Domination win against a cityless hostile."
    }
};
emit(`data/worlds/${classicalWorldId}.json`, JSON.stringify(classicalWorld, null, 2) + "\n");
for (const preset of classicalPresets) {
    const scenario = {
        ...authoredOpening,
        id: preset.id,
        name: preset.title,
        worldId: classicalWorldId,
        rulesetId: preset.rulesetId,
        seats: authoredOpening.seats.filter(seat => seat.nation !== barbarians),
        victory: { type: preset.victory, goal: null },
        turnLimit: preset.turnLimit,
        randomSeed: preset.randomSeed,
        listed: false,
        barbarians: undefined,
        _provenance: {
            ...authoredOpening._provenance,
            barbarians: "The desktop preset does not use the authored arrival faction.",
            preset: "Authored 270 BC terrain and regular-power opening with the shipped preset rules. See docs/tasks/T327.md.",
            victory: `Uses the desktop ${preset.title} victory condition and turn limit.`
        }
    };
    emit(`data/scenarios/${preset.id}.json`, JSON.stringify(scenario, null, 2) + "\n");
}
const listed = readdirSync(join(root, "data/scenarios")).filter(file => file.endsWith(".json"))
    .map(file => json(`data/scenarios/${file}`))
    .filter(scenario => scenario.listed)
    .map(scenario => scenario.id);
assert.deepEqual([...ids].sort(), [...listed, ...presetById.keys()].sort(),
    "review the provenance of each newly listed campaign before adding it to the public allowlist");
const guideDir = "data/campaign-guides";
const guides = new Map(readdirSync(join(root, guideDir)).filter(file => file.endsWith(".json"))
    .map(file => json(`${guideDir}/${file}`))
    .flatMap(guide => guide.scenarioIds.map(id => [id, guide])));
const files = new Set();
const campaigns = ids.map(id => {
    const scenarioFile = `data/scenarios/${id}.json`;
    const scenario = json(scenarioFile);
    const preset = presetById.get(id);
    assert.ok((scenario.listed || preset) && scenario.id === id);
    assert.ok(/^[a-z0-9-]+$/.test(scenario.worldId) && /^[a-z0-9-]+$/.test(scenario.rulesetId),
        `invalid data identifiers for ${id}`);
    const worldFile = `data/worlds/${scenario.worldId}.json`;
    const world = json(worldFile);
    assert.equal(world.id, scenario.worldId);
    const rulesFile = `data/rulesets/${scenario.rulesetId}.json`;
    assert.ok(/^[\w-]+\.terrain\.b64$/.test(world.terrain.dataFile), `unexpected terrain sidecar for ${id}`);
    const terrainFile = `data/worlds/${world.terrain.dataFile}`;
    const terrain = Buffer.from(read(terrainFile), "base64");
    assert.equal(terrain.length, 2 * world.width * world.height, `terrain dimensions for ${id}`);
    [scenarioFile, worldFile, rulesFile, terrainFile].forEach(file => files.add(file));

    const scale = Math.min(1, 84 / world.width, 56 / world.height);
    const width = Math.max(1, Math.round(world.width * scale));
    const height = Math.max(1, Math.round(world.height * scale));
    const water = new Set(world.tileTypes.filter(tile => tile.passableByFleets && !tile.passableByArmies).map(tile => tile.code));
    const preview = Buffer.alloc(width * height);
    for (let y = 0; y < height; y++) {
        for (let x = 0; x < width; x++) {
            const column = Math.floor((x + 0.5) * world.width / width);
            const row = Math.floor((y + 0.5) * world.height / height);
            preview[y * width + x] = water.has(terrain.readUInt16LE(2 * (row * world.width + column))) ? 0 : 1;
        }
    }
    const seats = world.nations.filter(nation => nation.id !== scenario.barbarians?.nationId)
        .map(({ id, name }) => ({ id, name }));
    return {
        id, title: featured[id]?.title ?? scenario.name, brief: preset?.brief ?? featured[id]?.brief ?? guides.get(id).background,
        worldId: world.id, rulesetId: scenario.rulesetId, terrainFile: world.terrain.dataFile,
        seats, preview: { width, height, terrain: preview.toString("base64") }
    };
});

function emit(path, content) {
    if (check)
        assert.equal(read(path).replaceAll("\r\n", "\n"), content, `regenerate ${path}`);
    else
        writeFileSync(join(root, path), content);
}

emit("web/IC2.Web/wwwroot/data/campaign-catalog.json", JSON.stringify({ campaigns, files: [...files].sort() }, null, 2) + "\n");
const items = [...files].sort().map(file => `    <Content Include="../../${file}" Link="wwwroot/${file}" />`).join("\n");
emit("web/IC2.Web/PublicCampaignData.props", `<Project>\n  <!-- Generated by scripts/generate-web-campaign-catalog.mjs. -->\n  <ItemGroup>\n${items}\n  </ItemGroup>\n</Project>\n`);
console.log(`${campaigns.length} public openings and ${files.size} public campaign data files verified.`);
