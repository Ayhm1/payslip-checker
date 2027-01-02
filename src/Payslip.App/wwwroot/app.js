// Browser features Blazor cannot reach by itself.
const installed = matchMedia('(display-mode: standalone)').matches;
let installPrompt;
addEventListener('beforeinstallprompt', e => {
    e.preventDefault();
    installPrompt = e;
    showBubble();
});
addEventListener('appinstalled', () => { installPrompt = undefined; showBubble(); });

// Ask the browser not to clear saved shifts when the phone runs low on space.
navigator.storage?.persist?.();

const bubble = () => document.getElementById('install');

let tucking;
function tuckLater(el) {
    clearTimeout(tucking);
    tucking = setTimeout(() => el.classList.add('tucked'), 6000);
}

function showBubble() {
    const el = bubble();
    if (!el) return;
    el.hidden = window.Android || installed || !installPrompt;
    if (!el.hidden) tuckLater(el);
}

// The bubble follows the finger, then slides into the nearest side of the screen.
function makeDraggable(el) {
    let from = null, moved = false;
    el.addEventListener('pointerdown', e => {
        const box = el.getBoundingClientRect();
        from = { x: e.clientX - box.left, y: e.clientY - box.top, startX: e.clientX, startY: e.clientY };
        moved = false;
        el.setPointerCapture(e.pointerId);
    });
    el.addEventListener('pointermove', e => {
        if (!from) return;
        if (!moved && Math.hypot(e.clientX - from.startX, e.clientY - from.startY) < 8) return;
        moved = true;
        el.classList.add('dragging');
        el.classList.remove('tucked');
        el.style.left = e.clientX - from.x + 'px';
        el.style.right = 'auto';
        place(e.clientY - from.y);
    });
    const drop = () => {
        if (!from) return;
        from = null;
        if (!moved) return;
        const box = el.getBoundingClientRect(), left = box.left + box.width / 2 < innerWidth / 2;
        el.classList.remove('dragging');
        el.classList.toggle('left', left);
        el.style.left = el.style.right = '';
        el.classList.add('tucked');
    };
    const place = y => el.style.top = Math.max(8, Math.min(innerHeight - 150, y)) + 'px';
    el.addEventListener('pointerup', drop);
    el.addEventListener('pointercancel', drop);
    el.addEventListener('click', () => {
        if (moved) moved = false;
        else if (el.classList.contains('tucked')) {
            el.classList.remove('tucked');
            tuckLater(el);
        }
        else app.install();
    });
}

// Set when .NET is ready.
let home;
// Where a finger went down, while it is on the big button or the calendar, and when the last one left.
let from = null, lifted = -50;

// Holding the big button, holding a day and dragging over more days, and swiping to the next month.
function listenForTouch() {
    let timer, days = null, ignoreClick = false;
    const dayAt = e => document.elementFromPoint(e.clientX, e.clientY)?.closest('[data-date]');
    const pick = day => { days.add(day.dataset.date); day.classList.add('held'); };
    const stop = () => {
        clearTimeout(timer);
        document.querySelectorAll('.held').forEach(el => el.classList.remove('held'));
        from = days = null;
    };
    document.addEventListener('pointerdown', e => {
        stop();
        ignoreClick = false;
        const target = e.target.closest('.dial, [data-date]'), calendar = e.target.closest('.calendar');
        if (!e.isPrimary || e.button || !target && !calendar) return;
        from = { x: e.clientX, y: e.clientY, calendar };
        if (target) timer = setTimeout(() => {
            days = new Set();
            target.dataset.date ? pick(target) : target.classList.add('held');
            app.vibrate();
        }, 450);
    });
    document.addEventListener('pointermove', e => {
        if (!from) return;
        // A finger that rested on a day and then moves up or down wants to scroll.
        if (days?.size === 1 && Math.abs(e.clientY - from.y) > 12 && Math.abs(e.clientY - from.y) > Math.abs(e.clientX - from.x)) {
            stop();
            ignoreClick = true;
        } else if (days?.size) {
            const day = dayAt(e);
            if (day) pick(day);
        } else if (!days && Math.hypot(e.clientX - from.x, e.clientY - from.y) > 10) clearTimeout(timer);
    });
    document.addEventListener('pointerup', e => {
        if (!from) return;
        const x = e.clientX - from.x, y = e.clientY - from.y, held = days, { calendar } = from;
        stop();
        lifted = performance.now();
        ignoreClick = !!held;
        if (held?.size) home.invokeMethodAsync('HeldDays', [...held]);
        else if (held) home ? home.invokeMethodAsync('HeldClock') : firstClock?.tap('rest');
        else if (calendar && Math.abs(x) > 60 && Math.abs(x) > 2 * Math.abs(y)) {
            ignoreClick = true;
            // Pulling the page aside brings the next month from the side where reading continues.
            home.invokeMethodAsync('Swiped', (x > 0) === (getComputedStyle(calendar).direction === 'rtl') ? 1 : -1);
        }
        // A swipe makes no click, so do not wait for one and swallow the next real tap.
        setTimeout(() => ignoreClick = false, 50);
    });
    document.addEventListener('pointercancel', stop);
    document.addEventListener('touchmove', e => days && e.preventDefault(), { passive: false });
    document.addEventListener('contextmenu', e => e.target.closest('.dial, .calendar') && e.preventDefault());
    document.addEventListener('click', e => {
        if (!ignoreClick) return;
        ignoreClick = false;
        e.stopPropagation();
        e.preventDefault();
    }, true);
}

