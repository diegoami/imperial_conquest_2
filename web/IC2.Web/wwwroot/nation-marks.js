(() => {
    const colours = Object.freeze([
        "#dc654f", "#181878", "#f8f8d8", "#a848f8", "#c8a8f8", "#783818", "#f8b818", "#485888",
        "#a878b8", "#2818c8", "#d8c8b8", "#e8f868", "#c898a8", "#b84848", "#a888f8", "#d89828"
    ]);
    const reserved = new Map([["rome", 0], ["carthage", 3], ["syracuse", 7]]);
    const darkSwatches = new Set([1, 5, 7, 9, 13]);

    function forNations(nations) {
        const reservedIndices = new Set(nations.map(nation => reserved.get(nation.id)).filter(Number.isInteger));
        const available = colours.map((_, index) => index).filter(index => !reservedIndices.has(index));
        const used = new Set();
        return new Map(nations.map(nation => {
            const words = nation.name.normalize("NFKD").toUpperCase().match(/[A-Z]+/g) ?? [];
            const initial = words.map(word => word[0]).join("").slice(0, 3);
            const name = words.join("") || nation.id.toUpperCase();
            const candidates = [initial.length > 1 ? initial : name.slice(0, 2)];
            for (const letter of name.slice(2))
                candidates.push(name[0] + letter);
            const mark = candidates.find(candidate => candidate && !used.has(candidate)) ?? name.slice(0, 3);
            used.add(mark);
            const slot = reserved.get(nation.id) ?? available.shift();
            const colour = colours[slot] ?? nation.colorHex;
            return [nation.id, { ...nation, mark, colour, ink: darkSwatches.has(slot) ? "#fff" : "#000" }];
        }));
    }

    globalThis.ic2NationMarks = Object.freeze({ colours, forNations });
})();
