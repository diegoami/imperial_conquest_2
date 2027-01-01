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
const victories = JSON.parse(readFileSync(new URL("../artifacts/experiments/staging/player-victories.json", import.meta.url)));
assert.deepEqual(catalog.map(d => d.nation).sort(), demoNations);
assert.deepEqual(catalog.map(({ nation, seed, round, finalStateHash }) => ({ nation, seed, round, finalStateHash })), victories.map(({ nation, seed, round, finalStateHash }) => ({ nation, seed, round, finalStateHash })));
assert.ok(victories.every(v => v.information === "player" && v.battleInformation === "player" && v.verifiedSeatSteps > 0 && v.milestones["334"] === v.round));
const research = JSON.parse(readFileSync(new URL("../web/IC2.Web/wwwroot/data/strategist-research.json", import.meta.url)));
const demoKeys = [...demoNations, ...research.campaigns.map(entry => entry.key)].sort();
const browser = await chromium.launch({
    channel: process.env.IC2_BROWSER_CHANNEL,
    executablePath: process.env.IC2_BROWSER_EXECUTABLE
});
try {
    const page = await browser.newPage({ hasTouch: true, viewport: { width: 390, height: 844 } });
    const errors = [];
    page.on("pageerror", error => errors.push(error.message));
    const button = name => page.getByRole("button", { name, exact: true });
    const progress = page.getByRole("region", { name: "Strategist progress" });
    const waitForRestartedSettings = async () => {
        await button("Pause").click({ timeout: 90000 });
        await progress.locator("summary").click({ timeout: 90000 });
    };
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
    assert.deepEqual((await selector.locator("option").evaluateAll(options => options.map(o => o.value))).sort(), demoKeys);
    assert.equal(await progress.locator(".demo-seed").innerText(), "Seed 58172");
    assert.match(await progress.locator(".demo-cities").textContent(), /\d+\s*\/\s*334 cities/);
    assert.equal(await button("Save").count(), 0, "the demo is read-only");
    await waitForLaterTurn(await turn());
    assert.equal(await autosave(), null);

    await button("Pause").click();
    await button("Resume").waitFor();
    const pausedAt = await turn();
    const delay = progress.locator(".demo-pace output");
    assert.equal(await delay.textContent(), "1.5 s");
    await button("Increase turn delay").tap();
    assert.equal(await delay.textContent(), "2.0 s");
    for (let i = 0; i < 4; i++) await button("Decrease turn delay").tap();
    assert.equal(await delay.textContent(), "0.35 s");
    for (const name of ["Strategist progress", "minimap", "Current wars"]) {
        await button("Minimize " + name).tap();
        await button("Restore " + name).tap();
    }
    await button("Restore Army locations").tap();
    const army = page.locator(".army-location").first();
    await army.waitFor();
    const camera = () => page.evaluate(() => window.ic2Map.readCamera(document.querySelector(".map-viewport")));
    const before = await camera();
    await army.tap();
    assert.notDeepEqual(await camera(), before);
    const enemies = await page.locator(".demo-wars [data-nation-mark]").evaluateAll(nodes => nodes.map(n => n.dataset.nationMark));
    const armies = page.getByLabel("Show armies of");
    assert.deepEqual(await armies.locator("option").evaluateAll(nodes => nodes.map(n => n.value)), ["carthage", ...enemies]);
    if (enemies.length) {
        await armies.selectOption(enemies[0]);
        assert.equal(await armies.inputValue(), enemies[0]);
    }
    await button("Minimize Army locations").tap();
    const grip = button("Move minimap");
    const start = await grip.boundingBox();
    await page.mouse.move(start.x + 7, start.y + 7);
    await page.mouse.down();
    await page.mouse.move(start.x + 47, start.y - 113, { steps: 5 });
    await page.mouse.up();
    assert.equal((await grip.boundingBox()).y, start.y - 120);
    await grip.press("ArrowRight");
    assert.equal((await grip.boundingBox()).x, start.x + 56);
    await page.waitForTimeout(1000);
    assert.equal(await turn(), pausedAt);
    const touch = await page.context().newCDPSession(page);
    const counter = button("Move Strategist progress");
    const box = await counter.boundingBox();
    const touchAt = (type, offset) => touch.send("Input.dispatchTouchEvent", {
        type, touchPoints: type === "touchEnd" ? [] : [{ x: box.x + 15, y: box.y + 15 + offset }]
    });
    await touchAt("touchStart", 0);
    await touchAt("touchMove", 48);
    await touchAt("touchEnd", 48);
    assert.equal((await counter.boundingBox()).y, box.y + 48);
    await touch.detach();
    await button("Resume").click();
    await waitForLaterTurn(pausedAt);
    assert.equal((await counter.boundingBox()).y, box.y + 48);
    await page.waitForFunction(
        () => Number(document.querySelector("#demo-tactical-battles")?.textContent) > 0,
        null, { timeout: 90000 });
    // Pause before changing settings so a new tactical replay cannot cover the controls.
    await button("Pause").click();
    await button("Resume").waitFor();
    await progress.locator("summary").click();
    const pace = progress.getByLabel("Battle speed");
    assert.equal(await pace.inputValue(), "100");
    await pace.selectOption("50");
    assert.equal(await delay.textContent(), "0.35 s");
    const show = page.locator("#demo-show-battles");
    assert.equal(await show.isChecked(), false);
    await show.check();
    await page.waitForURL(/show-battles=on/);
    await show.uncheck();
    await page.waitForURL(address => !address.searchParams.has("show-battles"));
    const modes = page.locator("#demo-computers");
    assert.equal(await modes.inputValue(), "showcase");
    await modes.selectOption("formula");
    await page.waitForURL(/computer-battles=formula/);
    await waitForRestartedSettings();
    assert.equal(await modes.inputValue(), "formula");
    await page.getByRole("checkbox", { name: /Repeat interrupted AI turn/ }).click({ timeout: 90000 });
    await page.waitForURL(/repeat-turn=on/);
    await waitForRestartedSettings();
    assert.equal(await modes.inputValue(), "formula");
    assert.ok(await page.getByRole("checkbox", { name: /Repeat interrupted AI turn/ }).isChecked());
    const reports = page.locator("#demo-reports");
    assert.equal(await reports.isChecked(), true);
    await reports.click({ timeout: 90000 });
    await page.waitForURL(/information=full/);
    await waitForRestartedSettings();
    assert.equal(await reports.isChecked(), false);
    await reports.click({ timeout: 90000 });
    await page.waitForURL(/information=player/);
    await reports.waitFor({ state: "attached", timeout: 60000 });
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

    // Rome attacks in its opening turn. The board must be a read-only replay.
    const watch = new URL(url);
    watch.searchParams.set("demo", "rome");
    watch.searchParams.set("show-battles", "on");
    await page.goto(watch.href);
    const board = page.getByRole("dialog", { name: "Tactical battle" });
    await board.waitFor({ timeout: 90000 });
    await button("Pause battle").click();
    await button("Resume battle").waitFor();
    assert.equal(await board.getByRole("grid").count(), 1);
    assert.equal(await button("Surrender").count(), 0);
    const battlePace = board.getByLabel("Battle speed");
    assert.equal(await battlePace.inputValue(), "50", "battle speed survives a new demo");
    await battlePace.selectOption("200");
    const pausedBoard = await board.innerText();
    await page.waitForTimeout(300);
    assert.equal(await board.innerText(), pausedBoard);
    await button("Resume battle").click();
    await button("Hide battles").click();
    await board.waitFor({ state: "hidden" });
    await page.waitForURL(address => !address.searchParams.has("show-battles"));
    assert.equal(await show.isChecked(), false);
    await waitForLaterTurn(0);
    await progress.locator("summary").click();
    assert.equal(await pace.inputValue(), "200", "board updates the same tactical preference");
    assert.equal(await delay.textContent(), "0.35 s", "campaign delay is independent and persists");
    assert.deepEqual(await autosave(), saved);

    const direct = new URL(url);
    direct.searchParams.set("play", "1");
    await page.goto(direct.href);
    await button("Begin").waitFor();
    assert.equal(await progress.count(), 0, "the direct play URL opens the chooser");
    assert.deepEqual(await autosave(), saved, "loading the chooser preserves a player autosave");

    const scored = research.campaigns.find(entry => entry.rules?.computerBattles === "formula" && entry.rules.repeatTurn);
    if (scored) {
        await page.goto(url);
        await selector.selectOption(scored.key, { timeout: 60000 });
        await page.waitForURL(address => address.searchParams.get("demo") === scored.key);
        await waitForRestartedSettings();
        assert.equal(await selector.inputValue(), scored.key);
        assert.equal(await progress.locator(".demo-seed").innerText(), `Seed ${scored.seed}`);
        assert.equal(await modes.inputValue(), "formula");
        assert.ok(await page.getByRole("checkbox", { name: /Repeat interrupted AI turn/ }).isChecked());
        assert.equal(await reports.isChecked(), scored.rules.information === "player");
    }

    assert.deepEqual(errors, []);
    console.log("Strategist demo auto-start, live turns, pause, and switch to player campaign verified.");
}
finally {
    await browser.close();
}
