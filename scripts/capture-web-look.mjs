import assert from "node:assert/strict";
import { mkdirSync } from "node:fs";
import { createRequire } from "node:module";
import { resolve } from "node:path";

// Issue #2040 evidence: the start and map screens of both shipped campaigns at the four
// checked viewports, with the map at whole-map (L1) and local (L3) zoom.
const [url, modulesRoot, screenshots] = process.argv.slice(2);
if (!url || !modulesRoot || !screenshots)
    throw new Error("Usage: node scripts/capture-web-look.mjs <url> <playwright-root> <screenshots-dir>");

const require = createRequire(resolve(modulesRoot, "package.json"));
const { chromium } = require("playwright");
const browser = await chromium.launch({ channel: process.env.IC2_BROWSER_CHANNEL });
mkdirSync(screenshots, { recursive: true });

const campaigns = [
    { id: "italy-500bc", card: /Italy, 500 BC/ },
    { id: "mediterranean-270bc", card: /Classical Mediterranean, 270 BC/ }
];

for (const [width, height] of [[1440, 900], [1280, 720], [1024, 640], [768, 1024]]) {
    for (const campaign of campaigns) {
        const page = await browser.newPage({ viewport: { width, height }, hasTouch: width === 768 });
        await page.goto(url);
        const download = page.getByRole("link", { name: "Download desktop game" });
        await download.waitFor({ timeout: 60000 });
        const card = page.getByRole("button", { name: campaign.card });
        await card.click({ timeout: 60000 });
        await page.getByRole("button", { name: "Begin" }).waitFor({ state: "visible" });
        await page.waitForTimeout(300);
        await page.screenshot({ path: resolve(screenshots, `${width}x${height}-${campaign.id}-start.png`) });
        await page.getByRole("button", { name: "Begin" }).click({ timeout: 60000 });
        await page.getByText("L3 Local", { exact: true }).waitFor({ timeout: 60000 });
        await page.waitForTimeout(300);
        await page.screenshot({ path: resolve(screenshots, `${width}x${height}-${campaign.id}-L3.png`) });
        await page.locator(".map-viewport").focus();
        await page.keyboard.press("f");
        await page.getByText("L1 Whole", { exact: true }).waitFor();
        await page.waitForTimeout(300);
        await page.screenshot({ path: resolve(screenshots, `${width}x${height}-${campaign.id}-L1.png`) });
        await page.close();
        console.log(`captured ${width}x${height} ${campaign.id}`);
    }
}
await browser.close();
