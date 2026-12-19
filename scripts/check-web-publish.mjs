import assert from "node:assert/strict";
import { readdirSync, readFileSync } from "node:fs";
import { join, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { brotliDecompressSync, gunzipSync } from "node:zlib";
import { validateManifest } from "../web/observer/playlist.mjs";

const [target, mode] = process.argv.slice(2);
if (!target || (mode && mode !== "--pages"))
    throw new Error("Usage: node scripts/check-web-publish.mjs <wwwroot-or-pages-root> [--pages]");

const repo = fileURLToPath(new URL("../", import.meta.url));
const root = resolve(target);
const campaignCatalog = "data/campaign-catalog.json";
const catalogSource = `web/IC2.Web/wwwroot/${campaignCatalog}`;
const { files: campaignFiles } = JSON.parse(readFileSync(join(repo, catalogSource), "utf8"));
const campaignSources = new Set(campaignFiles);
const appSources = new Set([
    "index.html", "app.css", "app.js", "map.js", "nation-marks.js", "battle-art.js", campaignCatalog,
    // The desktop interface fonts, shipped with their licence and provenance (#2040, AC-25).
    "fonts/Cinzel.ttf", "fonts/SourceSans3.ttf", "fonts/OFL.txt"
]);
const battleSources = new Set([
    "battle/ground.bmp",
    ...["archers", "heavy_cavalry", "heavy_chariot", "heavy_infantry", "light_cavalry", "light_chariot", "light_infantry"]
        .flatMap(unit => ["large", "medium", "small"].map(size => `battle/unit_${unit}_${size}.bmp`))
]);
const { assets: authoredAssets } = JSON.parse(readFileSync(join(repo, "assets/packs/authored/manifest.json"), "utf8"));
const manifestBattleSources = Object.entries(authoredAssets)
    .filter(([key]) => key === "battle.ground" || key.startsWith("battle.unit."))
    .map(([, path]) => path);
assert.deepEqual(manifestBattleSources.sort(), [...battleSources].sort(),
    "The battle publish allowlist must match the authored ground and unit entries in the manifest.");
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

function scanGame(directory) {
    const files = new Set(filesUnder(directory));
    const content = path => readFileSync(join(directory, path));
    for (const required of [...appSources, ...campaignSources, ...battleSources])
        assert.ok(files.has(required), `missing published file: ${required}`);
    for (const file of files) {
        const base = file.replace(/\.(?:br|gz)$/, "");
        if (file !== base)
            assert.ok(files.has(base), `compressed asset has no uncompressed partner: ${file}`);
        const known = appSources.has(base) || campaignSources.has(base) || battleSources.has(base) ||
            wasm.test(base) || runtimeScripts.test(base) || runtimeIcu.test(base);
        assert.ok(known, `unexpected game file in the published payload: ${file}`);
        const source = base === campaignCatalog ? catalogSource
            : campaignSources.has(base) ? base : battleSources.has(base) ? `assets/packs/authored/${base}` : null;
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
    console.log(`Published game scan passed: ${files.size} files, ${campaignSources.size} authored campaign inputs, ${battleSources.size} authored battle images.`);
}

if (mode === "--pages") {
    const observer = new Set([".nojekyll", "index.html", "style.css", "playlist.mjs", "player.mjs", "manifest.json"]);
    const files = filesUnder(root);
    for (const file of files.filter(file => !file.startsWith("play/"))) {
        assert.ok(observer.delete(file), `unexpected Pages shell file: ${file}`);
        if (file === "manifest.json")
            validateManifest(JSON.parse(readFileSync(join(root, file), "utf8")));
        else if (file !== ".nojekyll")
            assert.deepEqual(readFileSync(join(root, file)), readFileSync(join(repo, "web/observer", file)));
    }
    assert.equal(observer.size, 0, "verified observer shell is complete");
}
scanGame(mode === "--pages" ? join(root, "play") : root);
