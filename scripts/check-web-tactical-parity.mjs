import assert from "node:assert/strict";
import { execFileSync } from "node:child_process";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { resolve } from "node:path";
import { selectTacticalTarget, threatenedRome } from "./check-web-tactical-fixture.mjs";

const normalized = text => text.replaceAll("\r\n", "\n");

export function tacticalNativeProof(cli, output) {
    const executable = resolve(cli);
    return (name, initial, orders, browserSave, mode = "tactical") => {
        const directory = resolve(output, name);
        mkdirSync(directory, { recursive: true });
        const initialPath = resolve(directory, "opening.json");
        const commands = resolve(directory, "orders.txt");
        const finalPath = resolve(directory, "native-save.json");
        writeFileSync(initialPath, initial);
        writeFileSync(commands, [...orders, `save ${finalPath}`, ""].join("\n"));
        const transcript = normalized(execFileSync("dotnet", [executable, "--load", initialPath, "--human-battles", mode, "--script", commands],
            { encoding: "utf8", timeout: 30000, windowsHide: true }));
        writeFileSync(resolve(directory, "native-transcript.txt"), transcript);
        writeFileSync(resolve(directory, "reference-save.json"), browserSave);
        assert.ok(transcript.includes(`Saved to '${finalPath}'.`), `${name} CLI did not write the final save. See ${directory}.`);
        assert.ok(normalized(readFileSync(finalPath, "utf8")) === normalized(browserSave),
            `${name} native save parity failed. See ${directory}.`);
        return transcript;
    };
}

export function checkToyTacticalReference(native) {
    const root = resolve("rendered/web-tactical-proof/first/combat");
    const orders = normalized(readFileSync("tests/fixtures/cli/tactical-battle.txt", "utf8")).split("\n");
    native("t298-toy-combat", readFileSync(resolve(root, "opening.json"), "utf8"),
        orders.slice(0, orders.indexOf("news")), readFileSync(resolve(root, "finished.json"), "utf8"));
}

