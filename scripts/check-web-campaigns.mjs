import assert from "node:assert/strict";
import { createRequire } from "node:module";
import { resolve } from "node:path";

const [url, modulesRoot] = process.argv.slice(2);
if (!url || !modulesRoot)
    throw new Error("Usage: node scripts/check-web-campaigns.mjs <url> <playwright-root>");

const require = createRequire(resolve(modulesRoot, "package.json"));
const { chromium } = require("playwright");
const browser = await chromium.launch({ channel: process.env.IC2_BROWSER_CHANNEL });
try {
    const page = await browser.newPage({ viewport: { width: 1440, height: 900 } });
    await page.addInitScript(() => localStorage.setItem("ic2.web.human-battles", "Instant"));
    const loaded = new Set();
    page.on("request", request => {
        const input = new URL(request.url()).pathname.match(/\/data\/(?:worlds|scenarios|rulesets)\/[^/]+$/);
        if (input)
            loaded.add(input[0].slice(1));
    });
    const button = name => page.getByRole("button", { name, exact: true });
    await page.goto(url);
    await button("Begin").waitFor();
    const { campaigns, files } = await page.evaluate(async () =>
        (await fetch("data/campaign-catalog.json")).json());
    assert.equal(await page.locator(".campaign-card").count(), campaigns.length);
    assert.deepEqual([...loaded], [], "the chooser does not fetch any full scenario data");
    const expectedFiles = new Set();
    for (const campaign of campaigns) {
        await page.locator(`[data-campaign-thumbnail="${campaign.id}"]`).locator("..").click();
        const seats = await page.locator("#seat option").evaluateAll(options => options.map(option => option.value));
        assert.deepEqual(seats, campaign.seats.map(seat => seat.id));
        await button("Begin").click();
        await page.getByRole("heading", { name: "Realm", exact: true }).waitFor();
        await page.waitForFunction(id => window.ic2.saves.read(id, 0) !== null, campaign.id);
        const saved = await page.evaluate(id => JSON.parse(window.ic2.saves.read(id, 0).text).save, campaign.id);
        assert.deepEqual([saved.scenarioId, saved.worldId, saved.rulesetId], [campaign.id, campaign.worldId, campaign.rulesetId]);
        const presets = {
            "mediterranean-270bc-faithful": ["classical-faithful", "totalConquest", null, 270, "anyTime"],
            "mediterranean-270bc-improved": ["improved", "domination", 100, 20250920, "halfRoundStart"]
        };
        if (presets[campaign.id]) {
            assert.equal(saved.worldId, "mediterranean-270bc-classical", "the public presets use the shared authored variant");
            assert.equal(campaign.terrainFile, campaigns.find(entry => entry.id === "mediterranean-270bc").terrainFile);
            const profile = await page.evaluate(async ({ id, rulesetId }) => {
                const scenario = await (await fetch(`data/scenarios/${id}.json`)).json();
                const rules = await (await fetch(`data/rulesets/${rulesetId}.json`)).json();
                return [rules.id, scenario.victory.type, scenario.turnLimit, scenario.randomSeed, rules.combat.tactical.midBattleSave];
            }, campaign);
            assert.deepEqual(profile, presets[campaign.id]);
            await page.getByRole("button", { name: /End turn/ }).click();
            await page.waitForFunction(id => document.querySelector(".game-end") !== null ||
                window.ic2.saves.read(id, 0)?.summary.turn > 0, campaign.id);
            assert.ok(await page.locator(".game-end").isHidden(), "the preset continues after its opening turn");
        }
        expectedFiles.add(`data/scenarios/${campaign.id}.json`);
        expectedFiles.add(`data/worlds/${campaign.worldId}.json`);
        expectedFiles.add(`data/worlds/${campaign.terrainFile}`);
        expectedFiles.add(`data/rulesets/${campaign.rulesetId}.json`);
        assert.deepEqual([...loaded].sort(), [...expectedFiles].sort(), "only openings already chosen fetch their full inputs");
        await button("Menu").click();
        await button("Quit to campaign start").click();
        await button("Begin").waitFor();
        console.log(`Opened and autosaved ${campaign.title} (${campaign.id}).`);
    }
    assert.deepEqual([...loaded].sort(), [...files].sort());
    const latest = campaigns.at(-1);
    await page.reload();
    await page.getByRole("button", { name: /^Continue ·/ }).click();
    await page.getByText("Saved campaign reloaded.", { exact: true }).waitFor();
    assert.ok(await page.locator(".topbar").getByText(latest.title, { exact: true }).isVisible(),
        "Continue restores the latest campaign from a fresh page");
    console.log(`All ${campaigns.length} authored launches, save scopes, and catalog data dependencies passed.`);
} finally {
    await browser.close();
}