const first = document.getElementById('first');
let firstClock;

// What the phone's clock shows, written as if it were UTC, because shifts are saved without a time zone.
const wallClock = () => new Date(Date.now() - new Date().getTimezoneOffset() * 60000);

// .NET needs seconds to start on a slow phone, and most openings are for one tap. So the big button is drawn from what was
// saved, and a tap on it is kept with its time, like one on the widget, until the app can save the shift.
function drawFirstClock() {
    const state = JSON.parse(app.load('payslip-state'));
    // The welcome comes before the clock, and ?do= is a tap by itself.
    if (!state?.Greeted || location.search) return;
    const say = (arabic, english) => state.English ? english : arabic;
    let working = state.WorkingSince, resting = state.RestingSince, tapped;
    const count = tap => {
        const [what, time] = tap.split(' ');
        if (what === 'shift') [working, resting] = [working ? null : time, null];
        else if (!working) resting = resting ? null : time;
    };
    app.widgetTaps().forEach(count);

    [first.lang, first.dir] = say(['ar', 'rtl'], ['en', 'ltr']);
    const circle = '<circle cx="100" cy="100" r="92" pathLength="100" />';
    first.innerHTML = `<main class="loading"><div class="clock"><button type="button" class="dial">
        <svg viewBox="0 0 200 200" aria-hidden="true">${circle + circle}</svg><bdi dir="ltr" class="time"></bdi><span></span><b class="hold"></b><b></b></button>
        <p role="status">${say('بحمّل الشهر…', 'Loading the month…')}</p></div></main>`;
    const [button, arc, time, rest, hold, action, note] = ['.dial', 'circle + circle', '.time', 'span', '.hold', '.hold + b', 'p'].map(name => first.querySelector(name));
    const draw = () => {
        const since = working ?? resting, seconds = since ? Math.max(0, Math.floor((wallClock() - new Date(since.slice(0, 19) + 'Z')) / 1000)) : 0;
        // One by one, because a finger that holds the button has put a class of its own there.
        button.classList.toggle('working', !!working);
        button.classList.toggle('resting', !working && !!resting);
        // The colors of overtime come with .NET, which knows the rules.
        arc.setAttribute('class', working ? 'normal' : 'rest');
        arc.setAttribute('stroke-dasharray', `${Math.min(100, seconds / 36 / (working ? 12 : 36))} 100`);
        const clock = new Date(seconds * 1000).toISOString();
        // The seconds have a style of their own on the app's clock.
        time.innerHTML = since ? `${Math.floor(seconds / 3600)}:${clock.slice(14, 16)}<span class="tail">${clock.slice(16, 19)}</span>` : '';
        rest.textContent = resting ? say('عطلة', 'Resting') : '';
        hold.textContent = resting ? say('خلّص عطلة', 'End my rest') : say('بلش عطلة', 'Start my rest');
        action.textContent = working ? say('خلّص شغل', 'End my day') : say('بلش شغل', 'Start my day');
    };
    clearInterval(firstClock?.ticking);
    firstClock = {
        ticking: setInterval(draw, 1000),
        tap(what) {
            // One tap only, because what it did is not saved yet. A rest cannot start during work.
            if (tapped || what === 'rest' && working) return;
            const tap = `${what} ${wallClock().toISOString().slice(0, 19)}`;
            // Fails when the phone is full, and then the button does not change.
            app.tap(tap);
            tapped = true;
            const ending = what === 'shift' ? working : resting;
            count(tap);
            draw();
            note.textContent = say('كبست الساعة', 'You tapped at') + ` ${tap.slice(-8, -3)}. ` + say('بحمّل الباقي…', 'Loading the rest…');
            app.vibrate(!!ending);
        },
    };
    button.onclick = () => firstClock.tap('shift');
    // The widget can be used while the app is still loading.
    app.backOnScreen = drawFirstClock;
    draw();
}

