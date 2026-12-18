(() => {
    const bitmaps = new Map();
    const recolored = new Map();

    function sourceImage(key) {
        if (!bitmaps.has(key)) {
            const image = new Image();
            image.src = `battle/${key.substring("battle.".length).replaceAll(".", "_")}.bmp`;
            bitmaps.set(key, image.decode().then(() => image));
        }
        return bitmaps.get(key);
    }

    async function draw(key, replacements) {
        const image = await sourceImage(key);
        const colors = new Map(Object.entries(replacements).map(([before, after]) => [Number(before), after]));
        if (colors.size === 0)
            return image.src;

        const canvas = document.createElement("canvas");
        canvas.width = image.naturalWidth;
        canvas.height = image.naturalHeight;
        const context = canvas.getContext("2d", { willReadFrequently: true });
        context.drawImage(image, 0, 0);
        const pixels = context.getImageData(0, 0, canvas.width, canvas.height);
        const data = pixels.data;
        for (let index = 0; index < data.length; index += 4) {
            const color = colors.get((data[index] << 16) | (data[index + 1] << 8) | data[index + 2]);
            if (color === undefined)
                continue;
            data[index] = color >>> 16;
            data[index + 1] = (color >>> 8) & 255;
            data[index + 2] = color & 255;
        }
        context.putImageData(pixels, 0, 0);
        return canvas.toDataURL();
    }

    window.ic2BattleArt = {
        async prepare(keys, palettes) {
            const entries = await Promise.all(palettes.flatMap((palette, side) => keys.map(async key => {
                const cacheKey = `${key}:${JSON.stringify(palette)}`;
                if (!recolored.has(cacheKey))
                    recolored.set(cacheKey, draw(key, palette));
                try {
                    return [`${side}:${key}`, await recolored.get(cacheKey)];
                } catch {
                    return null;
                }
            })));
            return Object.fromEntries(entries.filter(Boolean));
        }
    };
})();
