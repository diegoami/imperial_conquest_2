import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { createRequire } from "node:module";
import { resolve } from "node:path";
import { checkMap, checkReferenceWorld, readCamera, traceMapDrawing } from "./check-web-map.mjs";

const [url, desktopSavePath, modulesRoot, moveReferencePath] = process.argv.slice(2);
if (!url || !desktopSavePath || !modulesRoot) {
    throw new Error("Usage: node scripts/check-web-proof.mjs <url> <desktop-save> <playwright-root>");
}
const require = createRequire(resolve(modulesRoot, "package.json"));
const { chromium } = require("playwright");
const normalizeLines = text => text.replaceAll("\r\n", "\n");
const desktop = normalizeLines(readFileSync(desktopSavePath, "utf8"));
const browser = await chromium.launch({ channel: process.env.IC2_BROWSER_CHANNEL });

try {
    const page = await browser.newPage({ viewport: { width: 1440, height: 900 } });
    await traceMapDrawing(page);
    const errors = [];
    page.on("pageerror", error => {
        errors.push(error.message);
        console.error(error.message);
    });
    await page.goto(url);
    await page.getByRole("button", { name: "Preview destination" }).waitFor({ timeout: 60000 });
    assert.match(await page.locator("#force").textContent(), /army-rome \(100, 105\)/);
    await page.waitForFunction(() =>
        document.querySelector("canvas").getContext("2d").getImageData(0, 0, 1, 1).data[3] === 255);

    await checkMap(page);
    const camera = await readCamera(page);
    const saveButton = page.getByRole("button", { name: "Save", exact: true });
    const readSave = async () => normalizeLines(await page.evaluate(() => localStorage.getItem("ic2.web.proof.italy-500bc")));
    await saveButton.click();
    const beforeMove = await readSave();
    const canvas = page.locator(".map-viewport");
    const reach = await canvas.evaluate(element => window.ic2Map.readReach(element));
    assert.ok(reach.length >= 20, "reach shows enough distinct destinations for the opening army");
    assert.deepEqual(reach.find(tile => tile.x === 101 && tile.y === 105), { x: 101, y: 105, cost: 1 });
    if (moveReferencePath) {
        const trials = normalizeLines(readFileSync(moveReferencePath, "utf8"))
            .split(/(?=^> move army-rome )/m).slice(1);
        assert.ok(trials.length >= 20, "the engine samples ample destinations including coast, forest and mountains");
        for (const trial of trials) {
            const [, x, y] = trial.match(/^> move army-rome (\d+) (\d+)/);
            const accepted = trial.match(/to \((\d+),(\d+)\), spending (\d+)/);
            const expected = accepted && accepted[1] === x && accepted[2] === y && (x !== "100" || y !== "105")
                ? Number(accepted[3]) : undefined;
            assert.equal(reach.find(tile => tile.x === Number(x) && tile.y === Number(y))?.cost,
                expected, `browser reach and cost agree with native movement at (${x}, ${y})`);
        }
    }
    assert.equal(await page.locator("#moves-left").textContent(), "8");
    assert.match(await page.locator("#order-cost").textContent(), /1 of 8 moves/);
    await canvas.focus();
    await page.keyboard.press("Enter");
    await page.waitForFunction(() => document.querySelector("#result").textContent.includes("moved from (100,105) to (101,105)"));
    assert.equal(await page.locator("#moves-left").textContent(), "7");
    assert.deepEqual(await readCamera(page), camera, "issuing a move preserves the camera");
    await page.keyboard.press("Control+z");
    await page.waitForFunction(() => document.querySelector("#moves-left").textContent === "8");
    await saveButton.click();
    assert.equal(await readSave(), beforeMove, "Undo restores the original canonical save exactly");
    const box = await canvas.boundingBox();
    const coast = { x: box.x + box.width / 2 + (92.5 - camera.x) * camera.scale,
        y: box.y + box.height / 2 + (109.5 - camera.y) * camera.scale };
    await page.mouse.move(coast.x, coast.y);
    await page.getByText("Sea: armies cannot enter. Embark from a port with a fleet.", { exact: true }).waitFor();
    assert.equal(await canvas.evaluate(element => getComputedStyle(element).cursor), "not-allowed");
    await page.mouse.click(coast.x, coast.y);
    assert.equal(await page.locator("#moves-left").textContent(), "8");
    await saveButton.click();
    assert.equal(await readSave(), beforeMove, "clicking a sea tile changes no campaign state");
    const target = { x: box.x + box.width / 2 + 2 * camera.scale, y: box.y + box.height / 2 };
    await page.mouse.click(target.x, target.y);
    await page.locator("#order-cost").waitFor();
    await page.mouse.click(target.x, target.y);
    await page.waitForFunction(() => document.querySelector("#moves-left").textContent === "7");
    const initialTurn = Number(await page.locator("#turn").textContent());
    await page.getByRole("button", { name: "End turn" }).click();
    await page.waitForFunction(turn => Number(document.querySelector("#turn").textContent) > turn, initialTurn);
    assert.deepEqual(await readCamera(page), camera, "ending the turn preserves the camera");
    assert.ok(await page.getByRole("button", { name: "Undo", exact: true }).isDisabled());

    await page.getByRole("button", { name: "Save", exact: true }).click();
    await page.getByText("Saved in this browser.", { exact: true }).waitFor();
    assert.ok(await readSave() === desktop, "browser and native CLI wrote the same canonical save");

    await page.reload();
    await page.getByRole("button", { name: "Reload save" }).click();
    await page.getByText("Saved campaign reloaded.", { exact: true }).waitFor();
    await page.getByRole("button", { name: "Save", exact: true }).click();
    await page.getByText("Saved in this browser.", { exact: true }).waitFor();
    assert.ok(await readSave() === desktop, "reloaded browser game preserved the desktop save state");
    console.log("Browser and desktop matched after movement, end turn, save and reload.");
    await checkReferenceWorld(page, url);
    assert.deepEqual(errors, [], "no browser errors");
} catch (error) {
    console.error(await browser.contexts()[0]?.pages()[0]?.locator("body").innerText());
    throw error;
} finally {
    await browser.close();
}