// A break of one frame in the start of .NET, for the page to answer a finger. Its tap comes a moment after it left.
async function pause() {
    do await new Promise(go => document.hidden ? setTimeout(go) : requestAnimationFrame(() => setTimeout(go)));
    while (from || performance.now() - lifted < 50);
}

// Shows the app that .NET drew meanwhile.
async function showApp() {
    await pause();
    clearInterval(firstClock?.ticking);
    // The button is already on the screen, so the page does not slide in.
    document.querySelector('#app main').style.animation = 'none';
    first.remove();
    if (app.widgetTaps().length) app.backOnScreen();
}

const lib = name => new URL('lib/' + name, document.baseURI).href;

async function readWords(language, image, progress) {
    const { createWorker } = await import(lib('tesseract.esm.min.js')).then(m => m.default ?? m);
    const worker = await createWorker(language, 1, {
        workerPath: lib('worker.min.js'), corePath: lib('tesseract-core-simd-lstm.wasm.js'), langPath: lib('').slice(0, -1),
        workerBlobURL: false, gzip: false, cacheMethod: 'none',
        logger: m => m.status === 'recognizing text' && progress(m.progress),
    });
    try {
        // Mode 6, one block of text, keeps each table row on one line.
        await worker.setParameters({ tessedit_pageseg_mode: '6' });
        const { data } = await worker.recognize(image, {}, { blocks: true });
        return data.blocks.flatMap(b => b.paragraphs).flatMap(p => p.lines);
    } finally {
        await worker.terminate();
    }
}

// The Hebrew model misreads most digits and the English one reads them well,
// so the words come from the first and the numbers from the second.
async function readImage(image, progress) {
    eraseTableLines(image);
    const [hebrew, english] = await Promise.all([readWords('heb', image, () => { }), readWords('eng', image, progress)]);
    const lines = hebrew.map(l => ({ ...middle(l), words: l.words.filter(w => /[\u05d0-\u05ea]/.test(w.text) && !/\d:\d\d/.test(w.text)) }));
    for (const line of english) {
        const numbers = line.words.flatMap(numbersIn).filter(w => /^[\d.,:/% -]*\d[\d.,:/% -]*$/.test(w.text));
        if (!numbers.length) continue;
        const { y, height } = middle(line);
        const same = lines.filter(l => Math.abs(l.y - y) < height / 2).sort((a, b) => Math.abs(a.y - y) - Math.abs(b.y - y))[0];
        // The English model also finds a stray 10 inside a Hebrew word such as נטו.
        if (same) same.words.push(...numbers.filter(n => !/^\d+$/.test(n.text) || !same.words.some(w => /^\D*[\u05d0-\u05ea]{2}\D*$/.test(w.text) && w.bbox.x0 < middleX(n) && middleX(n) < w.bbox.x1)));
        else lines.push({ y, height, words: numbers });
    }
    return lines.sort((a, b) => a.y - b.y).map(l => l.words.sort((a, b) => b.bbox.x0 - a.bbox.x0).map(w => w.text).join(' '));
}

