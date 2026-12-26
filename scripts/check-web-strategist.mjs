import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { createRequire } from "node:module";
import { resolve } from "node:path";

const [url, modulesRoot] = process.argv.slice(2);
if (!url || !modulesRoot)
    throw new Error("Usage: node scripts/check-web-strategist.mjs <url> <playwright-root>");

const require = createRequire(resolve(modulesRoot, "package.json"));
const { chromium } = require("playwright");
const excludedFromDemo = ["dacia", "gaul", "illyria", "numidia", "celtiberia", "galatia", "thracia"];
const demoNations = ["armenia", "bithynia", "carthage", "greece", "macedonia", "media", "ptolemaic", "rome", "seleucid"];
const catalog = JSON.parse(readFileSync(new URL("../web/IC2.Web/wwwroot/data/strategist-demos.json", import.meta.url)));
const victories = JSON.parse(readFileSync(new URL("../artifacts/experiments/strategy-atlas/victories.json", import.meta.url)));
assert.deepEqual(catalog.map(d => d.nation).sort(), demoNations);
assert.deepEqual(catalog, victories.map(({ nation, seed, round, finalStateHash }) => ({ nation, seed, round, finalStateHash })));
assert.ok(victories.every(v => v.verifiedSeatSteps > 0 && v.milestones["334"] === v.round));
const browser = await chromium.launch({
    channel: process.env.IC2_BROWSER_CHANNEL,
    executablePath: process.env.IC2_BROWSER_EXECUTABLE
});
try {
    const page = await browser.newPage({ viewport: { width: 390, height: 844 } });
    const errors = [];
    page.on("pageerror", error => errors.push(error.message));
    const button = name => page.getByRole("button", { name, exact: true });
    const progress = page.getByRole("region", { name: "Strategist progress" });
    const turn = async () => Number(await progress.locator("#turn").textContent());
    const autosave = () => page.evaluate(() => window.ic2.saves.read("classical-mediterranean", 0));
    const waitForLaterTurn = previous => page.waitForFunction(
        round => Number(document.querySelector(".demo-progress #turn")?.textContent) > round,
        previous, { timeout: 90000 });

    await page.goto(url);
    await button("Pause").waitFor({ timeout: 60000 });
    const nation = await progress.locator("[data-nation-mark]").getAttribute("data-nation-mark");
    assert.equal(nation, "carthage");
    const selector = progress.getByRole("combobox", { name: "Watch another civilization" });
    assert.deepEqual((await selector.locator("option").evaluateAll(options => options.map(o => o.value))).sort(), demoNations);
    assert.equal(await progress.locator(".demo-seed").innerText(), "Seed 58172");
    assert.match(await progress.locator(".demo-cities").textContent(), /\d+\s*\/\s*334 cities/);
    assert.equal(await button("Save").count(), 0, "the demo is read-only");
    await waitForLaterTurn(await turn());
    assert.equal(await autosave(), null);

    await button("Pause").click();
    await button("Resume").waitFor();
    const pausedAt = await turn();
    await page.waitForTimeout(1000);
    assert.equal(await turn(), pausedAt);
    await button("Resume").click();
    await waitForLaterTurn(pausedAt);
    await page.waitForFunction(
        () => Number(document.querySelector("#demo-tactical-battles")?.textContent) > 0,
        null, { timeout: 90000 });
    const reports = page.getByRole("checkbox", { name: /Player reports/ });
    assert.equal(await reports.isChecked(), false);
    await reports.check();
    await page.waitForURL(/information=player/);
    await reports.waitFor({ timeout: 60000 });
    assert.equal(await reports.isChecked(), true);
    await waitForLaterTurn(await turn());
    await selector.selectOption("greece");
    await page.waitForURL(/demo=greece/);
    await progress.locator('[data-nation-mark="greece"]').waitFor({ timeout: 60000 });
    assert.equal(await selector.inputValue(), "greece");
    assert.equal(await reports.isChecked(), true);
    assert.equal(await progress.locator(".demo-seed").innerText(), "Seed 59151");
    await button("Play a campaign").click();
    await button("Begin").waitFor();
    assert.equal(await autosave(), null, "leaving the demo does not autosave it");
    assert.equal(await page.locator("#seat").inputValue(), "rome");
    const playable = await page.locator("#seat option").evaluateAll(options => options.map(option => option.value));
    assert.deepEqual(playable.sort(), [...demoNations, ...excludedFromDemo].sort(),
        "all sixteen Classical nations remain playable from the campaign chooser");

    await button("Begin").click();
    await page.getByRole("button", { name: /End turn/ }).waitFor({ timeout: 60000 });
    await page.waitForFunction(() => window.ic2.saves.read("classical-mediterranean", 0) !== null);
    const saved = await autosave();

    const direct = new URL(url);
    direct.searchParams.set("play", "1");
    await page.goto(direct.href);
    await button("Begin").waitFor();
    assert.equal(await progress.count(), 0, "the direct play URL opens the chooser");
    assert.deepEqual(await autosave(), saved, "loading the chooser preserves a player autosave");
    assert.deepEqual(errors, []);
    console.log("Strategist demo auto-start, live turns, pause, and switch to player campaign verified.");
}
finally {
    await browser.close();
}
