// Runs before a local wallpaper script. No message or native-object bridge.
(() => {
    'use strict';
    // This is a wallpaper surface. Only local images, styles, fonts, scripts and media belong here.
    for (const name of ['RTCPeerConnection', 'webkitRTCPeerConnection', 'WebTransport', 'WebSocket',
        'Worker', 'SharedWorker', 'EventSource', 'open', 'print', 'showOpenFilePicker',
        'showDirectoryPicker', 'showSaveFilePicker', 'PaymentRequest']) {
        try { Object.defineProperty(window, name, { value: undefined, configurable: false }); } catch {}
    }

    const request = window.requestAnimationFrame.bind(window);
    const cancel = window.cancelAnimationFrame.bind(window);
    const queue = new Map();
    const media = new Set();
    const animations = new Set();
    let fps = __FPS__, paused = false, previous = NaN, handle = 0, serial = 0;
    let fit = 'cover', level = 0, wrapper = __MEDIA__;
    function schedule() {
        if (!paused && !handle && queue.size) handle = request(frame);
    }
    function frame(now) {
        handle = 0;
        const step = 1000 / fps;
        if (!paused && (!Number.isFinite(previous) || now - previous >= step - .25)) {
            previous = Number.isFinite(previous) && now - previous <= step * 3 ? previous + step : now;
            const keys = Array.from(queue.keys());
            for (const key of keys) {
                const fn = queue.get(key);
                if (!fn) continue;
                queue.delete(key);
                try { fn(now); } catch (e) { console.warn(e); }
            }
        }
        schedule();
    }
    window.requestAnimationFrame = fn => {
        if (typeof fn !== 'function') throw new TypeError('Expected frame callback');
        const id = ++serial;
        queue.set(id, fn);
        schedule();
        return id;
    };
    window.cancelAnimationFrame = id => queue.delete(id);

    function apply() {
        if (!document.body) return;
        if (wrapper) {
            const file = document.getElementById('file');
            const still = document.getElementById('still');
            if (file) {
                file.style.objectFit = fit;
                if (file instanceof HTMLVideoElement) {
                    file.muted = level === 0;
                    file.volume = level / 100;
                    if (paused) file.pause();
                    else if (file.paused) file.play().catch(() => {});
                }
                if (file instanceof HTMLImageElement && still) {
                    if (paused && file.complete && file.naturalWidth && still.hidden) {
                        still.width = file.naturalWidth; still.height = file.naturalHeight;
                        still.getContext('2d').drawImage(file, 0, 0);
                    }
                    still.style.objectFit = fit;
                    still.hidden = !paused;
                    file.hidden = paused;
                }
            }
        }
        if (paused) {
            if (handle) cancel(handle);
            handle = 0;
            for (const a of document.getAnimations()) if (a.playState === 'running') { a.pause(); animations.add(a); }
            for (const item of document.querySelectorAll('audio,video')) {
                if (!item.paused) { item.pause(); media.add(item); }
            }
        } else {
            for (const a of animations) { try { a.play(); } catch {} }
            for (const item of media) if (item.isConnected) item.play().catch(() => {});
            animations.clear(); media.clear();
            schedule();
        }
    }
    Object.defineProperty(window, '__mikuApply', { value: (pause, rate, scale, volume) => {
        if (paused !== pause || fps !== rate) previous = NaN;
        paused = pause; fps = rate; fit = scale; level = volume;
        apply();
    }});
    addEventListener('play', event => {
        if (paused && event.target instanceof HTMLMediaElement) { event.target.pause(); media.add(event.target); }
    }, true);
    addEventListener('DOMContentLoaded', apply, { once: true });
    addEventListener('load', apply, { once: true });
})();
