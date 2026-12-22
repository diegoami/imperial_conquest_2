// Drives the MCP host's diagnostic page (src/IC2.Server/wwwroot) in Chromium (#2155). It starts the built
// host on a free port with a scratch data directory, takes the admin token from the host's own output, and
// walks the page the way a person does. The four defects of 2026-12-20 (#2145, #2147, #2149, #2151) are
// each covered by a step here.
import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import { mkdtempSync, rmSync } from "node:fs";
import { createRequire } from "node:module";
import { createServer } from "node:net";
import { tmpdir } from "node:os";
import { join, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const root = fileURLToPath(new URL("../", import.meta.url));
const [modulesRoot, serverDll = join(root, "src/IC2.Server/bin/Release/net10.0/IC2.Server.dll")] = process.argv.slice(2);
if (!modulesRoot) {
    throw new Error("Usage: node scripts/check-mcp-diagnostic-page.mjs <playwright-root> [server-dll]");
}
const require = createRequire(resolve(modulesRoot, "package.json"));
const { chromium } = require("playwright");

const freePort = () => new Promise((ok, fail) => {
    const probe = createServer();
    probe.once("error", fail);
    probe.listen(0, "127.0.0.1", () => {
        const { port } = probe.address();
        probe.close(() => ok(port));
    });
});

const port = await freePort();
const url = `http://127.0.0.1:${port}`;
const scratch = mkdtempSync(join(tmpdir(), "ic2-diagnostic-page-"));
const host = spawn("dotnet", [serverDll, "serve", "--data-dir", scratch, "--urls", url, "--game-data", join(root, "data")],
    { stdio: ["ignore", "pipe", "pipe"] });
let output = "";
host.stdout.on("data", chunk => { output += chunk; });
host.stderr.on("data", chunk => { output += chunk; });
const hostExited = new Promise(ok => host.once("exit", ok));
const browser = await chromium.launch({ channel: process.env.IC2_BROWSER_CHANNEL });

try {
    let adminToken = null;
    const deadline = Date.now() + 90000;
    for (;;) {
        const issued = output.match(/^\s*admin:(\S+)\s*$/m);
        if (issued) {
            try {
                if ((await fetch(url)).ok) {
                    adminToken = issued[1];
                    break;
                }
            } catch {
                // not listening yet
            }
        }
        if (Date.now() > deadline) {
            throw new Error(`the host did not start within 90 seconds:\n${output}`);
        }
        await new Promise(done => setTimeout(done, 200));
    }

    const page = await browser.newPage({ viewport: { width: 1400, height: 1100 } });
    const pageErrors = [];
    page.on("pageerror", error => pageErrors.push(String(error)));
    const token = page.locator("#admin-token");
    const banner = page.locator("#error");
    const setToken = async value => {
        await token.fill(value);
        await token.press("Tab");
    };

    // A fresh page has no scenarios; the admin token fills the list without a reload (#2145).
    await page.goto(url);
    await page.evaluate(() => { window.loadedOnce = true; });
    assert.equal(await page.locator("#scenario option").count(), 0, "no scenarios before a token is given");
    await setToken(adminToken);
    await page.waitForFunction(() => document.querySelectorAll("#scenario option").length > 0,
        null, { timeout: 15000 }).catch(() => {
        throw new assert.AssertionError({ message: "the scenario list fills when the admin token is entered (#2145)" });
    });
    assert.equal(await page.evaluate(() => window.loadedOnce), true, "the page was not reloaded");

    // Three human seats give three token rows (#2147).
    await page.locator("#scenario").selectOption("italy-500bc");
    await page.locator("#seed").fill("9");
    for (const nation of ["rome", "etruria", "samnites"]) {
        await page.getByLabel(`Kind of the ${nation} seat`).selectOption("human");
    }
    await page.getByRole("button", { name: "Create campaign" }).click();
    await page.waitForFunction(() => !document.querySelector("#created").hidden || !document.querySelector("#error").hidden,
        null, { timeout: 30000 });
    assert.ok(await page.locator("#created").isVisible(), "the campaign is created and its seat tokens are shown (#2147)");
    const campaignId = (await page.locator("#created-id").textContent()).trim();
    assert.match(campaignId, /\S/, "the created campaign has an id");
    const rows = await page.locator("#tokens tbody tr").evaluateAll(body =>
        body.map(row => [row.children[0].textContent.trim(), row.children[1].textContent.trim()]));
    assert.deepEqual(rows.map(row => row[0]).sort(), ["etruria", "rome", "samnites"], "three seat tokens are shown");
    for (const [, seatToken] of rows) {
        assert.match(seatToken, /^[0-9a-f]{32,}$/, "a seat token is shown in full");
    }
    const tokens = Object.fromEntries(rows);

    // The campaign view lists every seat; the host plays the computer seats up to the first human one.
    await page.getByRole("button", { name: "Open in the campaign view" }).click();
    await page.locator("#campaign").waitFor({ state: "visible" });
    await page.waitForFunction(() => document.querySelectorAll("#seats tbody tr").length > 0);
    assert.equal(await page.locator("#seats tbody tr").count(), 12, "every nation of the scenario is a seat");
    await page.waitForFunction(() => /Active seat: (rome|etruria|samnites)\b/.test(document.querySelector("#turn-banner").textContent),
        null, { timeout: 60000 });
    const active = (await page.locator("#turn-banner").textContent()).match(/Active seat: (\w+)/)[1];

    // The seat console connects with that seat's token and lists every order.
    await page.locator("#nav-console").click();
    await page.locator("#seat-campaign").fill(campaignId);
    await page.locator("#seat-token").fill(tokens[active]);
    await page.getByRole("button", { name: "Connect" }).click();
    await page.locator("#console-body").waitFor({ state: "visible" });
    assert.match(await page.locator("#console-status").textContent(), new RegExp(`You are .*\\(${active}\\)\\.`));
    await page.waitForFunction(() => document.querySelectorAll("#verb option").length > 0);
    const orders = await page.locator("#verb option").count();
    assert.ok(orders >= 30, `the order list is filled (${orders} orders)`);
    assert.equal(await page.locator("#order-reference tbody tr").count(), orders, "the order reference lists the same orders");

    // An order with arguments is accepted, and End turn with the arguments box still filled is accepted too (#2151).
    await page.locator("#verb").selectOption("set-tax");
    assert.match(await page.locator("#verb-help").textContent(), /Arguments: rate/);
    await page.locator("#arguments").fill('{"rate": 20}');
    await page.locator("#send-order").click();
    await page.locator("#console-feed li").filter({ hasText: "set-tax accepted" }).first().waitFor({ timeout: 30000 });
    const afterTax = await page.locator("#outcome").textContent();
    assert.match(afterTax, /^Accepted: /);
    await page.locator("#end-turn").click();
    await page.waitForFunction(previous => document.querySelector("#outcome").textContent !== previous, afterTax);
    assert.match(await page.locator("#outcome").textContent(), /^Accepted: /, "End turn is accepted with the arguments box filled");
    // An accepted `end` reaches the feed as the seat's "turn ended" (src/IC2.Host/Orchestration/TurnViews.cs).
    await page.locator("#console-feed li").filter({ hasText: `${active}: turn ended` }).first().waitFor({ timeout: 30000 });
    assert.ok(await banner.isHidden(), "no error banner after the orders");

    // A wrong token shows the banner, and the right one clears it (#2149).
    await page.locator("#nav-setup").click();
    await setToken("wrong-token");
    await banner.waitFor({ state: "visible", timeout: 15000 }).catch(() => {
        throw new assert.AssertionError({ message: "a wrong admin token shows the error banner" });
    });
    assert.match(await banner.textContent(), /401/, "a wrong token is refused");
    await setToken(adminToken);
    await page.waitForFunction(() => document.querySelector("#error").hidden, null, { timeout: 15000 }).catch(() => {
        throw new assert.AssertionError({ message: "the banner clears when the token changes (#2149)" });
    });
    assert.ok(await page.locator("#scenario option").count() > 0, "the scenario list is still filled");

    assert.deepEqual(pageErrors, [], "no uncaught page errors");
    console.log(`The diagnostic page loaded its scenarios after the token, created ${campaignId} with three seat tokens, ` +
        `listed its twelve seats, connected the ${active} console, accepted set-tax with arguments and End turn, ` +
        "and cleared its error banner.");
} finally {
    await browser.close();
    host.kill();
    await hostExited;
    rmSync(scratch, { recursive: true, force: true });
}
