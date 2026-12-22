(() => {
    // #2169: the browser plays the desktop's ten authored sound cues (assets/packs/authored/sfx, loaded by
    // godot/Audio/SoundPlayer.cs). One player per key, as on the desktop: a cue whose key is still playing is
    // dropped rather than restarted, and the two step cues queue 70 ms apart so a walk is heard as a walk.
    const stepKeys = new Set(["sfx.unit_move", "sfx.fleet_move"]);
    const stepGapMs = 70;
    const storageKey = "ic2.web.sound";
    const players = new Map();
    const playing = new Set();
    const stepQueue = [];
    const log = [];
    let stepTimer = null;
    let enabled = localStorage.getItem(storageKey) !== "off";

    function player(key) {
        if (!players.has(key)) {
            const audio = new Audio(`sfx/${key.substring("sfx.".length)}.wav`);
            audio.preload = "auto";
            audio.addEventListener("ended", () => {
                playing.delete(key);
                log.push([key, "ended"]);
            });
            players.set(key, audio);
        }
        return players.get(key);
    }

    function start(key) {
        if (playing.has(key))
            return;
        const audio = player(key);
        playing.add(key);
        log.push([key, "started"]);
        audio.currentTime = 0;
        // A browser that has not seen a user gesture yet refuses to play; the cue is dropped, not queued.
        const started = audio.play();
        if (started && typeof started.catch === "function") {
            started.catch(() => {
                playing.delete(key);
                log.push([key, "blocked"]);
            });
        }
    }

    function tick() {
        stepTimer = null;
        if (!enabled) {
            stepQueue.length = 0;
            return;
        }
        if (stepQueue.length === 0)
            return;
        const key = stepQueue[0];
        if (playing.has(key)) {
            // The step waits for its key to finish; it is never restarted mid-play.
            stepTimer = setTimeout(tick, stepGapMs);
            return;
        }
        stepQueue.shift();
        start(key);
        if (stepQueue.length > 0)
            stepTimer = setTimeout(tick, stepGapMs);
    }

    function stop() {
        stepQueue.length = 0;
        if (stepTimer !== null) {
            clearTimeout(stepTimer);
            stepTimer = null;
        }
        for (const audio of players.values())
            audio.pause();
        playing.clear();
    }

    window.ic2Sound = {
        play(cues) {
            if (!enabled || !Array.isArray(cues))
                return;
            for (const key of cues) {
                if (!stepKeys.has(key)) {
                    start(key);
                    continue;
                }
                stepQueue.push(key);
                if (stepTimer === null)
                    stepTimer = setTimeout(tick, 0);
            }
        },
        stop,
        enabled: () => enabled,
        setEnabled(value) {
            enabled = value === true;
            localStorage.setItem(storageKey, enabled ? "on" : "off");
            if (!enabled)
                stop();
        },
        // For the browser checks: every start, end and refusal, in order.
        log: () => log.map(entry => [...entry]),
        clear: () => { log.length = 0; }
    };
})();
