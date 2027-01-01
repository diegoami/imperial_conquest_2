import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { createRequire } from "node:module";
import { resolve } from "node:path";

const [url, modulesRoot] = process.argv.slice(2);
if (!url || !modulesRoot)
    throw new Error("Usage: node scripts/check-web-pairs.mjs <url> <playwright-root>");

const require = createRequire(resolve(modulesRoot, "package.json"));
const { chromium } = require("playwright");
const browser = await chromium.launch({ executablePath: process.env.IC2_BROWSER_EXECUTABLE });
try {
    for (const pair of ["dacia-thracia", "galatia-bithynia", "illyria-greece"]) {
        for (const joint of [false, true]) {
            const page = await browser.newPage();
            const errors = [];
            page.on("pageerror", error => errors.push(error.message));
            const start = new URL(url);
            start.searchParams.set("play", "1");
            await page.goto(start.href);
            await page.getByLabel("Seats", { exact: true }).selectOption(pair, { timeout: 60000 });
            await page.getByLabel("Joint alliance", { exact: true }).setChecked(joint);
            await page.getByRole("button", { name: "Begin", exact: true }).click();
            const end = page.getByRole("button", { name: /^End turn/ });
            await end.waitFor({ timeout: 60000 });
            const label = page.locator(".campaign-seat");
            const first = await label.textContent();
            const readAutosave = () => window.ic2.saves.read("classical-mediterranean", 0);
            await page.waitForFunction(readAutosave);
            const saved = await page.evaluate(readAutosave);
            const state = JSON.parse(saved.text).save.state;
            const order = state.turnOrder.filter(nation => pair.split("-").includes(nation));
            assert.equal(state.nations.filter(nation => nation.control === "human").length, 2);
            assert.equal(state.jointAlliance?.id ?? null, joint ? pair : null);

            await end.click();
            await page.waitForFunction(previous => document.querySelector(".campaign-seat")?.textContent !== previous, first);
            const second = await label.textContent();
            assert.notEqual(first, second);
            await page.waitForFunction(previous => window.ic2.saves.read("classical-mediterranean", 0)?.text !== previous, saved.text);
            const handedOff = await page.evaluate(readAutosave);
            const next = JSON.parse(handedOff.text).save.state;
            assert.equal(next.turnOrder[next.activeSeatIndex], order[1]);

            await page.reload();
            await page.getByRole("button", { name: /^Continue ·/ }).click({ timeout: 60000 });
            await end.waitFor({ timeout: 60000 });
            assert.equal(await label.textContent(), second);
            await end.click();
            await page.waitForFunction(previous => document.querySelector(".campaign-seat")?.textContent === previous, first);
            if (pair === "dacia-thracia" && joint) {
                await page.evaluate(({ initial, nextSeat }) => {
                    const envelope = JSON.parse(initial.text);
                    envelope.save.state.nations.find(nation => nation.id === nextSeat).treasury = -10000;
                    window.ic2.saves.put({ ...initial, text: JSON.stringify(envelope) });
                }, { initial: saved, nextSeat: order[1] });
                await page.reload();
                await page.getByRole("button", { name: /^Continue ·/ }).click({ timeout: 60000 });
                await end.click({ timeout: 60000 });
                await page.waitForFunction(deposed => {
                    const save = window.ic2.saves.read("classical-mediterranean", 0);
                    const nation = JSON.parse(save.text).save.state.nations.find(nation => nation.id === deposed);
                    return nation.control === "ai";
                }, order[1]);
                assert.equal(await label.textContent(), first);
                assert.ok(await end.isEnabled());
            }
            assert.deepEqual(errors, []);
            await page.close();
            console.log(`${pair} ${joint ? "joint" : "normal"}: started, handed off, reloaded and handed back`);
        }
    }
    const catalog = JSON.parse(readFileSync(new URL("../web/IC2.Web/wwwroot/data/strategist-research.json", import.meta.url)));
    for (const opening of catalog.jointStarts) {
        const page = await browser.newPage();
        const start = new URL(url);
        start.searchParams.set("play", "1");
        await page.goto(start.href);
        await page.getByRole("button", { name: new RegExp(`Joint alliance · Seed ${opening.seed}$`) })
            .click({ timeout: 60000 });
        await page.waitForFunction(() => window.ic2.saves.read("classical-mediterranean", 0) !== null);
        const state = await page.evaluate(() => JSON.parse(window.ic2.saves.read("classical-mediterranean", 0).text).save.state);
        assert.equal(state.jointAlliance?.id, opening.pair);
        assert.deepEqual(state.nations.filter(nation => nation.control === "human").map(nation => nation.id).sort(),
            opening.pair.split("-").sort());
        await page.close();
        console.log(`Direct joint start ${opening.pair} · seed ${opening.seed} verified`);
    }
} finally {
    await browser.close();
}
