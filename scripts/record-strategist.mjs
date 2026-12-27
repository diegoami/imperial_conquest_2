// Record the live browser at wall-clock speed, one complete session per nation.
import assert from "node:assert/strict";
import { execFileSync } from "node:child_process";
import { existsSync, mkdirSync, readFileSync, renameSync, writeFileSync } from "node:fs";
import { createRequire } from "node:module";
import { join, resolve } from "node:path";

const [base, modules, output, ...nations] = process.argv.slice(2);
if (!output || !nations.length)
    throw new Error("Usage: node scripts/record-strategist.mjs URL playwright-root output-dir carthage [greece ...]");
const params = new URL(base).searchParams;
assert.ok([null, "showcase"].includes(params.get("computer-battles")) && params.get("repeat-turn") !== "on",
    "The verified catalog requires historical map rules with no repeat.");
const showBattles = params.get("show-battles") === "on";
const information = params.get("information") ?? "player";
assert.ok(["full", "player", "campaign"].includes(information));
const player = information !== "full";
const catalog = information === "player"
    ? JSON.parse(readFileSync(new URL("../artifacts/experiments/staging/player-victories.json", import.meta.url)))
    : player
    ? JSON.parse(readFileSync(new URL("../artifacts/experiments/staging/player-reports.json", import.meta.url))).filter(r => r.won)
    : JSON.parse(readFileSync(new URL("../web/IC2.Web/wwwroot/data/strategist-historical.json", import.meta.url)));
const require = createRequire(resolve(modules, "package.json"));
const { chromium } = require("playwright");
const size = { width: 1920, height: 1080 };
const probe = path => Number(execFileSync("ffprobe", ["-v", "error", "-show_entries", "format=duration",
    "-of", "default=noprint_wrappers=1:nokey=1", path], { encoding: "utf8" }));
const jobs = nations.flatMap(nation => {
    if (nation === "all") return catalog;
    const run = catalog.find(d => d.nation === nation);
    assert.ok(run, "No verified win in this mode for " + nation);
    return [run];
});
mkdirSync(output, { recursive: true });
const browser = await chromium.launch({ executablePath: process.env.IC2_BROWSER_EXECUTABLE });
try {
    for (const run of jobs) {
        const stem = join(output, run.nation + "-" + run.seed + (information === "player" ? "-player-focus" : player ? "-player" : "") + (showBattles ? "-battles" : ""));
        for (const suffix of [".webm", ".mp4", ".partial.mp4", ".json"])
            if (existsSync(stem + suffix)) throw new Error("Already recorded " + stem);
        const context = await browser.newContext({ viewport: size, recordVideo: { dir: output, size } });
        const page = await context.newPage();
        const video = page.video();
        const url = new URL(base);
        url.searchParams.delete("play");
        url.searchParams.set("demo", run.nation);
        const started = Date.now();
        try {
            await page.goto(url.href, { timeout: 120000 });
            await page.locator(".demo-choice").waitFor({ timeout: 120000 });
            assert.equal(await page.locator(".demo-choice").inputValue(), run.nation);
            assert.equal(await page.locator(".demo-seed").innerText(), "Seed " + run.seed);
            assert.equal(await page.locator("#demo-reports").isChecked(), player);
            assert.equal(await page.locator("#demo-show-battles").isChecked(), showBattles);
            let previous = -1;
            while (!await page.locator(".game-end").count()) {
                const turn = Number(await page.locator("#turn").innerText());
                console.log(run.nation, "round", turn, "of", run.round, await page.locator(".demo-cities").innerText());
                assert.ok(turn > previous && turn <= run.round, "Unexpected round");
                previous = turn;
                await page.waitForFunction(t => document.querySelector(".game-end") ||
                    Number(document.querySelector("#turn")?.textContent) >= t, Math.min(run.round, turn + 10),
                    { timeout: showBattles ? 3600000 : 300000 });
            }
            assert.equal(await page.locator(".game-end").getAttribute("data-demo-hash"), run.finalStateHash);
            assert.equal(Number(await page.locator("#turn").innerText()), run.round);
            assert.equal(await page.locator(".demo-cities").innerText(), "334 / 334 cities");
            await page.waitForTimeout(5000);
        } finally {
            await context.close();
        }
        const seconds = (Date.now() - started) / 1000;
        const raw = stem + ".webm";
        renameSync(await video.path(), raw);
        const duration = probe(raw);
        assert.ok(Math.abs(duration - seconds) < Math.max(6, seconds * 0.02), "Recording duration differs from wall time");
        execFileSync("ffmpeg", ["-v", "error", "-n", "-i", raw, "-c:v", "libx264", "-preset", "veryfast",
            "-crf", "16", "-pix_fmt", "yuv420p", "-movflags", "+faststart", stem + ".partial.mp4"]);
        assert.ok(Math.abs(probe(stem + ".partial.mp4") - duration) < 0.2);
        renameSync(stem + ".partial.mp4", stem + ".mp4");
        writeFileSync(stem + ".json", JSON.stringify({ ...run, showBattles, computerBattles: "map", mapPeace: "legacy", repeatTurn: false, information: player ? "player" : "full", battleInformation: information === "player" ? "player" : "full", seconds, duration, ...size }, null, 2) + "\n");
        console.log("Verified", stem + ".mp4");
    }
} finally {
    await browser.close();
}
