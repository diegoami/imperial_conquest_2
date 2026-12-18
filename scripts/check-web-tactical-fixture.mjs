import { readCamera } from "./check-web-map.mjs";

export function threatenedRome(openingSave) {
    const fixture = JSON.parse(openingSave);
    const state = fixture.save.state;
    const roman = state.armies.find(army => army.id === "army-rome");
    const etruscan = state.armies.find(army => army.id === "army-etruria");
    // The Etruscans can beat the army at the front while Rome still has a stronger reserve.
    state.armies.push({ ...roman, id: "rome-reserve", morale: 100,
        units: [{ ...roman.units[0], troops: 350000 }] });
    Object.assign(roman, { x: 101, y: 105, units: [{ ...roman.units[0], troops: 1000 }] });
    Object.assign(etruscan, { x: 102, y: 105, morale: 100 });
    state.randomSeed = 42;
    const rome = state.relations.nationIds.indexOf("rome");
    const etruria = state.relations.nationIds.indexOf("etruria");
    state.relations.matrix[rome][etruria] = state.relations.matrix[etruria][rome] = 3;
    return fixture;
}

export async function selectTacticalTarget(page) {
    await page.getByRole("button", { name: "Show army-rome", exact: true }).click();
    const box = await page.locator(".map-viewport").boundingBox();
    const camera = await readCamera(page);
    await page.mouse.click(box.x + box.width / 2 + (102.5 - camera.x) * camera.scale,
        box.y + box.height / 2 + (105.5 - camera.y) * camera.scale);
}
