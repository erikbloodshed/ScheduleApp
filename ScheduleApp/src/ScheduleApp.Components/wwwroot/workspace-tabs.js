// The window's tabs' keys, from anywhere, a field included: Ctrl+Tab and Ctrl+Shift+Tab go to the next one and the one before, and
// Ctrl+W closes the one showing. Alt+Left and Alt+Right, a mouse's Back and Forward buttons, and the Vim keys' H and L
// (window.tinapayanHistory) go through what the one showing has shown, from under the Menu too. Under a dialog, and the first three
// under the Menu or what the Vim keys lay over the page (the cheat sheet, the command line), they do nothing. On the window, so
// before the Vim keys. Returns an object whose dispose() stops them.
export function watchTabKeys(dotNet) {
    const stopping = new AbortController();
    const pause = ms => new Promise(done => setTimeout(done, ms));
    const dialog = () => document.querySelector(".e-dialog.e-popup-open");
    const coveringTabs = () => dialog() ?? document.querySelector(".main-menu, .vim-layer:not(.vim-flash)");
    const hasCursor = () => (document.activeElement ?? document.body) !== document.body;

    // Each press waits for the one before it to have got where it goes: the next is from there.
    let last = Promise.resolve();
    let waiting = 0;

    const step = "StepHistoryFromKeyAsync";
    const press = async (method, ...args) => {
        const covering = method === step ? dialog : coveringTabs;
        if (stopping.signal.aborted || covering()) {
            return;
        }

        // The field with the cursor is left first, as a click on a tab leaves it, so what's half typed is kept: a picker tells the
        // app what was typed into it only a moment after (as app.js's Ctrl+S).
        const restore = hasCursor() ? window.tinapayanVim.holdCursor() : null;
        if (restore) {
            document.activeElement.blur();
            await pause(100);
        }

        // Leaving the field may have asked something: the key is dropped, and the cursor is the question's.
        const isDone = !stopping.signal.aborted && !covering() && await dotNet.invokeMethodAsync(method, ...args);
        if (isDone || !restore) {
            return;
        }

        // The same tab still shows (the only one, or Cancel): the cursor goes back, once the question answered has let go of it.
        for (let i = 0; i < 20 && (dialog() || document.activeElement?.closest(".e-dialog")); i++) {
            await pause(50);
        }
        const putBack = () => {
            if (!covering() && !hasCursor()) {
                restore();
            }
        };
        putBack();

        // A question answered takes the cursor from whatever has it as it fades out, twice (Syncfusion's dialog, some 400 ms after the
        // answer): put back each time, unless the user has clicked somewhere meanwhile.
        const watching = new AbortController();
        const options = { capture: true, signal: watching.signal };
        window.addEventListener("pointerdown", () => watching.abort(), options);
        window.addEventListener("focusout", () => setTimeout(() => {
            if (!watching.signal.aborted) {
                putBack();
            }
        }), options);
        setTimeout(() => watching.abort(), 1000);
    };

    const pressInTurn = (method, ...args) => {
        waiting++;
        last = last.then(() => press(method, ...args))
            .catch(error => console.error("The tabs weren't told.", error))
            .finally(() => { waiting--; });
    };

    const goThrough = by => {
        if (!dialog()) {
            pressInTurn(step, by);
        }
    };
    const through = { back: () => goThrough(-1), forward: () => goThrough(1) };
    window.tinapayanHistory = through;
    const buttons = { 3: -1, 4: 1 };
    window.addEventListener("mouseup", e => {
        if (buttons[e.button]) {
            e.preventDefault();
            goThrough(buttons[e.button]);
        }
    }, { capture: true, signal: stopping.signal });

    const keys = { ArrowLeft: -1, ArrowRight: 1 };
    window.addEventListener("keydown", e => {
        if (e.altKey && !e.ctrlKey && !e.metaKey && !e.shiftKey && keys[e.key]) {
            e.preventDefault();
            e.stopPropagation();
            if (!(e.repeat && waiting > 0)) {
                goThrough(keys[e.key]);
            }
            return;
        }

        const closes = e.key?.toLowerCase() === "w" && !e.shiftKey;
        if (!e.ctrlKey || e.altKey || e.metaKey || !(closes || e.key === "Tab")) {
            // Until a press is done, what's typed has no field to go to, and the Vim keys would take it for commands.
            if (waiting > 0 && !e.ctrlKey && !e.altKey && !e.metaKey && !hasCursor() && !coveringTabs()) {
                e.preventDefault();
                e.stopImmediatePropagation();
            }
            return;
        }

        e.preventDefault();
        e.stopPropagation();
        if (coveringTabs() || (e.repeat && (closes || waiting > 0))) {
            return;
        }

        if (closes) {
            pressInTurn("CloseFromKeyAsync");
        } else {
            pressInTurn("StepFromKeyAsync", e.shiftKey ? -1 : 1);
        }
    }, { capture: true, signal: stopping.signal });
    return {
        dispose: () => {
            stopping.abort();
            if (window.tinapayanHistory === through) {
                delete window.tinapayanHistory;
            }
        },
    };
}

// The window's tabs (Layout/WorkspaceTabs.razor), when there are more than fit: the two buttons after them scroll them sideways, four
// fifths of what shows at a press, and so does the wheel, as they show no scroll bar. The buttons show only then, the one with nothing
// further its way greyed out, and leave the cursor in its field. As the room for the tabs changes, the one showing is kept in view.
// All of it goes with the strip.
export function scrollTabs(strip) {
    const view = strip.querySelector(".workspace-tabs-view");
    const row = view.firstElementChild;
    const buttons = strip.querySelector(".workspace-tabs-scroll");
    const [left, right] = buttons.children;
    const add = strip.querySelector(".workspace-new-tab");

    // Where a press is scrolling to: one more before it's there goes on from that.
    let goal = null;
    const scroll = by => {
        const furthest = view.scrollWidth - view.clientWidth;
        goal = Math.min(Math.max((goal ?? view.scrollLeft) + by * 0.8 * view.clientWidth, 0), furthest);
        view.scrollTo({ left: goal, behavior: "smooth" });
    };
    left.addEventListener("click", () => scroll(-1));
    right.addEventListener("click", () => scroll(1));
    buttons.addEventListener("mousedown", e => e.preventDefault());
    view.addEventListener("scrollend", () => { goal = null; });
    strip.addEventListener("wheel", e => {
        if (e.deltaY !== 0 && view.scrollWidth > view.clientWidth) {
            view.scrollLeft += e.deltaY;
            e.preventDefault();
        }
    }, { passive: false });

    const greyOut = () => {
        left.disabled = view.scrollLeft < 1;
        right.disabled = view.scrollLeft > view.scrollWidth - view.clientWidth - 1;
    };
    view.addEventListener("scroll", greyOut, { passive: true });

    let room = 0;
    const sizes = new ResizeObserver(() => {
        // Against the room there is without them, or they'd be what they're needed for.
        buttons.hidden = row.offsetWidth <= strip.clientWidth - add.offsetWidth;
        if (view.clientWidth !== room) {
            room = view.clientWidth;
            row.querySelector(".active")?.scrollIntoView({ block: "nearest", inline: "nearest" });
        }
        greyOut();
    });
    sizes.observe(strip);
    sizes.observe(row);
}
