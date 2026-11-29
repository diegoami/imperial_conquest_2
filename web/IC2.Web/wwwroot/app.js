const saveKey = "ic2.web.proof.italy-500bc";
const land = [
    [44, 80, 98], [52, 94, 113], [183, 169, 114], [110, 125, 81],
    [131, 126, 113], [208, 189, 137], [96, 141, 139], [96, 141, 139],
    [96, 141, 139], [96, 141, 139], [96, 141, 139], [96, 141, 139]
];
const views = new WeakMap();

function sizeMap(canvas, view) {
    const { viewport, scale } = view;
    const fit = Math.min(viewport.clientWidth, viewport.clientHeight * canvas.width / canvas.height);
    canvas.style.width = `${fit * scale}px`;
}

function initialiseMap(canvas, viewport, terrain) {
    const width = Number(canvas.dataset.mapWidth);
    const height = Number(canvas.dataset.mapHeight);
    const texture = document.createElement("canvas");
    Object.assign(texture, { width, height });
    const context = texture.getContext("2d");
    const image = context.createImageData(width, height);
    for (let i = 0; i < terrain.length; i++) {
        const [red, green, blue] = land[terrain[i]] ?? [0, 0, 0];
        image.data.set([red, green, blue, 255], 4 * i);
    }
    context.putImageData(image, 0, 0);

    const view = { viewport, scale: 1, width, height, texture };
    views.set(canvas, view);
    sizeMap(canvas, view);
    const observer = new ResizeObserver(() => sizeMap(canvas, view));
    observer.observe(viewport);

    // Leave touch scrolling to the viewport. Only a mouse drag suppresses the destination click.
    let drag;
    let suppressClick = false;
    canvas.addEventListener("pointerdown", event => {
        suppressClick = false;
        if (event.pointerType !== "mouse" || event.button !== 0 || view.scale === 1)
            return;
        drag = { id: event.pointerId, x: event.clientX, y: event.clientY,
            left: viewport.scrollLeft, top: viewport.scrollTop };
        canvas.setPointerCapture(event.pointerId);
    });
    canvas.addEventListener("pointermove", event => {
        if (drag?.id !== event.pointerId)
            return;
        const dx = event.clientX - drag.x;
        const dy = event.clientY - drag.y;
        if (!suppressClick && Math.hypot(dx, dy) < 4)
            return;
        suppressClick = true;
        canvas.classList.add("panning");
        viewport.scrollTo(drag.left - dx, drag.top - dy);
    });
    canvas.addEventListener("lostpointercapture", () => {
        drag = undefined;
        canvas.classList.remove("panning");
    });
    canvas.addEventListener("click", event => {
        if (suppressClick) {
            event.stopImmediatePropagation();
            suppressClick = false;
        }
    }, true);
    return view;
}

window.ic2 = {
    hasSave: () => localStorage.getItem(saveKey) !== null,
    readSave: () => localStorage.getItem(saveKey),
    writeSave: save => localStorage.setItem(saveKey, save),
    pick(canvas, x, y) {
        const { width, height } = views.get(canvas);
        const box = canvas.getBoundingClientRect();
        return [
            Math.max(0, Math.min(width - 1, Math.floor((x - box.left) * width / box.width))),
            Math.max(0, Math.min(height - 1, Math.floor((y - box.top) * height / box.height)))
        ];
    },
    zoom(canvas, scale, x, y) {
        const view = views.get(canvas);
        const { viewport, width, height } = view;
        view.scale = scale;
        sizeMap(canvas, view);
        viewport.scrollTo(
            (x + .5) * canvas.offsetWidth / width - viewport.clientWidth / 2,
            (y + .5) * canvas.offsetHeight / height - viewport.clientHeight / 2
        );
    },
    draw(canvas, viewport, terrain, cities, armies, x, y) {
        const view = views.get(canvas) ?? initialiseMap(canvas, viewport, terrain);
        const context = canvas.getContext("2d");
        const tile = canvas.width / view.width;
        context.imageSmoothingEnabled = false;
        context.drawImage(view.texture, 0, 0, canvas.width, canvas.height);
        for (const city of cities) {
            context.fillStyle = city.human ? "#fff3bf" : "#28251e";
            context.fillRect(city.x * tile + 1, city.y * tile + 1, tile - 2, tile - 2);
        }
        for (const army of armies) {
            context.fillStyle = army.human ? "#f9e28a" : "#a6372b";
            const cx = (army.x + .5) * tile;
            const cy = (army.y + .5) * tile;
            context.beginPath();
            context.moveTo(cx, cy - tile);
            context.lineTo(cx + tile, cy);
            context.lineTo(cx, cy + tile);
            context.lineTo(cx - tile, cy);
            context.closePath();
            context.fill();
            context.strokeStyle = "#262925";
            context.stroke();
        }
        context.strokeStyle = "#fff";
        context.strokeRect(x * tile + .5, y * tile + .5, tile - 1, tile - 1);
    }
};

// Global shortcuts advertised in the status bar (brief section 3). Ignored while typing in a field.
document.addEventListener("keydown", event => {
    if (event.ctrlKey || event.metaKey || event.altKey || /^(INPUT|SELECT|TEXTAREA)$/.test(event.target.tagName))
        return;
    const key = event.key.toLowerCase();
    const button = key === "e" ? document.querySelector("button.primary")
        : key === "f" ? [...document.querySelectorAll(".map-controls button")].find(b => b.textContent === "Fit map")
        : null;
    if (button && !button.disabled) {
        event.preventDefault();
        button.click();
    }
});