export async function checkBrowserTacticalCombat(browser, url, openingSave, native) {
    const page = await browser.newPage({ viewport: { width: 1440, height: 900 }, reducedMotion: "reduce" });
    const fixture = threatenedRome(openingSave);
    const [rome, etruria] = ["army-rome", "army-etruria"].map(id => fixture.save.state.armies.find(army => army.id === id));
    rome.units = [{ ...rome.units[0], unitTypeId: "light_cavalry", troops: 6000, quality: 7 }];
    etruria.units = [{ ...etruria.units[0], unitTypeId: "light_infantry", troops: 6000 }];
    const opening = JSON.stringify(fixture);
    const orders = [];

    try {
        const button = name => page.getByRole("button", { name, exact: true });
        const battle = page.getByRole("dialog", { name: "Tactical battle" });
        const board = battle.getByRole("grid", { name: "Battlefield" });
        const friendly = board.locator(".tactical-cell.friendly");
        const enemy = board.locator(".tactical-cell.enemy");
        const cell = (x, y) => board.getByRole("button", { name: new RegExp(`^Column ${x + 1}, row ${y + 1},`) });
        const position = async unit => {
            const label = await unit.getAttribute("aria-label");
            const [, x, y] = label.match(/^Column (\d+), row (\d+),/);
            return [Number(x) - 1, Number(y) - 1];
        };
        const command = async (control, text, message) => {
            await control.click();
            if (message)
                await battle.getByText(message).waitFor();
            orders.push(text);
        };
        const end = async () => {
            const phase = battle.locator(".tactical-header [role='status']").first();
            const before = await phase.textContent();
            await command(battle.getByRole("button", { name: "End half-round", exact: true }), "battle end");
            await page.waitForFunction(previous => document.querySelector(".tactical-result") !== null ||
                document.querySelector(".tactical-header [role='status']")?.textContent !== previous, before);
        };

        await page.goto(url);
        // The campaign list opens on the desktop's own Classical Faithful world (#2174); this check plays Italy.
        await page.locator(".campaign-card").filter({ has: page.getByText("Italy, 500 BC", { exact: true }) }).click();
        await button("Begin").click();
        await button("Menu").click();
        await page.getByLabel("Import save file").setInputFiles({
            name: "tactical-combat.json", mimeType: "application/json", buffer: Buffer.from(opening)
        });
        await page.getByText("Saved game imported.", { exact: true }).waitFor();
        await selectTacticalTarget(page);
        await command(button("Attack Etruscans"), "attack-army army-rome army-etruria");
        await friendly.waitFor();
        const start = await position(friendly);
        const [column] = await position(enemy);
        await friendly.click();
        await cell(column, 2).click();
        await battle.getByText(/placed at/).waitFor();
        await battle.getByRole("button", { name: "Undo", exact: true }).click();
        await battle.getByText(/last tactical action was undone/).waitFor();
        assert.deepEqual(await position(friendly), start);
        await friendly.click();
        await command(cell(column, 2), `battle place 0 ${column} 2`, /placed at/);
        // The native CLI replays effective orders. The browser's placement and rewind above cancel each other.
        await end();

        let engaged = false;
        for (let round = 0; round < 6 && !engaged; round++) {
            await friendly.click();
            const [x, y] = await position(friendly);
            const [ex, ey] = await position(enemy);
            const moves = Number((await battle.getByText(/^Moves: \d+$/).textContent()).split(":")[1]);
            const gap = Math.max(Math.abs(ex - x), Math.abs(ey - y));
            const approach = Math.min(gap - 1, moves - 2);
            if (approach > 0) {
                const advance = (start, end) => start + Math.sign(end - start) * Math.min(Math.abs(end - start), approach);
                const [dx, dy] = [advance(x, ex), advance(y, ey)];
                await command(cell(dx, dy), `battle move 0 ${dx} ${dy}`, /moved to/);
            }
            const [afterX, afterY] = await position(friendly);
            const movesLeft = Number((await battle.getByText(/^Moves: \d+$/).textContent()).split(":")[1]);
            engaged = Math.max(Math.abs(ex - afterX), Math.abs(ey - afterY)) === 1 && movesLeft >= 2;
            if (!engaged)
                await end();
        }
        assert.ok(engaged, "the native and browser fixture reaches a legal shot and melee target");
        await command(enemy, "battle attack 0 20", /will attack/);
        const clear = battle.getByRole("button", { name: "Clear target", exact: true });
        await command(clear, "battle clear 0");
        await page.waitForFunction(() => !document.querySelector(".tactical-cell.enemy.target"));
        await battle.getByRole("button", { name: "Shoot", exact: true }).click();
        await command(enemy, "battle shoot 0 20", /shoots unit 20/);
        await command(enemy, "battle attack 0 20", /will attack/);
        await end();
        await command(battle.getByRole("button", { name: "Computer general", exact: true }), "battle general on");
        await battle.getByRole("heading", { name: "Battle ended", exact: true }).waitFor();
        await battle.getByRole("button", { name: /^Exchange log/ }).click();
        assert.ok(await battle.getByRole("listitem").filter({ hasText: /shoots at/ }).first().isVisible());
        assert.ok(await battle.getByRole("listitem").filter({ hasText: /Attacker losses/ }).first().isVisible());
        const totals = await battle.locator(".tactical-result-table tfoot td").allTextContents();
        const troops = totals.map(text => Number(text.replace(/[^0-9]/g, "")));
        const captureText = await battle.getByText(/^Captured .* tons of supplies\.$/).textContent();
        const [, money, supplies] = captureText.match(/Captured ([\d.,\s]+) talents and ([\d.,\s]+) tons/);
        await battle.getByRole("button", { name: "Continue", exact: true }).click();
        await battle.waitFor({ state: "hidden" });
        const peace = button("Decline peace");
        if (await peace.isVisible())
            await command(peace, "peace-no");
        await button("Save").click();
        await page.getByText("Saved in this browser.", { exact: true }).waitFor();
        const saved = await page.evaluate(() => window.ic2.saves.read("italy-500bc", 1).text);
        const transcript = native("browser-combat", opening, orders, saved);
        const nativeTroops = [...transcript.matchAll(/^(?:Winner|Loser): (\d+) troops at the start, (\d+) at the end\.$/gm)]
            .flatMap(([, start, finish]) => [Number(start), Number(finish), Number(start) - Number(finish)]);
        assert.deepEqual(troops, nativeTroops);
        assert.equal(Number(money.replace(/[^0-9]/g, "")), Number(transcript.match(/captured (\d+) talents/)?.[1] ?? 0));
        assert.equal(Number(supplies.replace(/[^0-9]/g, "")), Number(transcript.match(/captured (\d+) tons of supplies/)?.[1] ?? 0));
    } finally {
        await page.close();
    }
    console.log("Browser placement, Undo, movement, target/clear, shot, melee and Computer general match the CLI save and result.");
}
