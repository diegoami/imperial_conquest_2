(() => {
    // The desktop draws every marker in the world's own colours (godot/Assets/MarkerTint.cs): the field in
    // nation.colorHex and the figure in nation.glyphColorHex, or white on a dark field and black on a light
    // one when the world gives no foreground. #2170: the browser takes the same pair, so a nation looks the
    // same in both. The initials still carry the identity when two nations share a colour.
    const unknownColour = [153, 153, 153];

    // MarkerTint.TryParseHtml: #RGB, #RGBA, #RRGGBB or #RRGGBBAA, the # optional, the digits case-insensitive.
    function parse(html) {
        if (typeof html !== "string")
            return null;
        const text = html.trim().replace(/^#/, "");
        const digits = text.length === 3 || text.length === 4 ? 1 : text.length === 6 || text.length === 8 ? 2 : 0;
        if (digits === 0 || !/^[0-9a-f]+$/i.test(text))
            return null;
        return [0, 1, 2].map(channel => {
            const value = parseInt(text.slice(channel * digits, channel * digits + digits), 16);
            return digits === 1 ? value * 17 : value;
        });
    }
    const hex = rgb => "#" + rgb.map(channel => channel.toString(16).padStart(2, "0")).join("");
    // MarkerTint.FallbackForeground: 0.2126 R + 0.7152 G + 0.0722 B on the 0..1 channels, threshold 0.5.
    const luminance = rgb => (0.2126 * rgb[0] + 0.7152 * rgb[1] + 0.0722 * rgb[2]) / 255;
    const fallbackInk = background => luminance(background) >= .5 ? "#000000" : "#ffffff";
    // The initials on a chip and on a marker's name pill are text, so they take whichever of black or white
    // reads better on the field (WCAG 2.x contrast); one of the two always reaches 4.5:1, which a world's own
    // glyph colour need not (white on Senones' orange is 3.8:1). The figure keeps the world's glyph colour.
    const linear = channel => {
        const value = channel / 255;
        return value <= .04045 ? value / 12.92 : ((value + .055) / 1.055) ** 2.4;
    };
    const relativeLuminance = rgb => .2126 * linear(rgb[0]) + .7152 * linear(rgb[1]) + .0722 * linear(rgb[2]);
    const contrast = (first, second) => {
        const [high, low] = [relativeLuminance(first), relativeLuminance(second)].sort((a, b) => b - a);
        return (high + .05) / (low + .05);
    };
    const textInkFor = background => contrast(background, [0, 0, 0]) >= contrast(background, [255, 255, 255]) ? "#000000" : "#ffffff";
    // GameMapView.UnknownNationColor (0.6, 0.6, 0.6) with its luminance-chosen glyph.
    const unknown = Object.freeze({
        colour: hex(unknownColour), ink: fallbackInk(unknownColour), textInk: textInkFor(unknownColour), mark: "—"
    });

    function forNations(nations) {
        const used = new Set();
        return new Map(nations.map(nation => {
            const words = nation.name.normalize("NFKD").toUpperCase().match(/[A-Z]+/g) ?? [];
            const initial = words.map(word => word[0]).join("").slice(0, 3);
            const name = words.join("") || nation.id.toUpperCase();
            // The initials first, then every two- and three-letter combination of the name, then its single
            // letters, so that a world whose nations share a field colour (#2170) still gives each of them its
            // own mark: Qi and Qin used to share QI.
            const candidates = [initial.length > 1 ? initial : name.slice(0, 2)];
            for (let i = 0; i < name.length; i++) {
                for (let j = i + 1; j < name.length; j++) {
                    candidates.push(name[i] + name[j]);
                    for (let k = j + 1; k < name.length; k++)
                        candidates.push(name[i] + name[j] + name[k]);
                }
            }
            candidates.push(...name);
            const mark = candidates.find(candidate => candidate && !used.has(candidate)) ?? name.slice(0, 3);
            used.add(mark);
            const background = parse(nation.colorHex) ?? unknownColour;
            const ink = parse(nation.glyphColorHex);
            return [nation.id, {
                ...nation, mark, colour: hex(background), ink: ink ? hex(ink) : fallbackInk(background),
                textInk: textInkFor(background)
            }];
        }));
    }

    globalThis.ic2NationMarks = Object.freeze({ forNations, parse, luminance, contrast, unknown });
})();
