import assert from "node:assert/strict";
import { execFileSync } from "node:child_process";
import { performance } from "node:perf_hooks";
import { mkdirSync } from "node:fs";
import { createRequire } from "node:module";
import { resolve } from "node:path";

const [modules, baselineApk, testApk, evidence] = process.argv.slice(2);
if (!modules || !baselineApk || !testApk || !evidence)
    throw new Error("Usage: node android/check-emulator.mjs <modules> <baseline-apk> <test-apk> <evidence>");
const { chromium } = createRequire(resolve(modules, "package.json"))("playwright");
mkdirSync(evidence, { recursive: true });

const app = "io.github.diegoami.openimperialconquest";
const adb = (...args) => execFileSync("adb", args, { encoding: "utf8", timeout: 90000 }).trim();
async function connect() {
    const pid = adb("shell", "pidof", app);
    const port = adb("forward", "tcp:0", "localabstract:webview_devtools_remote_" + pid);
    for (let a = 0; a < 60; a++) {
        try {
            const browser = await chromium.connectOverCDP("http://127.0.0.1:" + port, { timeout: 5000 });
            const page = browser.contexts()[0].pages()[0];
            if (page) return { browser, page };
            await browser.close();
        } catch { }
        await new Promise(resolve => setTimeout(resolve, 1000));
    }
    throw new Error("WebView DevTools did not start");
}
adb("shell", "cmd", "connectivity", "airplane-mode", "enable");
adb("shell", "svc", "wifi", "disable");
assert.equal(adb("shell", "settings", "get", "global", "airplane_mode_on"), "1");
console.log(adb("install", "-r", baselineApk));
assert.equal(adb("shell", "pm", "clear", app), "Success");
console.log(adb("shell", "dumpsys", "webviewupdate"));
const start = performance.now();
console.log(adb("shell", "am", "start", "-W", "-n", app + "/.GameActivity"));
let { browser, page } = await connect();
await page.getByRole("button", { name: "Begin", exact: true }).waitFor({ timeout: 180000 });
console.log("Cold launch to chooser ms", Math.round(performance.now() - start), await page.evaluate(() => [innerWidth, innerHeight, navigator.userAgent]));
assert.equal(await page.locator(".campaign-card").count(), 20);
const wasmAndTypes = await page.evaluate(async () => {
    const entry = performance.getEntriesByType("resource").find(r => /dotnet\.native\..*\.wasm/.test(r.name));
    const result = await fetch(entry.name);
    const types = Object.fromEntries(await Promise.all(
        ["app.css", "app.js", "data/campaign-catalog.json", "battle/ground.bmp", "sfx/battle.wav", "fonts/Cinzel.ttf"]
            .map(async path => [path, (await fetch(path)).headers.get("Content-Type")])
    ));
    const wasm = await WebAssembly.compileStreaming(result.clone());
    return { wasm: wasm instanceof WebAssembly.Module, type: result.headers.get("Content-Type"), types, secure: isSecureContext };
});
assert(wasmAndTypes.secure && wasmAndTypes.wasm);
assert.match(wasmAndTypes.type, /^application\/wasm/);
assert.match(wasmAndTypes.types["app.css"], /^text\/css/);
assert.match(wasmAndTypes.types["data/campaign-catalog.json"], /^application\/json/);
console.log("Local assets", wasmAndTypes);
await page.locator('[data-campaign-thumbnail="italy-500bc"]').locator("..").click();
const opening = performance.now();
await page.getByRole("button", { name: "Begin", exact: true }).click();
await page.getByRole("heading", { name: "Realm", exact: true }).waitFor();
await page.waitForFunction(async () => !!await ic2.saves.read("italy-500bc", 0));
await page.screenshot({ path: resolve(evidence, "phone-campaign.png") });
const saved = await page.evaluate(async () => (await ic2.saves.read("italy-500bc", 0)).text);
console.log("Italy and autosave ms", Math.round(performance.now() - opening), "save bytes", saved.length);
adb("shell", "am", "force-stop", app);
await browser.close();
adb("shell", "am", "start", "-W", "-n", app + "/.GameActivity");
({ browser, page } = await connect());
await page.getByRole("button", { name: /^Continue ·/ }).click({ timeout: 180000 });
await page.getByText("Saved campaign reloaded.", { exact: true }).waitFor();
assert.equal(await page.evaluate(async () => (await ic2.saves.read("italy-500bc", 0)).text), saved);
console.log("Process-death reload passed.");
await browser.close();
console.log(adb("install", "-r", testApk));
adb("shell", "am", "start", "-W", "-n", app + "/.GameActivity");
({ browser, page } = await connect());
await page.getByRole("button", { name: /^Continue ·/ }).click({ timeout: 180000 });
await page.getByText("Saved campaign reloaded.", { exact: true }).waitFor();
assert.equal(await page.evaluate(async () => (await ic2.saves.read("italy-500bc", 0)).text), saved);
console.log("In-place APK upgrade preserved the exact campaign save.");
await browser.close();
