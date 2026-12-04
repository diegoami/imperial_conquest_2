import assert from "node:assert/strict";
import { mkdirSync } from "node:fs";
import { createRequire } from "node:module";
import { resolve } from "node:path";

// Issue #2040/#2041 evidence: the start and map screens of both shipped campaigns at the
// checked viewports, with the map at whole-map (L1) and local (L3) zoom. Pass a scheme id
// as the fourth argument to capture that colour scheme, and "poster" as the fifth to
// capture only the 1440x900 and 768x1024 viewports.
const [url, modulesRoot, screenshots, scheme, sizes] = process.argv.slice(2);
if (!url || !modulesRoot || !screenshots)
    throw new Error("Usage: node scripts/capture-web-look.mjs <url> <playwright-root> <screenshots-dir> [scheme] [poster]");

const require = createRequire(resolve(modulesRoot, "package.json"));
const { chromium } = require("playwright");
const browser = await chromium.launch({ channel: process.env.IC2_BROWSER_CHANNEL });
mkdirSync(screenshots, { recursive: true });

const viewports = sizes === "poster"
    ? [[1440, 900], [768, 1024]]
    : [[1440, 900], [1280, 720], [1024, 640], [768, 1024]];
const prefix = scheme ? `${scheme}-` : "";
const campaigns = [
    { id: "italy-500bc", card: /Italy, 500 BC/ },
    { id: "mediterranean-270bc", card: /Classical Mediterranean, 270 BC/ }
];

for (const [width, height] of viewports) {
    for (const campaign of campaigns) {
        const page = await browser.newPage({
            viewport: { width, height }, hasTouch: width === 768,
            colorScheme: scheme === "parchment" ? "light" : "dark"
        });
        if (scheme)
            await page.addInitScript(value => localStorage.setItem("ic2.web.scheme", value), scheme);
        await page.goto(url);
        const download = page.getByRole("link", { name: "Download desktop game" });
        await download.waitFor({ timeout: 60000 });
        const card = page.getByRole("button", { name: campaign.card });
        await card.click({ timeout: 60000 });
        await page.getByRole("button", { name: "Begin" }).waitFor({ state: "visible" });
        await page.waitForTimeout(300);
        await page.screenshot({ path: resolve(screenshots, `${prefix}${width}x${height}-${campaign.id}-start.png`) });
        await page.getByRole("button", { name: "Begin" }).click({ timeout: 60000 });
        await page.getByText("L3 Local", { exact: true }).waitFor({ timeout: 60000 });
        await page.waitForTimeout(300);
        await page.screenshot({ path: resolve(screenshots, `${prefix}${width}x${height}-${campaign.id}-L3.png`) });
        await page.locator(".map-viewport").focus();
        await page.keyboard.press("f");
        await page.getByText("L1 Whole", { exact: true }).waitFor();
        await page.waitForTimeout(300);
        await page.screenshot({ path: resolve(screenshots, `${prefix}${width}x${height}-${campaign.id}-L1.png`) });
        await page.close();
        console.log(`captured ${prefix}${width}x${height} ${campaign.id}`);
    }
}
await browser.close();
