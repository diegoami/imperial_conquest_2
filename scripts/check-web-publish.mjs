import assert from "node:assert/strict";
import { readdirSync, readFileSync } from "node:fs";
import { join, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { brotliDecompressSync, gunzipSync } from "node:zlib";
import { validateManifest } from "../web/observer/playlist.mjs";

const [target, mode] = process.argv.slice(2);
if (!target || (mode && mode !== "--pages" && mode !== "--pages-shell"))
    throw new Error("Usage: node scripts/check-web-publish.mjs <wwwroot-or-pages-root> [--pages|--pages-shell]");

const repo = fileURLToPath(new URL("../", import.meta.url));
const root = resolve(target);
const campaignCatalog = "data/campaign-catalog.json";
const catalogSource = `web/IC2.Web/wwwroot/${campaignCatalog}`;
const { files: campaignFiles } = JSON.parse(readFileSync(join(repo, catalogSource), "utf8"));
const campaignRuns = JSON.parse(readFileSync(join(repo, "artifacts/experiments/staging/player-reports.json"), "utf8"));
assert.deepEqual(JSON.parse(readFileSync(join(repo, "web/IC2.Web/wwwroot/data/strategist-campaign.json"), "utf8"))
    .map(({ nation, seed, round, outcome, finalStateHash, finalTowns, peakTowns }) =>
        ({ nation, seed, round, outcome, finalStateHash, finalTowns, peakTowns })),
    campaignRuns.map(({ nation, seed, round, won, finalStateHash, cities, peak }) =>
        ({ nation, seed, round, outcome: won ? "Won" : "Deadline", finalStateHash, finalTowns: cities, peakTowns: peak })));
const campaignSources = new Set(campaignFiles);
const appSources = new Set([
    "index.html", "app.css", "app.js", "map.js", "nation-marks.js", "battle-art.js", "sound.js", campaignCatalog, "data/strategist-demos.json", "data/strategist-historical.json", "data/strategist-campaign.json", "data/strategist-research.json",
    // The desktop interface fonts, shipped with their licence and provenance (#2040, AC-25).
    "fonts/Cinzel.ttf", "fonts/SourceSans3.ttf", "fonts/OFL.txt"
]);
const battleSources = new Set([
    "battle/ground.bmp",
    ...["archers", "heavy_cavalry", "heavy_chariot", "heavy_infantry", "light_cavalry", "light_chariot", "light_infantry"]
        .flatMap(unit => ["large", "medium", "small"].map(size => `battle/unit_${unit}_${size}.bmp`))
]);
// #2169: the desktop's ten authored sound cues, the ones godot/Audio/SoundPlayer.cs loads from the same pack.
const soundSources = new Set([
    "sfx/unit_move.wav", "sfx/fleet_move.wav", "sfx/battle.wav", "sfx/battle_arrows.wav", "sfx/battle_javelin.wav",
    "sfx/battle_melee.wav", "sfx/city_captured.wav", "sfx/siege_failed.wav", "sfx/fleet_sunk.wav", "sfx/nation_conquered.wav"
]);
const { assets: authoredAssets } = JSON.parse(readFileSync(join(repo, "assets/packs/authored/manifest.json"), "utf8"));
const manifestBattleSources = Object.entries(authoredAssets)
    .filter(([key]) => key === "battle.ground" || key.startsWith("battle.unit."))
    .map(([, path]) => path);
assert.deepEqual(manifestBattleSources.sort(), [...battleSources].sort(),
    "The battle publish allowlist must match the authored ground and unit entries in the manifest.");
const manifestSoundSources = Object.entries(authoredAssets)
    .filter(([key]) => key.startsWith("sfx."))
    .map(([, path]) => path);
assert.deepEqual(manifestSoundSources.sort(), [...soundSources].sort(),
    "The sound publish allowlist must match the authored sfx entries in the manifest.");
const wasm = /^_framework\/[a-z0-9_.-]+\.wasm$/i;
const runtimeScripts = /^_framework\/(blazor\.webassembly|dotnet(?:\.(?:runtime|native))?)(?:\.[a-z0-9]+)?\.js$/;
const runtimeIcu = /^_framework\/icudt_(?:CJK|EFIGS|no_CJK)\.[a-z0-9]+\.dat$/;

function filesUnder(directory, prefix = "") {
    return readdirSync(directory, { withFileTypes: true }).flatMap(entry => {
        assert.ok(!entry.isSymbolicLink(), `no symlinks in the publish payload: ${entry.name}`);
        const relative = prefix + entry.name;
        return entry.isDirectory() ? filesUnder(join(directory, entry.name), relative + "/") : [relative];
    });
}

function assemblyNames(node, found = []) {
    if (typeof node === "string") {
        if (/\.(?:dll|exe)$/i.test(node))
            found.push(node.split("/").pop().replace(/\.(?:dll|exe)$/i, ""));
    } else if (node && typeof node === "object") {
        for (const value of Object.values(node))
            assemblyNames(value, found);
    }
    return found;
}

function checkShippedAssemblyVersions(directory) {
    const assets = JSON.parse(readFileSync(join(repo, "web/IC2.Web/obj/project.assets.json"), "utf8"));
    const packages = new Map();
    let framework = null;
    for (const [key, library] of Object.entries(assets.libraries)) {
        const cut = key.lastIndexOf("/");
        if (/\.Internal\.Assets$/.test(key.slice(0, cut))) {
            framework ??= key.slice(cut + 1);
        } else if (library.type === "package") {
            for (const name of assemblyNames(library)) {
                if (!packages.has(name))
                    packages.set(name, new Set([framework ?? "none"]));
                packages.get(name).add(key.slice(cut + 1));
            }
        }
    }
    assert.ok(framework, "project.assets.json names the framework version.");
    for (const versions of packages.values())
        versions.delete("none");
    const stale = [];
    let checked = 0;
    for (const file of readdirSync(join(directory, "_framework"))) {
        if (!file.endsWith(".wasm") || /^dotnet\.native\./.test(file))
            continue;
        const name = file.replace(/\.wasm$/i, "").replace(/\.[a-z0-9]{10}$/, "");
        if (name.startsWith("IC2."))
            continue;
        const bytes = readFileSync(join(directory, "_framework", file));
        const text = [0, 1].map(offset => bytes.subarray(offset).toString("utf16le")).find(candidate => candidate.includes("ProductVersion"));
        const shipped = text?.match(/ProductVersion.{0,4}?(\d+\.\d+\.\d+)/)?.[1];
        assert.ok(shipped, `the shipped assembly ${file} states no product version.`);
        checked++;
        const expected = [...(packages.get(name) ?? []), framework];
        if (!expected.includes(shipped))
            stale.push(`${name} ships ${shipped}, the project resolves ${expected.filter(version => version !== framework).join(", ") || framework}`);
    }
    assert.ok(checked > 100, `the version check read ${checked} shipped assemblies, expected the framework's.`);
    assert.deepEqual(stale, [], [
        `${stale.length} of ${checked} shipped assemblies are stale:`,
        ...stale.slice(0, 8),
        "Delete web/IC2.Web/obj and web/IC2.Web/bin, then publish into an empty folder (#2142, F8)."
    ].join("\n"));
    console.log(`Shipped assemblies match the project's packages: ${checked} checked against ${framework}.`);
}

function scanGame(directory) {
    const files = new Set(filesUnder(directory));
    const content = path => readFileSync(join(directory, path));
    for (const required of [...appSources, ...campaignSources, ...battleSources, ...soundSources])
        assert.ok(files.has(required), `missing published file: ${required}`);
    for (const file of files) {
        const base = file.replace(/\.(?:br|gz)$/, "");
        if (file !== base)
            assert.ok(files.has(base), `compressed asset has no uncompressed partner: ${file}`);
        const known = appSources.has(base) || campaignSources.has(base) || battleSources.has(base) || soundSources.has(base) ||
            wasm.test(base) || runtimeScripts.test(base) || runtimeIcu.test(base);
        assert.ok(known, `unexpected game file in the published payload: ${file}`);
        const source = base.startsWith("data/strategist-") ? `web/IC2.Web/wwwroot/${base}`
            : base === campaignCatalog ? catalogSource
            : campaignSources.has(base) ? base
            : battleSources.has(base) || soundSources.has(base) ? `assets/packs/authored/${base}` : null;
        if (source !== null) {
            const bytes = content(file);
            const unpacked = file.endsWith(".br") ? brotliDecompressSync(bytes)
                : file.endsWith(".gz") ? gunzipSync(bytes) : bytes;
            assert.ok(unpacked.equals(readFileSync(join(repo, source))), `published authored file differs: ${file}`);
        }
        if (file === base && wasm.test(base))
            assert.equal(content(file).subarray(0, 4).toString("hex"), "0061736d", `WASM signature for ${file}`);
    }
    assert.ok([...files].some(file => file.startsWith("_framework/blazor.webassembly.")),
        "published game includes the Blazor bootstrap");
    const entrypoint = content("index.html").toString("utf8").match(/src="(_framework\/blazor\.webassembly\.[a-z0-9]+\.js)"/);
    assert.ok(entrypoint && files.has(entrypoint[1]), "HTML references the emitted fingerprinted bootstrap");
    console.log(`Published game scan passed: ${files.size} files, ${campaignSources.size} campaign inputs, ${battleSources.size} authored battle images, ${soundSources.size} authored sound cues.`);
    checkShippedAssemblyVersions(directory);
}

if (mode === "--pages" || mode === "--pages-shell") {
    const observer = new Set([".nojekyll", "index.html", ...["index.html", "style.css", "playlist.mjs", "player.mjs", "manifest.json"]
        .map(file => `watch/${file}`)]);
    const files = filesUnder(root);
    for (const file of files.filter(file => !file.startsWith("play/"))) {
        assert.ok(observer.delete(file), `unexpected Pages shell file: ${file}`);
        if (file === "watch/manifest.json")
            validateManifest(JSON.parse(readFileSync(join(root, file), "utf8")));
        else if (file === "index.html")
            assert.deepEqual(readFileSync(join(root, file)), readFileSync(join(repo, "web/pages/index.html")));
        else if (file !== ".nojekyll")
            assert.deepEqual(readFileSync(join(root, file)), readFileSync(join(repo, "web/observer", file.slice("watch/".length))));
    }
    assert.equal(observer.size, 0, "verified Pages redirect and recordings are complete");
    assert.ok(files.includes("play/index.html"), "the Pages redirect has a published game target");
}
if (mode !== "--pages-shell") scanGame(mode === "--pages" ? join(root, "play") : root);