// Attendance sites put a small clock beside a time and +1 after an end on the next day. The reader takes the clock for a 0
// or an o, the plus for a 4, or glues a neighbour on: ®02:37+41, 019:28, Oo1:38+1, 01:22+1017:40 and 519-12-2026.
function numbersIn(word) {
    const text = word.text.replace(/[–—]/g, '-').replace(/^\W*[Oo]+(?=\d\d:?\d\d)/, '').replace(/^\W*[Oo]+(?=\d:\d\d)/, '0');
    if (/[a-z]/i.test(text)) return [];
    const clean = text.replace(/^[^\d%-]+|[^\d%-]+$/g, '');
    const glued = clean.match(/^(\d\d:?\d\d)[^\d:-]4?10?(\d\d:?\d\d)$/);
    if (glued) return [{ ...word, text: `${glued[2]} ${glued[1]}` }];
    return [{ ...word, text: clean.replace(/^0?(\d\d:\d\d)[^\d:-]{0,2}(?:4?1)?$/, '$1').replace(/^(\d{3,5})[+#¢]4?1$/, '$1').replace(/^\d(\d\d([-/])\d\d\2\d{3,4})$/, '$1') }];
}

const middleX = ({ bbox }) => (bbox.x0 + bbox.x1) / 2;
const middle = ({ bbox }) => ({ y: (bbox.y0 + bbox.y1) / 2, height: bbox.y1 - bbox.y0 });

// The reader takes the lines of a table for letters and loses the rows, so paint them over. A line is long, thin
// and darker than the paper on both sides of it. Letters have gaps between them, so they never get that long.
function eraseTableLines(canvas) {
    const draw = canvas.getContext('2d'), picture = draw.getImageData(0, 0, canvas.width, canvas.height);
    const { data, width, height } = picture, light = new Uint8Array(width * height), side = 7, long = 90;
    for (let i = 0; i < light.length; i++) light[i] = (data[i * 4] + data[i * 4 + 1] + data[i * 4 + 2]) / 3;
    const erase = (along, across, step, over) => {
        for (let a = side; a < across - side; a++)
            for (let b = 0, from = 0; b <= along; b++) {
                const at = a * over + b * step, paper = b < along && Math.min(light[at - side * over], light[at + side * over]);
                if (b < along && light[at] < paper - 20) continue;
                if (b - from >= long)
                    for (let i = from; i < b; i++)
                        // The edges of a line are blurred, so its neighbours go too.
                        for (let n = -2; n <= 2; n++) {
                            const spot = a * over + i * step;
                            data.fill(Math.min(light[spot - side * over], light[spot + side * over]), (spot + n * over) * 4, (spot + n * over) * 4 + 3);
                        }
                from = b + 1;
            }
    };
    erase(width, height, 1, width);
    erase(height, width, width, 1);
    draw.putImageData(picture, 0, 0);
}

async function photoToCanvas(file) {
    const photo = await createImageBitmap(file);
    // Small text needs about 2000 pixels across; more only makes it slower. Browsers refuse a canvas that is much longer than this.
    const scale = Math.min(3, 2000 / Math.min(photo.width, photo.height), 20000 / Math.max(photo.width, photo.height));
    const canvas = Object.assign(document.createElement('canvas'), { width: photo.width * scale, height: photo.height * scale });
    const draw = canvas.getContext('2d');
    draw.filter = 'grayscale(1) contrast(1.3)';
    draw.drawImage(photo, 0, 0, canvas.width, canvas.height);
    return canvas;
}

async function readPdf(file, password, progress) {
    const pdf = await import(lib('pdf.min.mjs'));
    pdf.GlobalWorkerOptions.workerSrc = lib('pdf.worker.min.mjs');
    const doc = await pdf.getDocument({ data: await file.arrayBuffer(), password: password || undefined, isEvalSupported: false }).promise;
    const lines = [];
    try {
        for (let n = 1; n <= Math.min(doc.numPages, 4); n++) {
            const page = await doc.getPage(n);
            const items = (await page.getTextContent()).items.filter(i => i.str?.trim()).slice(0, 10000);
            if (items.length > 10) {
                lines.push(...rows(items));
                continue;
            }
            const { width, height } = page.getViewport({ scale: 1 }), viewport = page.getViewport({ scale: Math.min(2.5, 5000 / Math.max(width, height)) });
            const canvas = Object.assign(document.createElement('canvas'), { width: viewport.width, height: viewport.height });
            await page.render({ canvas, canvasContext: canvas.getContext('2d'), viewport }).promise;
            lines.push(...await readImage(canvas, progress));
        }
    } finally {
        await doc.loadingTask.destroy();
    }
    return lines;
}

// A PDF holds loose pieces of text: join the ones at the same height, right to left.
function rows(items) {
    const found = [];
    for (const item of items) {
        const [x, y] = item.transform.slice(4), row = found.find(r => Math.abs(r.y - y) < 3);
        if (row) row.items.push({ x, text: item.str });
        else found.push({ y, items: [{ x, text: item.str }] });
    }
    return found.sort((a, b) => b.y - a.y).map(r => r.items.sort((a, b) => b.x - a.x).map(i => i.text).join(' '));
}

// window.Android exists only inside the Android app, see src/Payslip.Android.
window.app = {
    isNative: () => !!window.Android,
    pause,
    offset: time => (time ? new Date(time) : new Date()).getTimezoneOffset(),
    // The Android app keeps its own copy, because the page's storage can reach the disk a few seconds late.
    load: key => window.Android?.load() ?? localStorage.getItem(key),
    store(key, json) {
        window.Android?.store(json);
        try {
            localStorage.setItem(key, json);
        } catch (e) {
            if (!window.Android) throw e;
        }
    },
    // "Delete all data" means this too: whatever else is kept here, such as data that could not be read, and the last photo.
    forget() {
        for (const key of Object.keys(localStorage)) if (key.startsWith('payslip-') && key !== 'payslip-state') localStorage.removeItem(key);
        window.Android?.forgetPhoto?.();
    },
    // A message behind the open day was not read yet, and one under a finger is about to be undone.
    messageWaits: () => !!document.querySelector('dialog[open], .toast:active'),
    addWidget: () => window.Android.addWidget(),
    noWidget: () => window.Android?.hasWidget?.() === false,
    // Taps that are not saved yet: on the widget, or on the big button before .NET was ready.
    widgetTaps: () => (window.Android?.taps() ?? localStorage.getItem('payslip-taps') ?? '').split('\n').filter(Boolean),
    widgetTapSaved: () => window.Android ? window.Android.tapSaved() : localStorage.setItem('payslip-taps', app.widgetTaps().slice(1).join('\n')),
    tap: tap => window.Android ? window.Android.tap(tap.split(' ')[0]) : localStorage.setItem('payslip-taps', [...app.widgetTaps(), tap].join('\n')),
    showOnWidget: (working, resting, english, last) => window.Android?.show(working, resting, english, last),
    ready(dotnet) {
        home = dotnet;
        app.backOnScreen = () => home.invokeMethodAsync('BackOnScreen');
        // Typing replaces the old number instead of adding to it.
        document.addEventListener('focusin', e => e.target.type === 'number' && e.target.select());
        // A number that is still being typed counts, even if the app is closed now.
        document.addEventListener('visibilitychange', () => document.hidden && document.activeElement?.blur());
        // Another tab saved something, and this one must not write its older copy over it.
        addEventListener('storage', e => e.key === 'payslip-state' && location.reload());
        makeDraggable(bubble());
        showBubble();
        showApp();
    },
    openSheet(sheet, month) {
        // The Back button, Escape and a tap outside all close the day the same way: it is saved first.
        // Leaving the field first hands over what was typed in it.
        const close = e => { e.preventDefault(); document.activeElement?.blur(); month.invokeMethodAsync('Close'); };
        sheet.oncancel = close;
        sheet.onclick = e => { if (e.target === sheet) close(e); };
        sheet.onclose = () => { if (sheet.dataset.open) sheet.showModal(); };
        // A button that opens a form goes away with the tap, and a screen reader would lose its place.
        sheet.watch ??= new MutationObserver(() => sheet.open && document.activeElement === document.body && sheet.focus({ preventScroll: true }));
        sheet.watch.observe(sheet, { childList: true, subtree: true });
        sheet.dataset.open = '1';
        if (!sheet.open) sheet.showModal();
    },
    /** Puts privacy.html or licenses.html in a sheet, in the app's language. With no internet, the sheet keeps saying so. */
    async showPage(place, page, language) {
        const html = await fetch(page).then(r => r.ok ? r.text() : '', () => '');
        const articles = [...new DOMParser().parseFromString(html, 'text/html').querySelectorAll('article')];
        const article = articles.find(a => a.lang === language) ?? articles[0];
        if (article) place.replaceChildren(article);
    },
    async closeSheet(sheet) {
        delete sheet.dataset.open;
        sheet.classList.add('closing');
        await Promise.allSettled(sheet.getAnimations().map(a => a.finished));
        sheet.close();
        sheet.classList.remove('closing');
    },
    /** Called by the phone's Back button. True when it only went one step back inside the app. */
    back() {
        const sheet = document.querySelector('dialog[open]');
        if (sheet) return sheet.dispatchEvent(new Event('cancel', { cancelable: true })), true;
        const before = document.querySelector('#language, nav button:first-child:not([aria-current])');
        before?.click();
        return !!before;
    },
    /** Cleans the address. True in the installed app, the only one that has home screen buttons. */
    forgetQuery() {
        history.replaceState(null, '', location.pathname);
        return installed;
    },
    /** Once for a start, twice for an end. */
    vibrate(ending) {
        navigator.vibrate?.(ending ? [40, 90, 40] : 40);
    },
    async install() {
        if (installed) return 'installed';
        if (!installPrompt) return /iPhone|iPad/.test(navigator.userAgent) ? 'iphone' : 'manual';
        installPrompt.prompt();
        const { outcome } = await installPrompt.userChoice;
        installPrompt = undefined;
        showBubble();
        return outcome === 'accepted' ? 'installed' : 'dismissed';
    },
    download(name, text) {
        if (window.Android) return window.Android.save(name, text);
        const url = URL.createObjectURL(new Blob([text], { type: 'application/json' }));
        const link = Object.assign(document.createElement('a'), { href: url, download: name });
        link.click();
        setTimeout(() => URL.revokeObjectURL(url), 10000);
    },
    /** The phone's own share menu, or a copy where there is none. */
    async share(text) {
        if (window.Android) return window.Android.share(text), 'shared';
        try {
            if (navigator.share) return await navigator.share({ text }), 'shared';
            return await navigator.clipboard.writeText(text), 'copied';
        } catch (e) {
            return e.name === 'AbortError' ? 'cancelled' : 'failed';
        }
    },
    /** Returns the text lines of the chosen photo or PDF. Everything runs on this phone. */
    async read(input, password, dotnet) {
        const file = input.files[0];
        if (!file) return { problem: 'empty' };
        const progress = p => dotnet.invokeMethodAsync('ReadProgress', Math.round(p * 100));
        const isPdf = file.type === 'application/pdf' || file.name.toLowerCase().endsWith('.pdf');
        try {
            const lines = isPdf ? await readPdf(file, password, progress) : await readImage(await photoToCanvas(file), progress);
            // More than four full pages hold. Only a file made to freeze the app has more text, or longer lines.
            return { lines: lines.join('\n').slice(0, 40000).split('\n').map(l => l.slice(0, 300)) };
        } catch (e) {
            console.info('Could not read the file:', e?.message);
            if (e?.name === 'PasswordException') return { problem: 'password' };
            // A phone can have a network and still no internet, so ask for a file of the reader itself.
            const reader = await fetch(lib(isPdf ? 'pdf.worker.min.mjs' : 'heb.traineddata')).then(r => r.ok, () => false);
            return { problem: reader ? 'unreadable' : 'offline' };
        } finally {
            window.Android?.forgetPhoto?.();
        }
    },
};

listenForTouch();
try {
    drawFirstClock();
} catch {
    // Damaged data, or a browser that blocks saving. Both are told later.
}
// Android shows its start picture until this is on the screen. In another font the button has another size.
document.fonts.ready.then(() => window.Android?.drawn?.());
