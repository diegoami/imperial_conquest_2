(() => {
    const views = new WeakMap();
    const liveViews = new Set();
    const frame = 16;
    const levels = ["Whole", "Region", "Local", "Tile"];
    // The desktop's world-preview terrain colours (godot/UI/WorldPreview.cs), issue #2040.
    const palette = {
        sea: "#1f3d6e", shallows: "#2b5390", land: "#70995c",
        desert: "#c2ad73", forest: "#386940", relief: "#7d7882",
        river: "#5482b5", paper: "#f3ead3"
    };
    // Chrome colours come from the app.css tokens so a scheme repaint reaches the map (#2041).
    // Terrain-adjacent colours (ink, glyphs, paper, selected label, pin) are constant across schemes; the
    // letterbox and the order overlays follow the scheme.
    const chromeTokens = {
        accent: ["--accent", "#d9a55b"], ink: ["--map-ink", "#14110d"],
        inkSoft: ["--map-ink-soft", "#14110d6b"], grid: ["--map-grid", "#14110d87"],
        paper: ["--map-paper", "#f3ead3"], selected: ["--map-selected", "#d9a55b"], pin: ["--map-pin", "#2c251b"],
        letterbox: ["--sea", "#14110d"],
        roughSea: ["--rough-sea", "#1a335e90"], forestGlyph: ["--forest-glyph", "#1d3a22c0"],
        mountainGlyph: ["--mountain-glyph", "#3f3b44c0"], reach: ["--reach-fill", "#d9a55b33"],
        halo: ["--accent-halo", "#d9a55b66"], viewport: ["--minimap-viewport", "#d9a55b20"],
        invalid: ["--invalid-fill", "#e5675a66"], destination: ["--destination-edge", "#ede6cbac"]
    };
    let chrome = Object.fromEntries(Object.entries(chromeTokens).map(([name, [, fallback]]) => [name, fallback]));
    function readChrome() {
        const style = getComputedStyle(document.documentElement);
        chrome = Object.fromEntries(Object.entries(chromeTokens).map(([name, [token, fallback]]) =>
            [name, style.getPropertyValue(token).trim() || fallback]));
    }
    const clamp = (value, low, high) => Math.max(low, Math.min(high, value));
    const tileCentre = tile => ({ x: tile.x + .5, y: tile.y + .5 });
    const intersects = (a, b) =>
        a.x < b.x + b.w && b.x < a.x + a.w && a.y < b.y + b.h && b.y < a.y + a.h;

    function texture(width, height, paint) {
        const canvas = document.createElement("canvas");
        Object.assign(canvas, { width, height });
        paint(canvas.getContext("2d"));
        return canvas;
    }

    function adjacent(index, width, size) {
        return [
            index % width ? index - 1 : -1,
            index % width < width - 1 ? index + 1 : -1,
            index >= width ? index - width : -1,
            index < size - width ? index + width : -1
        ];
    }

    function terrainTextures(view) {
        const { width, height, terrain, tiles, water } = view;
        return [0, 1, 2].map(detail => texture(width, height, ctx => {
            for (let index = 0; index < terrain.length; index++) {
                const tile = tiles.get(terrain[index]);
                const shore = water[index] &&
                    adjacent(index, width, terrain.length).some(next => next >= 0 && !water[next]);
                let colour = water[index] ? (shore ? palette.shallows : palette.sea) : palette.land;
                if (detail >= 1)
                    colour = palette[tile.id === "mountains" ? "relief" : tile.id] ?? colour;
                if (detail >= 2 && tile.id.startsWith("river"))
                    colour = palette.river;
                ctx.fillStyle = colour;
                ctx.fillRect(index % width, Math.floor(index / width), 1, 1);
            }
        }));
    }

    // The world records city control, with no per-tile borders. Propagate influence over
    // connected land from live cities. Water and land with no reachable city stay unassigned.
    // Ownership is data for the tile details and the minimap; the map itself is not tinted (#2040).
    function territory(view, cities) {
        const { width, water, nations } = view;
        const owners = Array(water.length);
        const queue = [];
        for (const city of cities) {
            const index = city.y * width + city.x;
            if (water[index] || !nations.has(city.owner) || owners[index])
                continue;
            owners[index] = city.owner;
            queue.push(index);
        }
        for (let head = 0; head < queue.length; head++) {
            const index = queue[head];
            for (const next of adjacent(index, width, water.length)) {
                if (next >= 0 && !water[next] && !owners[next]) {
                    owners[next] = owners[index];
                    queue.push(next);
                }
            }
        }
        return { owners };
    }

    function configureCanvas(canvas) {
        const w = canvas.clientWidth;
        const h = canvas.clientHeight;
        const dpr = window.devicePixelRatio || 1;
        const pixelWidth = Math.round(w * dpr);
        const pixelHeight = Math.round(h * dpr);
        if (canvas.width !== pixelWidth || canvas.height !== pixelHeight) {
            canvas.width = pixelWidth;
            canvas.height = pixelHeight;
        }
        const ctx = canvas.getContext("2d");
        ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
        ctx.imageSmoothingEnabled = false;
        return { ctx, w, h };
    }

    function stops(view) {
        const { canvas, width, height } = view;
        const fit = Math.min(Math.max(1, canvas.clientWidth - frame * 2) / width,
            Math.max(1, canvas.clientHeight - frame * 2) / height);
        const region = Math.max(11, fit * 1.25);
        const local = Math.max(32, region * 1.25);
        return [fit, region, local, Math.max(52, local * 1.25)];
    }

    function cameraAt(view, x, y, scale) {
        const limit = (centre, world, screen) => {
            const inset = screen / (2 * scale) - frame / scale;
            return inset >= world / 2 ? world / 2 : clamp(centre, inset, world - inset);
        };
        return { x: limit(x, view.width, view.canvas.clientWidth),
            y: limit(y, view.height, view.canvas.clientHeight), scale };
    }

    function setCamera(view, camera, remember = true) {
        view.motion = null;
        const next = cameraAt(view, camera.x, camera.y, camera.scale);
        const previous = view.camera;
        if (previous.x === next.x && previous.y === next.y && previous.scale === next.scale)
            return false;
        if (remember)
            rememberCamera(view);
        view.camera = next;
        requestDraw(view);
        return true;
    }

    function rememberCamera(view) {
        view.history.push(view.camera);
        if (view.history.length > 100)
            view.history.shift();
    }

    function jump(view, tile, ease = false) {
        if (!tile)
            return;
        const start = view.camera;
        const centre = tileCentre(tile);
        const end = cameraAt(view, centre.x, centre.y, start.scale);
        if (!ease || matchMedia("(prefers-reduced-motion: reduce)").matches) {
            setCamera(view, end);
            return;
        }
        if (start.x === end.x && start.y === end.y)
            return;
        rememberCamera(view);
        const beginning = performance.now();
        const move = now => {
            if (view.motion !== move)
                return;
            const progress = Math.min(1, (now - beginning) / 240);
            const ratio = 1 - (1 - progress) ** 3;
            view.camera = progress === 1 ? end : {
                x: start.x + (end.x - start.x) * ratio,
                y: start.y + (end.y - start.y) * ratio,
                scale: start.scale
            };
            requestDraw(view);
            if (progress < 1)
                requestAnimationFrame(move);
            else
                view.motion = null;
        };
        view.motion = move;
        requestAnimationFrame(move);
    }

    function geometry(view) {
        const { x, y, scale } = view.camera;
        const w = view.canvas.clientWidth;
        const h = view.canvas.clientHeight;
        return { w, h, scale, left: w / 2 - x * scale, top: h / 2 - y * scale };
    }

    function worldPoint(view, clientX, clientY) {
        const box = view.canvas.getBoundingClientRect();
        const { left, top, scale } = geometry(view);
        return { x: (clientX - box.left - left) / scale, y: (clientY - box.top - top) / scale };
    }

    function pick(view, clientX, clientY) {
        const { x, y } = worldPoint(view, clientX, clientY);
        if (x >= 0 && x < view.width && y >= 0 && y < view.height)
            return [Math.floor(x), Math.floor(y)];
        return null;
    }

    function zoom(view, scale, anchor = view.camera) {
        const current = view.camera;
        const ratio = current.scale / scale;
        setCamera(view, {
            x: anchor.x + (current.x - anchor.x) * ratio,
            y: anchor.y + (current.y - anchor.y) * ratio, scale
        });
    }

    function selectedPiece(view) {
        return view.state.selectedKind === "city"
            ? view.state.cities.find(city => city.id === view.state.selectedId)
            : view.forces.find(force => force.selected);
    }

    function control(view, action) {
        if (!view.camera)
            return;
        const { scale } = view.camera;
        switch (action) {
            case "in":
                zoom(view, view.stops.find(stop => stop > scale + .0001) ?? view.stops[3]);
                break;
            case "out":
                zoom(view, view.stops.findLast(stop => stop < scale - .0001) ?? view.stops[0]);
                break;
            case "fit":
                setCamera(view, { x: view.width / 2, y: view.height / 2, scale: view.stops[0] });
                break;
            case "selection":
                jump(view, selectedPiece(view));
                break;
            case "capital":
                jump(view, view.state.capital);
                break;
            case "back": {
                const previous = view.history.pop();
                if (previous) {
                    setCamera(view, { ...previous, scale: clamp(previous.scale, view.stops[0], view.stops[3]) }, false);
                    requestDraw(view);
                }
                break;
            }
        }
    }

    function connectPanels(view) {
        const { root, controller: { signal } } = view;
        const panels = [...root.querySelectorAll(".demo-panel")];
        if (!panels.length) return;
        const resize = new ResizeObserver(() => {
            for (const panel of panels) {
                if (panel.style.left) place(panel, panel.offsetLeft, panel.offsetTop);
            }
            requestDraw(view);
        });
        function place(panel, x, y) {
            panel.style.inset = clamp(y, 0, root.clientHeight - panel.offsetHeight) + "px auto auto " +
                clamp(x, 0, root.clientWidth - panel.offsetWidth) + "px";
        }
        resize.observe(root);
        signal.addEventListener("abort", () => resize.disconnect());
        for (const panel of panels) {
            resize.observe(panel);
            const grip = panel.querySelector(".panel-grip");
            let drag, moved;
            const front = () => panels.forEach(p => p.classList.toggle("front", p === panel));
            panel.addEventListener("pointerdown", front, { signal });
            panel.addEventListener("focusin", front, { signal });
            grip.addEventListener("pointerdown", e => {
                if (!e.isPrimary || e.button !== 0) return;
                grip.setPointerCapture(e.pointerId);
                moved = false;
                drag = { id: e.pointerId, x: e.clientX, y: e.clientY, left: panel.offsetLeft, top: panel.offsetTop };
            }, { signal });
            grip.addEventListener("pointermove", e => {
                if (drag?.id !== e.pointerId) return;
                const dx = e.clientX - drag.x, dy = e.clientY - drag.y;
                if (!moved && Math.hypot(dx, dy) < 4) return;
                moved = true;
                place(panel, drag.left + dx, drag.top + dy);
            }, { signal });
            grip.addEventListener("lostpointercapture", () => { drag = null; }, { signal });
            grip.addEventListener("click", e => {
                if (moved && e.detail) return;
                const right = panel.offsetLeft + panel.offsetWidth / 2 > root.clientWidth / 2;
                const bottom = panel.offsetTop + panel.offsetHeight / 2 > root.clientHeight / 2;
                place(panel, bottom ? 8 : root.clientWidth - panel.offsetWidth - 8,
                    right ? root.clientHeight - panel.offsetHeight - 8 : 8);
            }, { signal });
            grip.addEventListener("keydown", e => {
                const delta = { ArrowLeft: [-16, 0], ArrowRight: [16, 0], ArrowUp: [0, -16], ArrowDown: [0, 16] }[e.key];
                if (!delta) return;
                e.preventDefault();
                place(panel, panel.offsetLeft + delta[0], panel.offsetTop + delta[1]);
            }, { signal });
        }
    }

    function connectInput(view) {
        const { canvas, root, miniButton } = view;
        Object.entries(view.cameraButtons).forEach(([action, button]) => {
            button.addEventListener("click", () => control(view, action), { signal: view.controller.signal });
        });
        miniButton.addEventListener("click", event => {
            if (!view.camera)
                return;
            if (!event.detail) {
                control(view, "fit");
                return;
            }
            const box = view.mini.getBoundingClientRect();
            const map = minimapGeometry(view, box.width, box.height);
            const x = clamp((event.clientX - box.left - map.x) / map.scale, 0, view.width);
            const y = clamp((event.clientY - box.top - map.y) / map.scale, 0, view.height);
            setCamera(view, { x, y, scale: view.camera.scale });
        });
        canvas.addEventListener("wheel", event => {
            if (!view.camera || event.ctrlKey || event.metaKey || !event.deltaY)
                return;
            event.preventDefault();
            const anchor = worldPoint(view, event.clientX, event.clientY);
            const { scale } = view.camera;
            const step = event.deltaY < 0 ? 1 : -1;
            // Mouse-wheel detents go to named stops. Small trackpad deltas interpolate.
            const target = event.deltaMode || Math.abs(event.deltaY) >= 50
                ? (step > 0 ? view.stops.find(stop => stop > scale + .0001)
                    : view.stops.findLast(stop => stop < scale - .0001)) ?? scale
                : clamp(scale * Math.exp(-event.deltaY / 160), view.stops[0], view.stops[3]);
            zoom(view, target, anchor);
        }, { passive: false });

        let drag;
        let suppressClick = false;
        let touchGesture;
        const touches = new Map();
        const touchPoint = event => ({ x: event.clientX, y: event.clientY });
        function pinchGeometry() {
            const [a, b] = touches.values();
            return { x: (a.x + b.x) / 2, y: (a.y + b.y) / 2, span: Math.hypot(a.x - b.x, a.y - b.y) };
        }
        canvas.addEventListener("pointerdown", event => {
            suppressClick = false;
            view.keyboardTile = null;
            canvas.classList.remove("keyboard-map-cursor");
            if (!view.camera || event.button !== 0)
                return;
            if (event.pointerType === "touch") {
                canvas.setPointerCapture(event.pointerId);
                touches.set(event.pointerId, touchPoint(event));
                if (touches.size === 2) {
                    const start = pinchGeometry();
                    touchGesture = { span: start.span, scale: view.camera.scale,
                        anchor: worldPoint(view, start.x, start.y), remembered: false };
                    suppressClick = true;
                    view.pointer = null;
                    updateOrderHover(view);
                }
                return;
            }
            drag = { id: event.pointerId, x: event.clientX, y: event.clientY, start: view.camera, moved: false };
            canvas.setPointerCapture(event.pointerId);
        });
        canvas.addEventListener("pointermove", event => {
            if (event.pointerType === "touch") {
                if (!touches.has(event.pointerId))
                    return;
                touches.set(event.pointerId, touchPoint(event));
                if (touches.size !== 2 || !touchGesture)
                    return;
                const next = pinchGeometry();
                const { anchor } = touchGesture;
                const box = canvas.getBoundingClientRect();
                const scale = clamp(touchGesture.scale * next.span / Math.max(1, touchGesture.span),
                    view.stops[0], view.stops[3]);
                const moved = setCamera(view, {
                    x: anchor.x - (next.x - box.left - box.width / 2) / scale,
                    y: anchor.y - (next.y - box.top - box.height / 2) / scale,
                    scale
                }, !touchGesture.remembered);
                touchGesture.remembered ||= moved;
                return;
            }
            view.pointer = { x: event.clientX, y: event.clientY };
            if (drag?.id !== event.pointerId) {
                updateTileDetails(view);
                updateOrderHover(view);
                return;
            }
            const dx = event.clientX - drag.x;
            const dy = event.clientY - drag.y;
            if (!drag.moved && Math.hypot(dx, dy) < 4)
                return;
            canvas.classList.add("panning");
            suppressClick = true;
            const { x, y, scale } = drag.start;
            drag.moved = setCamera(view, { x: x - dx / scale, y: y - dy / scale, scale }, !drag.moved) || drag.moved;
        });
        canvas.addEventListener("pointerleave", () => {
            view.pointer = null;
            updateTileDetails(view);
            updateOrderHover(view);
        });
        canvas.addEventListener("lostpointercapture", event => {
            if (event.pointerType === "touch") {
                touches.delete(event.pointerId);
                touchGesture = null;
                return;
            }
            drag = undefined;
            canvas.classList.remove("panning");
        });
        canvas.addEventListener("click", event => {
            if (suppressClick) {
                event.stopImmediatePropagation();
                suppressClick = false;
                return;
            }
            const bounds = canvas.getBoundingClientRect();
            const pin = view.drawnPins?.findLast(pin =>
                Math.hypot(event.clientX - bounds.left - pin.px, event.clientY - bounds.top - pin.py) <= 12);
            if (pin && view.interop && !view.state.landingTiles) {
                event.stopImmediatePropagation();
                view.interop.invokeMethodAsync("OpenPin", pin.number).catch(() => {});
            }
        }, true);

        const shortcuts = { f: "fit", c: "selection", home: "capital", backspace: "back" };
        document.addEventListener("keydown", event => {
            if (!view.camera || !root.isConnected || event.defaultPrevented ||
                event.ctrlKey || event.metaKey || event.altKey ||
                document.querySelector(".save-menu, .battle-overlay") ||
                event.target.closest("input, select, textarea, [contenteditable]"))
                return;
            const key = event.key.toLowerCase();
            if (Object.hasOwn(shortcuts, key)) {
                event.preventDefault();
                control(view, shortcuts[key]);
                return;
            }
            const arrows = { arrowleft: [-1, 0], arrowright: [1, 0], arrowup: [0, -1], arrowdown: [0, 1] };
            if (event.target === canvas && arrows[key] && view.interop) {
                event.preventDefault();
                const [dx, dy] = arrows[key];
                const start = view.keyboardTile ?? selectedPiece(view) ??
                    { x: Math.floor(view.camera.x), y: Math.floor(view.camera.y) };
                view.keyboardTile = {
                    x: clamp(start.x + dx, 0, view.width - 1),
                    y: clamp(start.y + dy, 0, view.height - 1)
                };
                canvas.classList.add("keyboard-map-cursor");
                requestDraw(view);
            }
            if (event.target === canvas && key === "enter" && view.keyboardTile && view.interop) {
                event.preventDefault();
                const tile = view.keyboardTile;
                view.interop.invokeMethodAsync("ChooseMapTile", tile.x, tile.y).catch(() => {});
            }
        }, { signal: view.controller.signal });
    }

    function minimapGeometry(view, w, h) {
        const scale = Math.min(w / view.width, h / view.height);
        return { scale, x: (w - view.width * scale) / 2, y: (h - view.height * scale) / 2 };
    }

    function drawMinimap(view, main) {
        const { ctx, w, h } = configureCanvas(view.mini);
        const map = minimapGeometry(view, w, h);
        const { x, y, scale } = map;
        const worldWidth = view.width * scale;
        const worldHeight = view.height * scale;
        const left = clamp(-main.left / main.scale, 0, view.width);
        const top = clamp(-main.top / main.scale, 0, view.height);
        const right = clamp((main.w - main.left) / main.scale, 0, view.width);
        const bottom = clamp((main.h - main.top) / main.scale, 0, view.height);
        ctx.clearRect(0, 0, w, h);
        ctx.drawImage(view.backgrounds[0], x, y, worldWidth, worldHeight);
        // One dot per city in its owner's colour, capitals larger, scaled to the minimap so
        // neighbouring dots stay distinguishable (#2040: the trial's 4-6 px dots crowd Italy).
        const dot = clamp(scale * 1.5, 1, 2.5);
        for (const city of view.state.cities) {
            const r = city.capital ? dot * 1.4 : dot;
            const px = x + (city.x + .5) * scale;
            const py = y + (city.y + .5) * scale;
            ctx.fillStyle = chrome.ink;
            ctx.fillRect(px - r - 1, py - r - 1, 2 * r + 2, 2 * r + 2);
            ctx.fillStyle = view.nations.get(city.owner)?.colour ?? window.ic2NationMarks.unknown.colour;
            ctx.fillRect(px - r, py - r, 2 * r, 2 * r);
        }
        const rect = [x + left * scale, y + top * scale, (right - left) * scale, (bottom - top) * scale];
        ctx.fillStyle = chrome.viewport;
        ctx.fillRect(...rect);
        ctx.strokeStyle = chrome.accent;
        ctx.lineWidth = 1;
        ctx.strokeRect(...rect);
    }

    function drawGround(view, ctx, main, level) {
        const { left, top, scale, w, h } = main;
        const width = view.width * scale;
        const height = view.height * scale;
        ctx.fillStyle = chrome.letterbox;
        ctx.fillRect(0, 0, w, h);
        ctx.drawImage(view.backgrounds[Math.min(level, 2)], left, top, width, height);

        ctx.save();
        ctx.translate(left, top);
        ctx.scale(scale, scale);
        ctx.fillStyle = chrome.roughSea;
        for (const cell of view.state.roughSeaCells ?? [])
            ctx.fillRect(cell.x, cell.y, 1, 1);
        ctx.restore();

        if (level < 2)
            return;
        const x0 = clamp(Math.floor(-left / scale), 0, view.width);
        const y0 = clamp(Math.floor(-top / scale), 0, view.height);
        const x1 = clamp(Math.ceil((w - left) / scale), 0, view.width);
        const y1 = clamp(Math.ceil((h - top) / scale), 0, view.height);
        if (level === 3) {
            ctx.strokeStyle = chrome.grid;
            ctx.lineWidth = 1;
            ctx.beginPath();
            for (let x = x0; x <= x1; x++) {
                ctx.moveTo(left + x * scale, top + y0 * scale);
                ctx.lineTo(left + x * scale, top + y1 * scale);
            }
            for (let y = y0; y <= y1; y++) {
                ctx.moveTo(left + x0 * scale, top + y * scale);
                ctx.lineTo(left + x1 * scale, top + y * scale);
            }
            ctx.stroke();
        }
        for (let y = y0; y < y1; y++) {
            for (let x = x0; x < x1; x++) {
                const tile = view.tiles.get(view.terrain[y * view.width + x]);
                if (tile.id !== "forest" && tile.id !== "mountains")
                    continue;
                const px = left + (x + .5) * scale;
                const py = top + (y + .5) * scale;
                const r = Math.min(8, scale / 5);
                ctx.strokeStyle = tile.id === "forest" ? chrome.forestGlyph : chrome.mountainGlyph;
                ctx.lineWidth = 1.5;
                ctx.beginPath();
                ctx.moveTo(px - r, py + r / 2);
                ctx.lineTo(px, py - r);
                ctx.lineTo(px + r, py + r / 2);
                if (tile.id === "forest") {
                    ctx.closePath();
                    ctx.moveTo(px, py + r / 2);
                    ctx.lineTo(px, py + r);
                }
                ctx.stroke();
            }
        }
    }

    // Authored silhouettes in a common 24 × 17 coordinate space, drawn to recall the desktop's
    // strategic markers (scripts/generate-strategic-markers.py): a house for a town, a columned
    // temple for a capital, a soldier with spear and shield for an army, and a square-rigged galley
    // for a fleet. The nation is carried by the tile and the badge, not by the figure.
    const pieceIcons = {
        town: new Path2D("M1 9 12 1 23 9H20v8H4V9z M10 11h4v6h-4z"),
        capital: new Path2D("M1 6 12 0 23 6v2H1z M3 9h3v5H3z M10 9h4v5h-4z M18 9h3v5h-3z M1 15h22v2H1z"),
        army: new Path2D("M2.5 3h1.5v12h-1.5z M3.25 0 4.75 3h-3z M9 3h6v4H9z M8 8h8v5h-2v3h-2v-3h-2v3H8z M17 8h5v3q0 3-2.5 4.5Q17 14 17 11z"),
        fleet: new Path2D("M5 .5h1.5V11H5z M6.5 1h3v1.5h-3z M6.5 2.5h12.5v5.5q-6.25 2.5-12.5 0z M2 11h20l-3.5 4.5h-13z M2 9.5h1.5V11H2z M20.5 9.5h1.5V11h-1.5z")
    };

    // MarkerShading's mix: a fraction toward white or black, computed numerically so the
    // canvas never depends on color-mix parsing.
    const channels = colour => {
        const hex = colour.replace("#", "");
        const full = hex.length === 3 ? [...hex].map(c => c + c).join("") : hex;
        return [0, 2, 4].map(i => parseInt(full.slice(i, i + 2), 16) || 0);
    };
    const mix = (colour, target, amount) => {
        const [from, to] = [channels(colour), channels(target)];
        return `rgb(${from.map((c, i) => Math.round(c + (to[i] - c) * amount)).join(" ")})`;
    };

    // The desktop's per-kind field outlines (godot/UI/GameMapView.cs MarkerOutline): a town
    // or capital is a square plate, an army a round token "so an army never reads as a
    // town", and a fleet a hull whose sides curve in to the keel. The tile shading, figure
    // and badge stay the same for every kind (#2045).
    const markerFields = (() => {
        const plate = new Path2D();
        plate.roundRect(-3, -4, 30, 24, 3);
        const token = new Path2D();
        token.arc(12, 8.5, 13.5, 0, Math.PI * 2);
        const hull = new Path2D();
        hull.moveTo(-3, -4);
        hull.lineTo(27, -4);
        hull.lineTo(27, 9.9);
        hull.bezierCurveTo(27, 16.5, 21.5, 20, 12, 20);
        hull.bezierCurveTo(2.5, 20, -3, 16.5, -3, 9.9);
        hull.closePath();
        return { city: plate, army: token, fleet: hull };
    })();

    // The desktop's marker size tiers (docs/asset-specification.md par. 3, the values every shipped ruleset
    // carries): a town's four population tiers split at 25/50/100 thousand, a capital drawn larger at any
    // population, and the 25,000/50,000 troop and 25/50 ship bands of armies and fleets. A tier is the same
    // piece drawn larger, as the original draws it (#2168).
    const tierScale = (() => {
        const band = (value, low, high) => value >= high ? 1.2 : value >= low ? 1 : .8;
        return {
            city: city => city.capital ? 1.25 : city.populationThousands >= 100 ? 1.1
                : city.populationThousands >= 50 ? 1 : city.populationThousands >= 25 ? .9 : .8,
            force: force => force.kind === "fleet" ? band(force.strength, 25, 50) : band(force.strength, 25000, 50000)
        };
    })();

    function drawMarker(ctx, marker, level, colour, mark, ink, textInk = ink) {
        // The box is the scaled field plus the eight pixels its name pill hangs below the field; the field's
        // own centre is the tile's centre (#2167).
        const { x, y, w, h } = marker.box;
        const scale = marker.scale ?? 1;
        const cx = x + w / 2;
        const cy = y + (h - 8) / 2;
        if (marker.selected) {
            ctx.beginPath();
            ctx.arc(cx, cy, Math.max(w, h - 8) / 2 + 5, 0, 2 * Math.PI);
            ctx.fillStyle = chrome.inkSoft;
            ctx.fill();
            ctx.strokeStyle = chrome.accent;
            ctx.lineWidth = 2;
            ctx.stroke();
        }
        const icon = pieceIcons[marker.kind === "city" ? (marker.capital ? "capital" : "town") : marker.kind];
        // The desktop marker (godot/Assets/MarkerShading.cs): a nation-coloured field lit from
        // above, a dark edge against the terrain, a drop shadow, and the figure in the nation's
        // contrast ink over a halo of the opposite tone — on the kind's own outline (#2045).
        ctx.save();
        ctx.translate(cx, cy);
        ctx.scale(scale, scale);
        // The field path spans (-3..27, -4..20): its centre is (12, 8), which goes to the origin.
        ctx.translate(-12, -8);
        const field = ctx.createLinearGradient(0, -4, 0, 20);
        field.addColorStop(0, mix(colour, "#ffffff", .3));
        field.addColorStop(1, mix(colour, "#000000", .3));
        ctx.shadowColor = "#00000073";
        ctx.shadowBlur = 3;
        ctx.shadowOffsetY = 2;
        ctx.fillStyle = field;
        ctx.fill(markerFields[marker.kind]);
        ctx.shadowColor = "transparent";
        ctx.strokeStyle = mix(colour, "#000000", .6);
        ctx.lineWidth = 1.5;
        ctx.stroke(markerFields[marker.kind]);
        // The halo is the opposite tone of the figure (#2170: the figure is now the world's own glyph
        // colour, so its tone is read rather than assumed).
        const inkRgb = window.ic2NationMarks.parse(ink);
        ctx.strokeStyle = inkRgb !== null && window.ic2NationMarks.luminance(inkRgb) >= .5 ? "#0d0d12d9" : "#f7f5ebd9";
        ctx.lineWidth = 2.5;
        ctx.lineJoin = "round";
        ctx.stroke(icon);
        ctx.fillStyle = ink;
        ctx.fill(icon, "evenodd");
        ctx.restore();

        const overviewCount = level === 0 && marker.kind !== "city";
        const pillTop = y + h - 12;
        ctx.font = "bold 11px system-ui";
        ctx.textAlign = "center";
        ctx.textBaseline = "middle";
        ctx.beginPath();
        ctx.roundRect(x + 1, pillTop, w - 2, 12, 6);
        ctx.fillStyle = colour;
        ctx.fill();
        ctx.strokeStyle = chrome.ink;
        ctx.lineWidth = 1.5;
        ctx.stroke();
        ctx.fillStyle = textInk;
        if (overviewCount) {
            ctx.fillText(mark, cx - 7, pillTop + 6);
            ctx.fillText(String(marker.count), cx + 10, pillTop + 6);
        } else {
            ctx.fillText(mark, cx, pillTop + 6);
        }
        if (level > 0 && marker.count > 1) {
            ctx.fillStyle = chrome.ink;
            ctx.beginPath();
            ctx.arc(x + w + 1, pillTop + 11, 8, 0, Math.PI * 2);
            ctx.fill();
            ctx.fillStyle = chrome.paper;
            ctx.fillText(String(marker.count), x + w + 1, pillTop + 11);
        }
    }

    function forceGroups(forces) {
        const groups = new Map();
        for (const force of forces) {
            const key = `${force.x},${force.y}`;
            const group = groups.get(key) ?? [];
            group.push(force);
            groups.set(key, group);
        }
        return [...groups.values()].map(group => ({
            ...(group.find(force => force.selected) ?? group[0]), count: group.length
        }));
    }

    // Where every marker sits for a camera, without drawing it. The click handler lays the pieces out again
    // for the current camera rather than trusting the last frame's boxes, which a camera move can outdate
    // (#2167).
    function layoutPieces(view, main, level) {
        const visible = { x: 0, y: 0, w: main.w, h: main.h };
        const reserved = [view.miniButton, view.controls].filter(element => view.root.contains(element)).map(element => ({
            x: element.offsetLeft - 3, y: element.offsetTop - 3,
            w: element.offsetWidth + 6, h: element.offsetHeight + 6
        }));
        // The field is centred on the tile (#2167) and scaled by its size tier (#2168); the name pill keeps
        // its width and hangs eight pixels below the field. A force standing on a city sits on the city's
        // lower right, so both stay readable.
        const place = (piece, scale, pillWidth, dx = 0, dy = 0) => {
            const x = main.left + (piece.x + .5) * main.scale + dx;
            const y = main.top + (piece.y + .5) * main.scale + dy;
            const fieldW = 30 * scale;
            const fieldH = 24 * scale;
            const w = Math.max(fieldW, pillWidth);
            return { ...piece, scale, box: { x: x - w / 2, y: y - fieldH / 2, w, h: fieldH + 8 } };
        };
        const cities = view.state.cities
            .filter(city => level > 0 || city.capital)
            .map(city => place({ ...city, kind: "city",
                selected: view.state.selectedKind === "city" && city.id === view.state.selectedId },
            tierScale.city(city), 26));
        const forces = forceGroups(view.forces)
            .map(force => {
                const onCity = level > 0 && view.cityTiles.has(force.y * view.width + force.x);
                return place(force, tierScale.force(force), level === 0 ? 36 : 26, onCity ? 13 : 0, onCity ? 9 : 0);
            });
        if (level === 0) {
            const occupied = [...reserved, ...cities.map(city => city.box)];
            const offsets = [[0, 0], [26, -24], [-26, -24], [26, 24], [-26, 24],
                [0, -38], [0, 38], [44, 0], [-44, 0], [42, -28], [-42, -28], [42, 28], [-42, 28]];
            for (const force of forces.sort((a, b) => Number(b.selected) - Number(a.selected))) {
                for (const [dx, dy] of offsets) {
                    const box = { ...force.box, x: force.box.x + dx, y: force.box.y + dy };
                    const padding = force.selected ? 9 : 3;
                    const footprint = { x: box.x - padding, y: box.y - padding,
                        w: box.w + 2 * padding, h: box.h + 2 * padding };
                    if (!intersects(footprint, visible) || occupied.some(rect => intersects(rect, footprint)))
                        continue;
                    force.box = box;
                    occupied.push(footprint);
                    break;
                }
            }
        }
        const markers = [...cities, ...forces].filter(marker => intersects(marker.box, visible));
        const ordered = [...markers.filter(marker => !marker.selected), ...markers.filter(marker => marker.selected)];
        return { visible, reserved, cities, markers, ordered };
    }

    function drawPieces(view, ctx, main, level) {
        const { visible, reserved, cities, markers, ordered } = layoutPieces(view, main, level);
        view.markers = ordered;

        const blocked = [
            ...reserved,
            ...markers.map(marker => {
                const { x, y, w, h } = marker.box;
                const inset = marker.selected ? 10 : 2;
                return { x: x - inset, y: y - inset, w: w + inset * 2 + (marker.count > 1 ? 9 : 0),
                    h: h + inset * 2 + (marker.count > 1 ? 8 : 0) };
            })
        ];
        for (const marker of markers.filter(marker => !marker.selected))
            paintMarker(view, ctx, marker, level);

        const rankedCities = cities.filter(city => city.capital || level >= 2 || (level === 1 && city.populationThousands >= 7))
            .sort((a, b) => Number(b.capital) - Number(a.capital) ||
                b.populationThousands - a.populationThousands || a.id.localeCompare(b.id));
        for (const city of rankedCities) {
            const label = level === 3 ? `${city.name} · ${city.garrison} garrison` : city.name;
            placeLabel(ctx, city.box, label, city.capital ? "bold 14px Georgia" : "12px Georgia",
                chrome.paper, visible, blocked);
        }
        for (const force of markers.filter(marker => marker.kind !== "city")) {
            if (level < 2 && !force.selected)
                continue;
            const nation = view.nations.get(force.nation)?.name ?? force.nation;
            const detail = level === 3 ? ` · ${force.strength} ${force.kind === "fleet" ? "ships" : "troops"}` : "";
            const label = `${force.kind === "fleet" ? "Fleet" : "Army"} of ${nation}${detail}`;
            placeLabel(ctx, force.box, label, "11px system-ui", force.selected ? chrome.selected : chrome.paper,
                visible, blocked, force.selected ? 14 : 10);
        }
        for (const marker of markers.filter(marker => marker.selected))
            paintMarker(view, ctx, marker, level);
    }

    function paintMarker(view, ctx, marker, level) {
        const nation = view.nations.get(marker.nation ?? marker.owner);
        const fallback = window.ic2NationMarks.unknown;
        drawMarker(ctx, marker, level, nation?.colour ?? fallback.colour, nation?.mark ?? fallback.mark,
            nation?.ink ?? fallback.ink, nation?.textInk ?? fallback.textInk);
    }

    function placeLabel(ctx, box, text, font, colour, viewport, blocked, gap = 4) {
        ctx.font = font;
        ctx.textAlign = "left";
        ctx.textBaseline = "top";
        const metrics = ctx.measureText(text);
        const w = Math.ceil(metrics.width) + 6;
        const h = Math.ceil(metrics.fontBoundingBoxAscent + metrics.fontBoundingBoxDescent) + 4;
        const centreX = box.x + (box.w - w) / 2;
        const centreY = box.y + (box.h - h) / 2;
        // Three rings: a crowded tile (a capital with its forces at L1) still gets its name, a little
        // further out, rather than none at all.
        for (const reach of [gap, gap + 10, gap + 22]) {
            const candidates = [
                { x: centreX, y: box.y + box.h + reach },
                { x: box.x + box.w + reach, y: centreY },
                { x: box.x - w - reach, y: centreY },
                { x: centreX, y: box.y - h - reach },
                { x: box.x + box.w + reach, y: box.y + box.h + reach },
                { x: box.x - w - reach, y: box.y + box.h + reach },
                { x: box.x + box.w + reach, y: box.y - h - reach },
                { x: box.x - w - reach, y: box.y - h - reach }
            ];
            for (const point of candidates) {
                const rect = { ...point, w, h };
                if (rect.x < 0 || rect.y < 0 || rect.x + w > viewport.w || rect.y + h > viewport.h ||
                    blocked.some(used => intersects(rect, used)))
                    continue;
                ctx.lineJoin = "round";
                ctx.lineWidth = 3;
                ctx.strokeStyle = chrome.ink;
                ctx.strokeText(text, rect.x + 3, rect.y + 2);
                ctx.fillStyle = colour;
                ctx.fillText(text, rect.x + 3, rect.y + 2);
                blocked.push(rect);
                return;
            }
        }
    }

    function updateTileDetails(view) {
        const output = view.root.querySelector(".map-tile");
        const tile = view.camera && view.camera.scale >= view.stops[3] && view.pointer
            ? pick(view, view.pointer.x, view.pointer.y) : null;
        output.hidden = !tile;
        if (!tile)
            return;
        const [x, y] = tile;
        const index = y * view.width + x;
        const rough = view.state.roughSeaCells?.some(cell => cell.x === x && cell.y === y);
        const terrain = rough ? view.roughSea : view.tiles.get(view.terrain[index]);
        const owner = view.nations.get(view.territory.owners[index]);
        const surface = rough ? "Rough sea" : terrain.name;
        const cost = `${terrain.cost} ${terrain.cost === 1 ? "move" : "moves"}`;
        output.textContent = `${x}, ${y} · ${surface} · ${cost}${owner ? ` · ${owner.name} influence` : ""}`;
    }

    function updateOrderHover(view) {
        if (!view.interop || !view.camera)
            return;
        const selection = view.forces.find(force => force.selected);
        const tile = selection && view.pointer && !view.state.landingTiles && pick(view, view.pointer.x, view.pointer.y);
        const key = tile && `${tile[0]},${tile[1]}`;
        if (key === view.hoverKey)
            return;
        view.hoverKey = key;
        view.hover = null;
        if (tile && !view.cityTiles.has(tile[1] * view.width + tile[0]) &&
            !view.forces.some(force => force.x === tile[0] && force.y === tile[1])) {
            const [x, y] = tile;
            const reachable = view.reach.get(key);
            const surface = view.water[y * view.width + x];
            const reason = selection.kind === "army" && surface
                ? "Sea: armies cannot enter. Embark from a port with a fleet."
                : selection.kind === "fleet" && !surface
                    ? "Land: fleets need water or a reachable port."
                    : "Out of reach this turn. Choose a nearer or unobstructed tile.";
            const hover = { x, y, reachable, reason, path: [] };
            view.hover = hover;
            if (reachable && !view.state.draft) {
                view.interop.invokeMethodAsync("HoverPath", x, y).then(path => {
                    if (view.hover === hover) {
                        hover.path = path;
                        requestDraw(view);
                    }
                }).catch(() => {});
            }
        }
        requestDraw(view);
    }

    function drawOrders(view, ctx, main, level) {
        if (!view.interop)
            return;
        const { left, top, scale } = main;
        const landingTiles = view.state.landingTiles;
        const draft = view.state.landingTarget ?? view.state.draft;
        const hover = landingTiles ? null : view.hover;
        const target = draft ?? hover;
        if (level >= 2 || landingTiles) {
            ctx.fillStyle = chrome.reach;
            for (const tile of landingTiles ?? view.reach.values())
                ctx.fillRect(left + tile.x * scale, top + tile.y * scale, scale, scale);
        }
        const invalid = hover && !hover.reachable;
        if (invalid) {
            ctx.fillStyle = chrome.invalid;
            ctx.fillRect(left + hover.x * scale, top + hover.y * scale, scale, scale);
        }
        const path = draft ? view.state.path : hover?.path;
        const selection = view.forces.find(force => force.selected);
        if (level > 0 && selection && path?.length) {
            const linePoint = point => [left + (point.x + .5) * scale, top + (point.y + .5) * scale];
            ctx.beginPath();
            ctx.moveTo(...linePoint(selection));
            for (const point of path)
                ctx.lineTo(...linePoint(point));
            ctx.strokeStyle = chrome.accent;
            ctx.lineWidth = 2;
            ctx.setLineDash([5, 4]);
            ctx.stroke();
            ctx.setLineDash([]);
        }
        if (target && (draft || hover?.reachable)) {
            ctx.strokeStyle = chrome.accent;
            ctx.lineWidth = 2;
            ctx.strokeRect(left + target.x * scale, top + target.y * scale, scale, scale);
        }
        const output = view.root.querySelector(".map-order");
        const cost = draft?.cost ?? hover?.reachable?.cost;
        output.hidden = !landingTiles && cost === undefined && !invalid;
        if (landingTiles)
            output.textContent = draft ? "Choose the same tile again to land the army." : "Choose a highlighted landing tile.";
        else if (!output.hidden)
            output.textContent = invalid ? hover.reason : `${cost} of ${selection.moves} moves`;
        view.canvas.classList.toggle("prohibited", Boolean(invalid));
    }

    function drawPins(view, ctx, main, level) {
        const pins = view.state.pins ?? [];
        view.drawnPins = [];
        const id = view.state.currentPin;
        for (const pin of [...pins].sort((left, right) => Number(left.number === id) - Number(right.number === id))) {
            const px = main.left + (pin.x + .5) * main.scale + 10;
            const py = main.top + (pin.y + .5) * main.scale - 11;
            if (px < 0 || px > main.w || py < 0 || py > main.h)
                continue;
            view.drawnPins.push({ ...pin, px, py });
            if (level >= 2 && pin.number === id) {
                ctx.beginPath();
                ctx.arc(px, py, 15, 0, 2 * Math.PI);
                ctx.fillStyle = chrome.halo;
                ctx.fill();
            }
            ctx.beginPath();
            ctx.arc(px, py, 10, 0, 2 * Math.PI);
            ctx.fillStyle = pin.number === id ? chrome.accent : chrome.pin;
            ctx.fill();
            ctx.lineWidth = 1;
            ctx.strokeStyle = chrome.accent;
            ctx.stroke();
            ctx.fillStyle = pin.number === id ? chrome.ink : chrome.paper;
            ctx.font = "bold 11px system-ui";
            ctx.textAlign = "center";
            ctx.textBaseline = "middle";
            ctx.fillText(String(pin.number), px, py);
        }
    }

    function requestDraw(view) {
        if (view.frameRequested || !view.camera)
            return;
        view.frameRequested = true;
        requestAnimationFrame(() => {
            view.frameRequested = false;
            if (!view.root.isConnected)
                return;
            const { ctx } = configureCanvas(view.canvas);
            const main = geometry(view);
            const level = view.stops.findLastIndex(stop => stop <= main.scale);
            drawGround(view, ctx, main, level);
            const destination = view.state.destination;
            if (destination && destination.x >= 0 && destination.x < view.width && destination.y >= 0 && destination.y < view.height) {
                ctx.strokeStyle = chrome.destination;
                ctx.lineWidth = 1;
                ctx.strokeRect(main.left + destination.x * main.scale, main.top + destination.y * main.scale,
                    main.scale, main.scale);
            }
            drawOrders(view, ctx, main, level);
            drawPieces(view, ctx, main, level);
            drawPins(view, ctx, main, level);
            if (view.keyboardTile) {
                const { x, y } = view.keyboardTile;
                ctx.strokeStyle = chrome.paper;
                ctx.lineWidth = 2;
                ctx.setLineDash([3, 3]);
                ctx.strokeRect(main.left + x * main.scale, main.top + y * main.scale, main.scale, main.scale);
                ctx.setLineDash([]);
            }
            if (view.mini.offsetWidth) drawMinimap(view, main);
            updateTileDetails(view);
            view.zoomOutput.textContent = `L${level + 1} ${levels[level]}`;
            const disabled = {
                in: level === 3, out: main.scale === view.stops[0], fit: false,
                selection: !selectedPiece(view), capital: !view.state.capital, back: !view.history.length
            };
            for (const [action, button] of Object.entries(view.cameraButtons))
                button.disabled = disabled[action];
        });
    }

    window.ic2Map = {
        init(root, canvas, width, height, terrain, tileTypes, interop, cameraControls, startFitted = false) {
            window.ic2Map.destroy(canvas);
            readChrome();
            const tiles = new Map(tileTypes.map(tile => [tile.code, tile]));
            const controls = cameraControls ?? root.querySelector(".map-controls");
            const view = {
                root, canvas, width, height, terrain, tiles, interop, startFitted, controller: new AbortController(),
                controls, zoomOutput: controls.querySelector("output"),
                cameraButtons: Object.fromEntries([...controls.querySelectorAll("[data-camera]")]
                    .map(button => [button.dataset.camera, button])),
                roughSea: tileTypes.find(tile => tile.id === "sea_rough"),
                water: terrain.map(code => Number(tiles.get(code).water)),
                mini: root.querySelector(".minimap canvas"), miniButton: root.querySelector(".minimap"),
                history: []
            };
            views.set(canvas, view);
            liveViews.add(view);
            view.backgrounds = terrainTextures(view);
            view.stops = stops(view);
            connectInput(view);
            connectPanels(view);
            view.resize = new ResizeObserver(() => {
                if (!view.camera || !root.isConnected)
                    return;
                const { x, y, scale } = view.camera;
                const wasFit = scale === view.stops[0];
                view.stops = stops(view);
                const next = wasFit ? view.stops[0] : clamp(scale, view.stops[0], view.stops[3]);
                setCamera(view, { x, y, scale: next }, false);
                requestDraw(view);
            });
            view.resize.observe(canvas);
        },
        destroy(canvas) {
            const view = views.get(canvas);
            if (view) {
                view.controller.abort();
                view.resize.disconnect();
                view.motion = null;
                views.delete(canvas);
                liveViews.delete(view);
            }
        },
        // A scheme switch re-reads the chrome tokens and redraws every live map (#2041).
        retheme() {
            readChrome();
            for (const view of liveViews)
                requestDraw(view);
        },
        thumbnail(id, width, height, terrain, waterCodes) {
            const canvas = [...document.querySelectorAll("[data-campaign-thumbnail]")]
                .find(element => element.dataset.campaignThumbnail === id);
            if (!canvas)
                return;
            const source = texture(width, height, ctx => {
                const water = new Set(waterCodes);
                for (let tile = 0; tile < terrain.length; tile++) {
                    ctx.fillStyle = water.has(terrain[tile]) ? palette.sea : palette.land;
                    ctx.fillRect(tile % width, Math.floor(tile / width), 1, 1);
                }
            });
            const { ctx, w, h } = configureCanvas(canvas);
            const scale = Math.min(w / width, h / height);
            ctx.fillStyle = palette.sea;
            ctx.fillRect(0, 0, w, h);
            ctx.drawImage(source, (w - width * scale) / 2, (h - height * scale) / 2,
                width * scale, height * scale);
        },
        update(canvas, state) {
            const view = views.get(canvas);
            if (!view)
                return;
            view.state = state;
            const capitalFirst = [...state.cities].sort((a, b) =>
                Number(b.capital) - Number(a.capital) || a.id.localeCompare(b.id));
            view.cityTiles = new Set(state.cities.map(city => city.y * view.width + city.x));
            const territoryKey = JSON.stringify([
                state.nations, capitalFirst.map(city => [city.x, city.y, city.owner])
            ]);
            if (view.territoryKey !== territoryKey) {
                view.nations = window.ic2NationMarks.forNations(state.nations);
                view.territory = territory(view, capitalFirst);
                view.territoryKey = territoryKey;
            }
            for (const element of document.querySelectorAll("[data-nation-mark]")) {
                const nation = view.nations.get(element.dataset.nationMark);
                if (!nation)
                    continue;
                element.textContent = nation.mark;
                element.style.setProperty("--nation-colour", nation.colour);
                element.style.setProperty("--nation-ink", nation.textInk);
            }
            view.forces = [
                ...state.armies.map(army => ({ ...army, kind: "army", selected: army.id === state.selectedId })),
                ...state.fleets.map(fleet => ({ ...fleet, kind: "fleet", selected: fleet.id === state.selectedId }))
            ];
            view.reach = new Map((state.reach ?? []).map(tile => [`${tile.x},${tile.y}`, tile]));
            view.hoverKey = undefined;
            if (!view.camera) {
                const { x, y } = tileCentre(state.capital ?? view.forces.find(force => force.selected)
                    ?? { x: (view.width - 1) / 2, y: (view.height - 1) / 2 });
                view.camera = view.startFitted
                    ? cameraAt(view, view.width / 2, view.height / 2, view.stops[0])
                    : cameraAt(view, x, y, view.stops[2]);
            }
            updateOrderHover(view);
            requestDraw(view);
        },
        hit(canvas, x, y, ignoreMarkers = false) {
            const view = views.get(canvas);
            if (!view?.camera)
                return null;
            const box = canvas.getBoundingClientRect();
            const point = { x: x - box.left, y: y - box.top, w: 1, h: 1 };
            const main = geometry(view);
            const marker = !ignoreMarkers && view.state
                ? layoutPieces(view, main, view.stops.findLastIndex(stop => stop <= main.scale)).ordered
                    .findLast(marker => {
                        const bounds = marker.box;
                        const badge = { x: bounds.x + bounds.w - 7, y: bounds.y + bounds.h - 9, w: 16, h: 16 };
                        return intersects(bounds, point) || (marker.count > 1 && intersects(badge, point));
                    })
                : null;
            if (marker)
                return { x: marker.x, y: marker.y, kind: marker.kind, id: marker.id };
            const tile = pick(view, x, y);
            return tile ? { x: tile[0], y: tile[1] } : null;
        },
        pick(canvas, x, y) {
            const view = views.get(canvas);
            return view?.camera ? pick(view, x, y) : null;
        },
        locateArmy(canvas, x, y) {
            const view = views.get(canvas);
            setCamera(view, cameraAt(view, x + .5, y + .5, Math.max(view.camera.scale, view.stops[2])));
        },
        // Coordinate jump shared by map links and the future turn report.
        jump(canvas, x, y, ease = false) {
            jump(views.get(canvas), { x, y }, ease);
        },
        clearPins(canvas) {
            const view = views.get(canvas);
            if (view?.state) {
                view.state.pins = [];
                requestDraw(view);
            }
        },
        readCamera(canvas) {
            const view = views.get(canvas);
            return view?.camera ? { ...view.camera } : null;
        },
        // For the browser checks: every marker drawn, with its tile, size tier and screen box.
        readMarkers(canvas) {
            const view = views.get(canvas);
            return (view?.markers ?? []).map(marker => ({
                kind: marker.kind, id: marker.id ?? null, x: marker.x, y: marker.y, scale: marker.scale,
                capital: marker.capital === true, populationThousands: marker.populationThousands ?? null,
                strength: marker.strength ?? null, count: marker.count ?? 1, selected: marker.selected === true,
                box: { ...marker.box }
            }));
        },
        // For the browser checks: the colours each nation is drawn with.
        readNations(canvas) {
            const view = views.get(canvas);
            return [...(view?.nations?.values() ?? [])].map(nation => ({
                id: nation.id, mark: nation.mark, colour: nation.colour, ink: nation.ink, textInk: nation.textInk
            }));
        },
        restoreCamera(canvas, camera) {
            const view = views.get(canvas);
            if (!view?.camera || ![camera.x, camera.y, camera.scale].every(Number.isFinite))
                return;
            view.history.length = 0;
            setCamera(view, { ...camera, scale: clamp(camera.scale, view.stops[0], view.stops[3]) }, false);
        },
        readReach(canvas) {
            const view = views.get(canvas);
            return view?.reach ? [...view.reach.values()] : [];
        },
        readPins(canvas) {
            const view = views.get(canvas);
            return view?.state.pins ?? [];
        }
    };
})();
