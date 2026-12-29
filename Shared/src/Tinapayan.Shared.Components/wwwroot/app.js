// Small browser helpers the Blazor components call through JS interop (window.tinapayan).

// A number box's text, and a picker's (or its look-alike's, PickField's Deferred), is selected as it takes the cursor, so
// what's typed replaces it: without it a picker's typing is added to the
// name it holds, and matches nothing.
// Done here, in the browser, so it's in place before the first key: the server can't be asked in time. A click puts the
// caret where it lands after focus arrives, so when the cursor came in by that click, the selection is made again once
// the click is over. Only then: a box the cursor came into by Tab (or the Vim keys) is clicked in to put the caret
// somewhere, and selecting it all then had the next key replace the whole number.
let pressedOn = null;

// When the mouse was last pressed anywhere in the page: a list's name box (TreeNameBox) tells the cursor taken by a click
// of the user's from one taken by a drop-down or dialog closing, which presses nothing.
let lastPressedAt = -1;
document.addEventListener("pointerdown", e => { pressedOn = e.target; lastPressedAt = performance.now(); }, true);
document.addEventListener("pointerup", () => { pressedOn = null; }, true);
document.addEventListener("pointercancel", () => { pressedOn = null; }, true);
document.addEventListener("focusin", e => {
    const input = e.target;
    if (input instanceof HTMLInputElement && !input.readOnly && (input.closest(".number-field, .deferred-pick") || input.classList.contains("e-combobox"))) {
        input.select();
        if (pressedOn instanceof Node && input.contains(pressedOn)) {
            input.addEventListener("mouseup", () => input.select(), { once: true });
        }
    }
});

// A picker's list (PickField) shows as soon as it's made. Syncfusion's script keeps it unseen until a 100 ms fade it never
// shows is over, so the first letter typed into a picker showed what it found some 150 ms after the key. A picker's list
// takes the way Syncfusion's own animationMode "Disable" takes, begun and ended at once, placed as ever; that setting itself
// would take the animation from everything else too. Set as the cursor first goes into something, when Syncfusion's scripts
// are in: they come after this one. Without the function (an upgrade that moves it), the list only shows as late as before.
const showPickListsAtOnce = () => {
    const animation = window.sf?.base?.Animation;
    if (!animation) {
        return;
    }
    document.removeEventListener("focusin", showPickListsAtOnce, true);
    const animate = animation.delayAnimation;
    if (typeof animate !== "function") {
        return;
    }
    animation.delayAnimation = function (options) {
        if (options.name === "FadeIn" && options.element?.matches?.(".e-ddl.e-popup.field")) {
            options.begin?.call(this, options);
            options.end?.call(this, options);
        } else {
            animate.call(this, options);
        }
    };
};
document.addEventListener("focusin", showPickListsAtOnce, true);

// A number box (NumberField) takes only what makes a number: digits, commas between thousands, one point where it holds
// decimals (not a count's, data-whole), and a minus first where the number may go below zero (data-signed). A letter or
// symbol typed is refused before it shows, as is a second point. A paste or a drop goes in at the caret only when it's
// one number, a currency sign and spaces around it aside ("₱1,250.00" puts in 1,250.00), and one the box takes there;
// anything else is refused whole, since joining the digits of "1/2" or "3 x 250 g" would put in a number nobody typed (12,
// 3250). Done here, before the character lands: the server hears of a key only once the box shows it. Deleting, the shortcuts and the Vim keys' sum (Ctrl+R =, which puts its answer in
// with setRangeText) aren't typing, so none of them comes through here. An IME's text can't be refused as it's composed;
// the box drops what it can't read when it's left, as it always has.
const numberBox = target =>
    target instanceof HTMLInputElement && !target.readOnly && target.closest(".number-field") ? target : null;

const isNumberShaped = (input, text) => (input.dataset.whole
    ? (input.dataset.signed ? /^-?[\d,]*$/ : /^[\d,]*$/)
    : (input.dataset.signed ? /^-?[\d,]*\.?\d*$/ : /^[\d,]*\.?\d*$/)).test(text);

// The box's text with `text` in place of what's selected, or at the caret.
const withTyped = (input, text) => {
    const start = input.selectionStart ?? input.value.length;
    const end = input.selectionEnd ?? start;
    return input.value.slice(0, start) + text + input.value.slice(end);
};

document.addEventListener("beforeinput", e => {
    const input = numberBox(e.target);
    if (!input || !e.inputType.startsWith("insert") || e.inputType === "insertFromPaste" || e.inputType === "insertCompositionText") {
        return;
    }
    // A drop is the drop handler's below, which puts it in at the caret: one that gets past it lands where the pointer
    // is, which can't be checked here, so it's refused.
    if (e.inputType === "insertFromDrop" || !isNumberShaped(input, withTyped(input, e.data ?? ""))) {
        e.preventDefault();
    }
}, true);

// The one number in pasted or dropped text, with a currency sign and spaces around it, and a minus before or after the
// sign, left out ("₱1,250.00", "-₱5", " 3.5 "); null when it holds anything else ("1/2", "12.50 (3 pcs)", "3 x 250 g",
// "10-12"), or no digit. A minus is kept, so a negative number where none can go is refused rather than made positive.
const oneNumberIn = text => {
    const match = /^\s*(-?)\s*[₱$€]?\s*(-?)\s*([\d,]*\.?\d*)\s*$/.exec(text);
    if (!match || !/\d/.test(match[3]) || (match[1] && match[2])) {
        return null;
    }

    return match[1] + match[2] + match[3];
};

// Puts what was pasted or dropped in at the caret, in place of what's selected, if it's one number the box takes there.
const putNumber = (input, text) => {
    const number = oneNumberIn(text);
    if (number !== null && isNumberShaped(input, withTyped(input, number))) {
        const start = input.selectionStart ?? input.value.length;
        input.setRangeText(number, start, input.selectionEnd ?? start, "end");
        input.dispatchEvent(new Event("input", { bubbles: true }));
    }
};

document.addEventListener("paste", e => {
    const input = numberBox(e.target);
    if (input) {
        e.preventDefault();
        putNumber(input, e.clipboardData?.getData("text/plain") ?? "");
    }
}, true);

// A drop goes in as a paste does, at the caret: where the pointer lets go of it can't be read before it lands, and the
// text it would make there is what has to be checked (a drop of "5.5" into "1.25" made "1.255.5").
document.addEventListener("drop", e => {
    const input = numberBox(e.target);
    if (input) {
        e.preventDefault();
        input.focus();
        putNumber(input, e.dataTransfer?.getData("text/plain") ?? "");
    }
}, true);

// A click on a closed row of a table typed into (LineGrid's add rows under the first, and the first while it waits on the
// line above: inert, so the click lands on the table, not the row): the cursor goes to the first field of the row typing
// goes to next, marked next-input, as no row can be passed by (inFlow's way). Left to itself the click did nothing.
document.addEventListener("mousedown", e => {
    const grid = e.button === 0 && e.target instanceof Element ? e.target.closest(".line-grid.typed-into") : null;
    const onClosedRow = grid !== null && [...(grid.tBodies[0]?.rows ?? [])].some(row => {
        const box = row.getBoundingClientRect();
        return row.inert && e.clientY >= box.top && e.clientY < box.bottom && e.clientX >= box.left && e.clientX < box.right;
    });
    const next = onClosedRow ? grid.tBodies[0].querySelector(":scope > tr.next-input") : null;
    const field = next ? [...next.querySelectorAll("td input, td textarea, td select")]
        .find(f => !f.disabled && !f.readOnly && f.type !== "hidden" && f.getClientRects().length > 0) : null;
    if (field) {
        e.preventDefault();
        field.focus();
    }
}, true);

// A click with Shift, in a table where several rows can be picked (LineGrid's SelectedItems), picks every row from the last one
// clicked: left to itself, the browser would also select the text from there. The row takes the cursor as on any click.
document.addEventListener("mousedown", e => {
    const row = e.button === 0 && e.shiftKey && e.target instanceof Element ? e.target.closest(".line-grid.picks-several > tbody > tr") : null;
    if (row) {
        e.preventDefault();
        row.focus({ preventScroll: true });
    }
}, true);

// A list of ticks open over the page (LineFilter, LineColumnsList): Down and Up move through its boxes, and Escape closes it.
// The browser closes it itself on a hand's Escape, not on the one the Vim keys press. Heard before anything around the list
// does, or a dialog there would close on that Escape too.
document.addEventListener("keydown", e => {
    const list = e.target.closest?.(".open-list:popover-open");
    if (!list || !["Escape", "ArrowDown", "ArrowUp"].includes(e.key)) {
        return;
    }
    if (e.key === "Escape") {
        list.hidePopover();
    } else {
        const stops = [...list.querySelectorAll("input")];
        stops[stops.indexOf(e.target) + (e.key === "ArrowDown" ? 1 : -1)]?.focus();
    }
    e.preventDefault();
    e.stopPropagation();
}, true);

// A MenuButton's list (Shared/MenuButton.razor), its own buttons in Syncfusion's dropdown: Syncfusion moves through only
// the items it draws itself, and closes the list on Tab, so a list opened by Enter had no way to its buttons. Down, Up,
// Home and End move the cursor among them, from the list or from its button as Enter leaves it (the button names its open
// list by aria-owns), or from one of them, Down and Up going round; Enter or Space presses the one with the cursor, as on
// any button, and Escape closes the list (Syncfusion's).
document.addEventListener("keydown", e => {
    if (!["ArrowDown", "ArrowUp", "Home", "End"].includes(e.key) || e.ctrlKey || e.altKey || e.metaKey || e.shiftKey) {
        return;
    }
    const owned = e.target.matches?.(".e-dropdown-btn[aria-expanded='true']") ? document.getElementById(e.target.getAttribute("aria-owns")) : null;
    const list = owned?.matches(".e-dropdown-popup.e-popup-open") ? owned : e.target.closest?.(".e-dropdown-popup.e-popup-open");
    const buttons = [...(list?.querySelectorAll(".drop-down-items button:not(:disabled)") ?? [])];
    if (buttons.length === 0) {
        return;
    }
    const at = buttons.indexOf(e.target);
    const down = e.key === "ArrowDown";
    const next = e.key === "Home" ? 0
        : e.key === "End" ? buttons.length - 1
        : at < 0 ? (down ? 0 : buttons.length - 1)
        : (at + (down ? 1 : -1) + buttons.length) % buttons.length;
    buttons[next].focus();
    e.preventDefault();
    e.stopPropagation();
}, true);

// Ctrl+S (and a Mac's Cmd+S) presses the Save on show (SaveButton), wherever the cursor is. The browser's own, which saves
// the page as a file, never comes up, Save or no Save. The Saves on the screen, by the class each is found by.
const saveButtons = new Map();

// The top dialog while one is open: the key is for what's in it, never for the screen under it. Null while there's none.
const topDialog = () => [...document.querySelectorAll(".e-dialog.e-popup-open")].at(-1) ?? null;

// The Saves a press of the key is still at: another press waits for none of them, it's dropped.
const savesUnderWay = new Set();

// The Save the key presses: the one whose row or card the cursor is in, where the Save is only that row's or card's
// (SaveButton's For), or else the screen's.
const saveButtonFor = (dialog, cursor) => {
    const shown = [...(dialog ?? document).querySelectorAll("button.save-key")].filter(button => button.getClientRects().length > 0);
    const placeOf = button => button.classList.contains("saves-row") ? button.closest("tr")
        : button.classList.contains("saves-card") ? button.closest(".card") : null;
    return shown.find(button => placeOf(button)?.contains(cursor)) ?? shown.find(button => placeOf(button) === null);
};

document.addEventListener("keydown", e => {
    const isMac = /Mac|iPhone|iPad/.test(navigator.userAgentData?.platform || navigator.platform || "");
    const shortcut = e.ctrlKey !== e.metaKey && (e.ctrlKey || isMac);
    if (!shortcut || e.altKey || e.shiftKey || e.key.toLowerCase() !== "s") {
        return;
    }
    e.preventDefault();
    const active = document.activeElement;
    const dialog = topDialog();
    const button = saveButtonFor(dialog, active);
    const key = button && [...button.classList].find(name => saveButtons.has(name));
    if (e.repeat || !key || savesUnderWay.has(key)) {
        return;
    }
    const dotNet = saveButtons.get(key);
    savesUnderWay.add(key);

    // The field with the cursor is left first, as a click on Save leaves it, so what's half typed is saved too. A picker
    // tells the app what was typed into it only a moment after it's left: a click is that long, and so is the wait here.
    const restore = window.tinapayanVim.holdCursor();
    const inField = active instanceof HTMLElement && active !== document.body;
    if (inField) {
        active.blur();
    }

    // Until the cursor is back, what's typed has no field to go to, and the Vim keys would take it for commands.
    const dropKeys = typed => {
        if (inField && !typed.ctrlKey && !typed.altKey && !typed.metaKey && topDialog() === dialog && document.activeElement === document.body) {
            typed.preventDefault();
            typed.stopImmediatePropagation();
        }
    };
    window.addEventListener("keydown", dropKeys, true);
    const finish = () => {
        window.removeEventListener("keydown", dropKeys, true);
        savesUnderWay.delete(key);
    };
    setTimeout(() => {
        // Leaving the field asked something, or took the Save away: there's nothing to press until that's answered.
        if (topDialog() !== dialog || !button.isConnected) {
            finish();
            return;
        }
        dotNet.invokeMethodAsync("SaveFromKeyAsync")
            .catch(error => console.error("Save didn't go through.", error))
            .finally(() => {
                // Unless the user, or what the save opened, has put the cursor somewhere meanwhile.
                const putBack = () => {
                    if (topDialog() === dialog && (document.activeElement ?? document.body) === document.body) {
                        restore();
                    }
                };
                putBack();
                finish();

                // A table drawing its saved lines afresh a moment later takes the cursor's box with it: put back once more.
                let box = document.activeElement;
                const redraws = new MutationObserver(() => {
                    if (box && !box.isConnected) {
                        putBack();
                        box = document.activeElement;
                    }
                });
                redraws.observe(document.body, { childList: true, subtree: true });
                setTimeout(() => redraws.disconnect(), 500);
            });
    }, inField ? 100 : 0);
});

// The pane a drag scrolls: the nearest element from `from` up that scrolls up and down and has more than it shows.
const scrollingPane = from => {
    for (let at = from; at && at !== document.body; at = at.parentElement) {
        const overflow = getComputedStyle(at).overflowY;
        if ((overflow === "auto" || overflow === "scroll") && at.scrollHeight > at.clientHeight) {
            return at;
        }
    }
    return null;
};

// Where a flat list's rows are (the RowHeight of a FolderTree, or of a LineGrid, whose tbody is the tree here): the pane that
// scrolls them, the tree itself or one it's in; where the first row starts in it, which the tree's first element does, the
// space above the rows drawn; and what the pane keeps clear at its top and bottom (scroll-padding), a heading's room. Null
// when nothing scrolls it, or the tree has gone.
const rowsIn = tree => {
    let pane = tree;
    while (pane && !/auto|scroll/.test(getComputedStyle(pane).overflowY)) {
        pane = pane.parentElement;
    }
    const space = tree?.firstElementChild;
    if (!pane || !space) {
        return null;
    }
    const style = getComputedStyle(pane);
    return {
        pane,
        start: space.getBoundingClientRect().top - pane.getBoundingClientRect().top - pane.clientTop + pane.scrollTop,
        above: parseFloat(style.scrollPaddingTop) || 0,
        below: parseFloat(style.scrollPaddingBottom) || 0,
    };
};

// A drag's scrolling, one animation frame at a time, for watchLineDrag and watchTreeDrag: with the pointer within 32
// pixels of its pane's top or bottom (drag.pane, drag.y), the pane scrolls that way, faster the nearer the edge, and while
// it moves, moved() tells what's under the pointer now and the next frame is asked for (drag.frame, 0 when none is).
// currentDrag() is the drag going on.
const dragScrolling = (currentDrag, moved) => {
    const edge = 32;
    const scroll = () => {
        const drag = currentDrag();
        drag.frame = 0;
        const pane = drag.pane;
        if (!pane) {
            return;
        }
        const box = pane.getBoundingClientRect();
        const step = drag.y < box.top + edge ? -Math.ceil((box.top + edge - drag.y) / 4)
            : drag.y > box.bottom - edge ? Math.ceil((drag.y - box.bottom + edge) / 4) : 0;
        if (step !== 0) {
            const before = pane.scrollTop;
            pane.scrollTop += step;
            if (pane.scrollTop !== before) {
                moved();
                drag.frame = requestAnimationFrame(scroll);
            }
        }
    };
    return scroll;
};

// A printout's pages (Printing/PrintDocument.razor), worked out each time it's drawn, so the preview shows them, and again
// as it's printed, by Print or by Export to PDF. A page number is known only in the margins, so the browser can't write
// on a page where a table goes on: the pages are broken here instead. Each part that starts a page (.print-sheet) is
// filled from the heights of its rows, headings and notes as the screen lays them out, at the page's width, by
// print.css's rules: a row whole, a heading with what follows it, the costing (.print-keep) whole if it fits on a page,
// a table's totals with its last row, and never its first row alone. Then, at each page after a part's first:
//   - a break before its first row or heading, so the browser breaks there too (data-page-break);
//   - the part's name at its top, "Asado Roll 60g (continued)", with the table's section when one goes on, "Asado Roll
//     60g · Filling (continued)", then that table's column headings again (the browser's own repeat of them is turned off,
//     as it would come above the name);
//   - "Continued on page 3" under the last row of a table that goes on.
// A set's contents gets the page each product starts on. On the screen each page after the first starts under a dashed
// line saying its number. The pages are Settings → Printing's paper less its margins, whose height PrintDocument gives the
// document (data-page-height, in millimetres); printed at another size or scale, they break where the browser does too,
// and the page numbers they name may be off.
const printMillimetre = 96 / 25.4;
const printPage = {
    height: 267 * printMillimetre,      // A4 less normal margins, for a document that doesn't say
    slack: 3 * printMillimetre,         // what the printed layout may differ from the screen's by
    continued: 7 * printMillimetre,     // a "Continued on page" row
    runningHead: 8 * printMillimetre,   // the part's name at the top of a page after its first
};

// What a printout's part is laid out in, top to bottom: each heading, note, row of figures and table row, with where it
// is from the top of the part.
const printBoxes = sheet => {
    const origin = sheet.getBoundingClientRect().top + parseFloat(getComputedStyle(sheet).paddingTop);
    const boxes = [];
    for (const element of sheet.querySelectorAll("h1, h2, h3, p, .print-figures, tbody > tr, tfoot > tr")) {
        const rect = element.getBoundingClientRect();
        if (rect.height === 0) {
            continue;
        }
        const row = element.tagName === "TR";
        const table = row ? element.closest("table") : null;
        const firstRow = row && table.tBodies[0]?.rows[0] === element;
        boxes.push({
            element, row, table, firstRow,
            foot: row && element.parentElement.tagName === "TFOOT",
            heading: /^H[23]$/.test(element.tagName),
            keep: element.closest(".print-keep"),
            // A table's first row starts a page with the table's heading above it.
            top: (firstRow ? table.getBoundingClientRect().top : rect.top) - origin
                - (row ? 0 : parseFloat(getComputedStyle(element).marginTop)),
            bottom: rect.bottom - origin,
            header: row ? table.tHead?.getBoundingClientRect().height ?? 0 : 0,
        });
    }
    return boxes;
};

// Where each page of a part starts, as the index of its first box.
const printPageStarts = (boxes, height) => {
    const limit = height - printPage.slack;
    const starts = [0];
    // The first page from the top of the part, the shop's heading (not a box) included.
    let first = 0, top = 0, header = 0;
    const fits = bottom => bottom - top + header <= limit;
    const startPage = at => {
        starts.push(at);
        first = at;
        top = boxes[at].top;
        header = printPage.runningHead + (boxes[at].row && !boxes[at].firstRow ? boxes[at].header : 0);
    };
    const sameTable = (at, before) => boxes[at].row && boxes[before].row && boxes[at].table === boxes[before].table;
    for (let at = 0; at < boxes.length; at++) {
        const box = boxes[at];
        if (box.keep && (at === 0 || boxes[at - 1].keep !== box.keep)) {
            let last = at;
            while (last + 1 < boxes.length && boxes[last + 1].keep === box.keep) {
                last++;
            }
            if (fits(boxes[last].bottom)) {
                at = last;
                continue;
            }
            if (at > first && boxes[last].bottom - box.top + printPage.runningHead <= limit) {
                startPage(at);
                at = last;
                continue;
            }
        }
        if (at === first || fits(box.bottom)) {
            continue;
        }
        let start = at;
        while (start - 1 > first && boxes[start].foot && sameTable(start, start - 1)) {
            start--;
        }
        while (start - 1 > first && !boxes[start].firstRow && sameTable(start, start - 1)
            && !fits(boxes[start - 1].bottom + printPage.continued)) {
            start--;
        }
        // A table's first row isn't left alone at the foot of a page.
        if (start - 1 > first && boxes[start - 1].firstRow && sameTable(start, start - 1)) {
            start--;
        }
        while (start - 1 > first && boxes[start - 1].heading) {
            start--;
        }
        startPage(start);
        at = first;
    }
    return starts;
};

// A heading's own words: a section's name without the source beside it ("Dough", not "Dough Asado Roll Dough, from…").
const printHeadingText = heading =>
    [...heading.childNodes].filter(node => node.nodeType === Node.TEXT_NODE).map(node => node.textContent).join("").trim()
    || heading.textContent.trim();

// The heading a table is under: the nearest h2 or h3 before it.
const printSectionOf = table => {
    let element = table.previousElementSibling;
    while (element && !/^H[23]$/.test(element.tagName)) {
        element = element.previousElementSibling;
    }
    return element;
};

const printCells = (tag, className, text, span) => {
    const row = document.createElement("tr");
    row.className = `print-added ${className}`;
    const cell = document.createElement(tag);
    cell.colSpan = span;
    cell.textContent = text;
    row.append(cell);
    return row;
};

const clearPrintoutPages = () => {
    document.querySelectorAll(".print-added").forEach(element => element.remove());
    document.querySelectorAll("[data-page-break]").forEach(element => element.removeAttribute("data-page-break"));
    document.querySelectorAll(".print-contents-page").forEach(cell => { cell.textContent = ""; });
    document.querySelectorAll(".print-paged").forEach(printout => printout.classList.remove("print-paged"));
};

const layOutPrintoutPages = () => {
    clearPrintoutPages();
    for (const printout of document.querySelectorAll(".print-document")) {
        if (printout.getClientRects().length === 0) {
            continue;
        }
        const breaks = [];
        const starts = [];
        const height = parseFloat(printout.dataset.pageHeight) * printMillimetre || printPage.height;
        let page = 1;
        for (const sheet of printout.querySelectorAll(":scope > .print-sheet")) {
            const boxes = printBoxes(sheet);
            const pageStarts = printPageStarts(boxes, height);
            const name = sheet.querySelector(".print-title h1")?.textContent.trim() ?? "";
            starts.push({ sheet, page });
            for (let index = 1; index < pageStarts.length; index++) {
                breaks.push({ box: boxes[pageStarts[index]], before: boxes[pageStarts[index] - 1], page: page + index, name });
            }
            page += pageStarts.length;
        }

        // Taken from the screen's layout before anything is put in.
        printout.classList.add("print-paged");
        for (const { box, before, page, name } of breaks) {
            const label = `Page ${page}`;
            if (box.row && !box.firstRow) {
                // A table going on: the part's name and the table's section, then its column headings, in the table.
                const span = [...box.element.cells].reduce((count, each) => count + each.colSpan, 0);
                const section = printSectionOf(box.table);
                const head = printCells("td", "print-running-row", `${name}${section ? ` · ${printHeadingText(section)}` : ""} (continued)`, span);
                head.cells[0].dataset.page = label;
                head.setAttribute("data-page-break", "");
                const headings = box.table.tHead?.rows[0]?.cloneNode(true);
                headings?.classList.add("print-added", "print-repeat-head");
                box.element.before(head);
                if (headings) {
                    box.element.before(headings);
                }
                if (before.row && before.table === box.table) {
                    before.element.after(printCells("td", "print-continued", `Continued on page ${page}`, span));
                }
            } else {
                // A heading, a note, or a whole table: the part's name above it.
                const head = document.createElement("div");
                head.className = "print-added print-running-head";
                head.textContent = `${name} (continued)`;
                head.dataset.page = label;
                head.setAttribute("data-page-break", "");
                (box.firstRow ? box.table : box.element).before(head);
            }
        }

        // The contents' page column: each product's part in turn, after the contents' own.
        const productStarts = starts.filter(start => start.sheet.classList.contains("print-product"));
        printout.querySelectorAll(".print-contents-page").forEach((cell, index) => {
            cell.textContent = productStarts[index] ? String(productStarts[index].page) : "";
        });
    }
};

// Before each printing: the print preview's, each time it's drawn, and Export to PDF's. What's put in stays until the
// next drawing or printing, as the preview shows it and may print what it holds after its afterprint.
window.addEventListener("beforeprint", () => {
    try {
        layOutPrintoutPages();
    } catch (error) {
        console.warn("The printout's pages weren't worked out, so the browser breaks them.", error);
    }
});

window.tinapayan = {
    // Tooltips.razor's tooltip, popup `popupId`, closes once a click or a key takes its target off the page (the linked
    // badge's pencil, a section's Unlock): Syncfusion's closes when the pointer leaves its target, which a target gone never
    // does, so the tooltip stayed, dropped to the window's top left. A little after each click or key, as the screen redraws,
    // the open tooltip's target is looked for by the marker Syncfusion gives it; gone, the component is asked to close it.
    // Its own tooltip only, so another's (the Print dialog's, the activity bar's) is left alone.
    watchTooltip(dotNet, popupId) {
        const check = () => {
            const popup = document.getElementById(popupId);
            if (popup?.classList.contains("e-popup-open") && !document.querySelector(`[data-tooltip-id="${CSS.escape(popupId)}"]`)) {
                dotNet.invokeMethodAsync("CloseTooltipAsync").catch(() => { });
            }
        };
        const handler = () => {
            for (const delay of [50, 250, 750]) {
                setTimeout(check, delay);
            }
        };
        document.addEventListener("click", handler, true);
        document.addEventListener("keydown", handler, true);
        return {
            dispose: () => {
                document.removeEventListener("click", handler, true);
                document.removeEventListener("keydown", handler, true);
            },
        };
    },

    // Scrolls an element into view only if it isn't already.
    scrollIntoView(id) {
        const element = document.getElementById(id);
        if (element) {
            element.scrollIntoView({ block: "nearest", inline: "nearest" });
        }
    },

    // The same for a row of a flat list (FolderTree's RowHeight), which may not be drawn: by its place in the list. Whoever
    // watches the rows (watchRows) is told at once, not a frame later, so the row is drawn as the list gets there.
    scrollRowIntoView(tree, index, rowHeight) {
        const list = rowsIn(tree);
        if (!list) {
            return;
        }
        const { pane, start, above, below } = list;
        const top = start + index * rowHeight;
        const bottom = top + rowHeight;
        if (top < pane.scrollTop + above) {
            pane.scrollTop = top - above;
        } else if (bottom > pane.scrollTop + pane.clientHeight - below) {
            pane.scrollTop = bottom - pane.clientHeight + below;
        }
        tree.__rowsMoved?.();
    },

    // Tells a flat list (a FolderTree's or a LineGrid's RowHeight) which of its rows are in view, as it's scrolled or its pane
    // changes size, for it to draw those and a few around them: its InView, given the first one's place and how many, each
    // time they change. Returns an object whose dispose() stops it.
    watchRows(tree, dotNet, rowHeight) {
        const { pane } = rowsIn(tree) ?? {};
        if (!pane) {
            return { dispose() { } };
        }
        let told = null;
        const tell = () => {
            const list = rowsIn(tree);
            if (!list) {
                return;
            }
            const top = pane.scrollTop - list.start;
            const first = Math.max(0, Math.floor((top + list.above) / rowHeight));
            const count = Math.max(0, Math.ceil((top + pane.clientHeight - list.below) / rowHeight) - first);
            if (first !== told?.first || count !== told.count) {
                told = { first, count };
                dotNet.invokeMethodAsync("InView", first, count).catch(() => { });
            }
        };
        tree.__rowsMoved = tell;
        pane.addEventListener("scroll", tell, { passive: true });
        const sizes = new ResizeObserver(tell);
        sizes.observe(pane);
        tell();
        return {
            dispose() {
                delete tree.__rowsMoved;
                pane.removeEventListener("scroll", tell);
                sizes.disconnect();
            },
        };
    },

    // A column's filter list (LineFilter), opened over the page as it's drawn, the cursor in its search and what's there
    // selected, to type over. The browser closes it on Escape (above) or a press elsewhere, and puts the cursor back on the
    // funnel after an Escape; C# is told however it closed. Returns an object whose close() closes it and whose dispose()
    // stops it.
    showFilter(list, dotNet) {
        if (!list) {
            return { close() { }, dispose() { } };
        }
        const onToggle = e => {
            if (e.newState === "closed") {
                dotNet.invokeMethodAsync("Closed").catch(() => { });
            }
        };
        list.addEventListener("toggle", onToggle);
        list.showPopover();
        const search = list.querySelector("input");
        search.focus();
        search.select();
        return {
            close() {
                list.hidePopover();
            },
            dispose() {
                list.removeEventListener("toggle", onToggle);
            },
        };
    },

    focus(id) {
        const element = document.getElementById(id);
        if (element) {
            element.focus();
            if (typeof element.select === "function") {
                element.select();
            }
        }
    },

    // A list's name box (TreeNameBox) as it shows: focus, and the time it showed, for takeFocusBack.
    showNameBox(id) {
        const element = document.getElementById(id);
        if (element) {
            element.__shownAt = performance.now();
            tinapayan.focus(id);
        }
    },

    // A list's name box that lost the cursor before it was used: takes it back, unless the mouse was pressed anywhere since
    // the box showed, when the user moved on (picked another row, clicked a field) and the box is to close. The cursor taken
    // with no press was taken by whatever started the naming as it closed: a drop-down, or the dialog about unsaved changes.
    // True when it took it back.
    takeFocusBack(id) {
        const element = document.getElementById(id);
        if (!element || lastPressedAt > (element.__shownAt ?? Infinity)) {
            return false;
        }

        if (document.activeElement !== element) {
            tinapayan.focus(id);
        }

        return true;
    },

    // Puts the cursor on the nearest element around this one that matches the selector: a list's name box giving it back
    // to its tree (TreeNameBox).
    focusClosest(element, selector) {
        element?.closest(selector)?.focus();
    },

    // Find's Ctrl+K, from anywhere in the tab, a field or a table included; Cmd+K on a Mac. Returns an object whose
    // dispose() unregisters it.
    registerFindKey(dotNet) {
        const isMac = /Mac|iPhone|iPad/.test(navigator.userAgentData?.platform || navigator.platform || "");
        const handler = e => {
            const shortcut = e.ctrlKey !== e.metaKey && (e.ctrlKey || isMac);
            if (shortcut && !e.altKey && !e.shiftKey && e.key.toLowerCase() === "k") {
                e.preventDefault();
                e.stopPropagation();
                dotNet.invokeMethodAsync("OpenFromKeyAsync").catch(error => console.error("Find didn't open.", error));
            }
        };
        document.addEventListener("keydown", handler, true);
        return { dispose: () => document.removeEventListener("keydown", handler, true) };
    },

    // The web view's own "Leave site?" question while a screen's form holds unsaved changes: reloading the page (F5)
    // would otherwise throw them away without a word. Moves within the app are asked about by the screen itself, and
    // closing the window by the app (UnsavedChangesGuard).
    setLeaveWarning(on) {
        if (on && !window.__tinapayanLeave) {
            window.__tinapayanLeave = e => {
                e.preventDefault();
                e.returnValue = "";
            };
            window.addEventListener("beforeunload", window.__tinapayanLeave);
        } else if (!on && window.__tinapayanLeave) {
            window.removeEventListener("beforeunload", window.__tinapayanLeave);
            window.__tinapayanLeave = null;
        }
    },

    // The first field of a table's row (LineGrid's Insert Line): its line's first cell, ready to type.
    focusLineCell(tableId, row) {
        // A row drawn above the lines (LineGrid's Leading) is a row of the table's but not a line: it's left out of the count.
        const lines = [...(document.getElementById(tableId)?.tBodies[0]?.rows ?? [])].filter(r => !r.classList.contains("line-fixed"));
        const line = lines[row];
        const field = line?.querySelector("input:not([readonly]):not([disabled]), textarea, select");
        if (field) {
            field.focus();
            if (typeof field.select === "function") {
                field.select();
            }
        }
    },

    // Dragging a table's lines into order by their row headers (LineGrid): by the pointer, not the browser's own drag and
    // drop, which the Windows web view never hands a drop back to the page from (WinUI's WebView2 starts the drag, and
    // the page sees no dragover or drop, so a real mouse moved nothing). A press on a row header marked data-drag, moved
    // a few pixels, drags its line; the line under the pointer shows where it would go (a bar above it when the line
    // goes up, below when it goes down, the line dragged faded), and the release there tells the table
    // (MoveLine(from, to), by the lines' places as drawn). Anywhere beside the table, a release on the line itself,
    // Escape or a lost pointer moves nothing. Near the top or bottom of the pane that scrolls, the pane scrolls.
    // A press whose release never reaches the table (its line redrawn from under the pointer, then let go beside the
    // table) drags nothing afterwards: the pointer moving with no button down ends it, and so does the next press.
    // Returns an object whose dispose() lets go of the table.
    watchLineDrag(table, dotNet) {
        if (!table) {
            return { dispose() { } };
        }
        const threshold = 4;
        let drag = null;

        const lines = () => [...table.tBodies[0].rows].filter(row => row.querySelector(":scope > td.row-header[data-drag]"));
        const scroller = () => scrollingPane(table.parentElement);
        const unmark = () => table.querySelectorAll("tr.drop-above, tr.drop-below, tr.dragging-line")
            .forEach(row => row.classList.remove("drop-above", "drop-below", "dragging-line"));

        // The line the pointer is over, held to the first and last lines above and below them; none beside the table.
        const targetAt = (x, y) => {
            const box = table.getBoundingClientRect();
            if (x < box.left || x > box.right) {
                return null;
            }
            const rows = lines();
            if (rows.length === 0) {
                return null;
            }
            if (y < rows[0].getBoundingClientRect().top) {
                return rows[0];
            }
            return rows.find(row => y < row.getBoundingClientRect().bottom) ?? rows[rows.length - 1];
        };

        const mark = () => {
            unmark();
            drag.source.classList.add("dragging-line");
            const rows = lines();
            const from = rows.indexOf(drag.source);
            const target = targetAt(drag.x, drag.y);
            const to = target ? rows.indexOf(target) : -1;
            drag.to = to >= 0 && from >= 0 && to !== from ? to : -1;
            drag.from = from;
            if (drag.to >= 0) {
                target.classList.add(drag.to < from ? "drop-above" : "drop-below");
            }
        };

        const scroll = dragScrolling(() => drag, mark);

        const end = drop => {
            if (!drag) {
                return;
            }
            const { header, pointerId, moving, from, to, frame } = drag;
            drag = null;
            cancelAnimationFrame(frame);
            unmark();
            table.classList.remove("dragging-lines");
            document.removeEventListener("keydown", onKey, true);
            if (header.hasPointerCapture(pointerId)) {
                header.releasePointerCapture(pointerId);
            }
            if (drop && moving && from >= 0 && to >= 0) {
                dotNet.invokeMethodAsync("MoveLine", from, to).catch(() => { });
            }
        };

        const onKey = e => {
            if (e.key === "Escape") {
                e.preventDefault();
                e.stopPropagation();
                end(false);
            }
        };

        const onDown = e => {
            // A drag under way keeps the pointer it holds: a second finger starts nothing.
            if (drag?.moving && drag.header.hasPointerCapture(drag.pointerId)) {
                return;
            }
            // Any other drag still here is a press whose release the table never saw: a new press starts afresh, as a
            // list's does (watchTreeDrag).
            end(false);
            const header = e.button === 0 ? e.target.closest("td.row-header[data-drag]") : null;
            if (!header || !table.tBodies[0].contains(header)) {
                return;
            }
            drag = {
                header, source: header.parentElement, pointerId: e.pointerId, startX: e.clientX, startY: e.clientY,
                x: e.clientX, y: e.clientY, moving: false, from: -1, to: -1, frame: 0, pane: null
            };
            header.setPointerCapture(e.pointerId);
        };

        const onMove = e => {
            if (!drag || e.pointerId !== drag.pointerId) {
                return;
            }
            // No button down: the press ended where the table never saw it, so nothing is being dragged. Without this
            // the pointer coming back over the table dragged the line by itself.
            if (!(e.buttons & 1)) {
                end(false);
                return;
            }
            drag.x = e.clientX;
            drag.y = e.clientY;
            if (!drag.moving) {
                if (Math.abs(drag.x - drag.startX) < threshold && Math.abs(drag.y - drag.startY) < threshold) {
                    return;
                }
                drag.moving = true;
                drag.pane = scroller();
                table.classList.add("dragging-lines");
                document.addEventListener("keydown", onKey, true);
            }
            e.preventDefault();
            mark();
            if (!drag.frame) {
                drag.frame = requestAnimationFrame(scroll);
            }
        };

        const onUp = e => {
            if (drag && e.pointerId === drag.pointerId) {
                drag.x = e.clientX;
                drag.y = e.clientY;
                if (drag.moving) {
                    mark();
                }
                end(true);
            }
        };

        const onCancel = e => {
            if (drag && e.pointerId === drag.pointerId) {
                end(false);
            }
        };

        table.addEventListener("pointerdown", onDown);
        table.addEventListener("pointermove", onMove);
        table.addEventListener("pointerup", onUp);
        table.addEventListener("pointercancel", onCancel);
        table.addEventListener("lostpointercapture", onCancel);
        return {
            dispose() {
                end(false);
                table.removeEventListener("pointerdown", onDown);
                table.removeEventListener("pointermove", onMove);
                table.removeEventListener("pointerup", onUp);
                table.removeEventListener("pointercancel", onCancel);
                table.removeEventListener("lostpointercapture", onCancel);
            }
        };
    },

    // Dragging a section's tab onto another of its role's on the Recipe Structure (RecipeStructure): by the pointer, as a
    // table's lines are (watchLineDrag). A press on a tab marked data-drag-group, moved a few pixels, drags it; a tab of the
    // same group under the pointer shows where it would go (a bar on its left when the tab goes left, its right when it goes
    // right, the tab dragged faded), and the release there tells the strip (MoveTab(from, to), by the two tabs'
    // data-tab-key, their sections' keys, so a tab the strip redrew meanwhile is still the one meant). A tab of another role,
    // anywhere beside the tabs, Escape or a lost pointer moves nothing. The click a drag's release makes is swallowed, so
    // the tab dragged isn't also picked: after Escape, the one the button's release makes later. Returns an object whose
    // dispose() lets go of the strip.
    watchTabDrag(strip, dotNet) {
        if (!strip) {
            return { dispose() { } };
        }
        const threshold = 4;
        let drag = null;

        const tabs = () => [...strip.querySelectorAll(":scope > .recipe-tab")];
        const unmark = () => strip.querySelectorAll(".drop-before, .drop-after, .dragging-tab")
            .forEach(tab => tab.classList.remove("drop-before", "drop-after", "dragging-tab"));

        const mark = () => {
            unmark();
            drag.source.classList.add("dragging-tab");
            const all = tabs();
            const from = all.indexOf(drag.source);
            const over = document.elementFromPoint(drag.x, drag.y)?.closest(".recipe-tab");
            const to = over && over !== drag.source && over.dataset.dragGroup === drag.group ? all.indexOf(over) : -1;
            drag.fromKey = drag.source.dataset.tabKey;
            drag.toKey = from >= 0 && to >= 0 ? over.dataset.tabKey : null;
            if (drag.toKey) {
                over.classList.add(to < from ? "drop-before" : "drop-after");
            }
        };

        // The click the release makes lands on the tab dragged (it holds the pointer): it never reaches the page's handler.
        // A drag ended with the button still down (Escape) waits for its release, whose click comes then.
        const swallowClick = released => {
            const swallow = e => {
                e.stopPropagation();
                e.preventDefault();
            };
            const stop = () => setTimeout(() => window.removeEventListener("click", swallow, { capture: true }), 0);
            window.addEventListener("click", swallow, { capture: true, once: true });
            if (released) {
                stop();
            } else {
                window.addEventListener("pointerup", stop, { capture: true, once: true });
            }
        };

        const end = (drop, released = true) => {
            if (!drag) {
                return;
            }
            const { source, pointerId, moving, fromKey, toKey } = drag;
            drag = null;
            unmark();
            strip.classList.remove("dragging-tabs");
            document.removeEventListener("keydown", onKey, true);
            if (source.hasPointerCapture(pointerId)) {
                source.releasePointerCapture(pointerId);
            }
            if (moving) {
                swallowClick(released);
            }
            if (drop && moving && fromKey && toKey) {
                dotNet.invokeMethodAsync("MoveTab", fromKey, toKey).catch(() => { });
            }
        };

        const onKey = e => {
            if (e.key === "Escape") {
                e.preventDefault();
                e.stopPropagation();
                end(false, false);
            }
        };

        const onDown = e => {
            end(false);
            const source = e.button === 0 ? e.target.closest(".recipe-tab[data-drag-group]") : null;
            if (!source || source.parentElement !== strip) {
                return;
            }
            drag = {
                source, group: source.dataset.dragGroup, pointerId: e.pointerId, startX: e.clientX, startY: e.clientY,
                x: e.clientX, y: e.clientY, moving: false, fromKey: null, toKey: null
            };
            source.setPointerCapture(e.pointerId);
        };

        const onMove = e => {
            if (!drag || e.pointerId !== drag.pointerId) {
                return;
            }
            if (!(e.buttons & 1)) {
                end(false);
                return;
            }
            drag.x = e.clientX;
            drag.y = e.clientY;
            if (!drag.moving) {
                if (Math.abs(drag.x - drag.startX) < threshold && Math.abs(drag.y - drag.startY) < threshold) {
                    return;
                }
                drag.moving = true;
                strip.classList.add("dragging-tabs");
                document.addEventListener("keydown", onKey, true);
            }
            e.preventDefault();
            mark();
        };

        const onUp = e => {
            if (drag && e.pointerId === drag.pointerId) {
                drag.x = e.clientX;
                drag.y = e.clientY;
                if (drag.moving) {
                    mark();
                }
                end(true);
            }
        };

        const onCancel = e => {
            if (drag && e.pointerId === drag.pointerId) {
                end(false);
            }
        };

        strip.addEventListener("pointerdown", onDown);
        strip.addEventListener("pointermove", onMove);
        strip.addEventListener("pointerup", onUp);
        strip.addEventListener("pointercancel", onCancel);
        strip.addEventListener("lostpointercapture", onCancel);
        return {
            dispose() {
                end(false);
                strip.removeEventListener("pointerdown", onDown);
                strip.removeEventListener("pointermove", onMove);
                strip.removeEventListener("pointerup", onUp);
                strip.removeEventListener("pointercancel", onCancel);
                strip.removeEventListener("lostpointercapture", onCancel);
            }
        };
    },

    // Dragging a list's rows onto a folder (FolderTree): by the pointer, as a table's lines are (watchLineDrag), not the
    // browser's own drag and drop, which the Windows web view doesn't hand back to the page, and under which the list
    // never scrolled. A press on a row marked data-drag, moved a few pixels, drags it with the rows picked (the tree says
    // which: Start); the row under the pointer is told to the tree as it changes (Over, its element's id, or null over the
    // list's empty space), and the release there drops on it (Drop). Near the top or bottom of the list, it scrolls, so a
    // folder far below can be reached; the row under the pointer is told again as it scrolls past. A release beside the
    // list, Escape or a lost pointer drops nothing (Cancel). A press let go where the list never saw it (beside the list,
    // the pointer gone before it had moved over it) drags nothing afterwards: the pointer coming back with no button down
    // ends it, and so does the next press. The click a release makes on the row is swallowed, so a drop
    // doesn't pick or open it too. While it drags, a see-through copy of the row follows the pointer, as File Explorer's
    // does: its icon and name, how many rows go with it when there are several, and "Move to Cakes" under it while it's over
    // a row they can drop on. Returns an object whose dispose() lets go of the list.
    watchTreeDrag(tree, dotNet) {
        if (!tree) {
            return { dispose() { } };
        }
        const threshold = 4;
        let drag = null;

        const scroller = () => scrollingPane(tree);

        const isInside = (x, y) => {
            const box = tree.getBoundingClientRect();
            return x >= box.left && x <= box.right && y >= box.top && y <= box.bottom;
        };

        // The row under the pointer, by its element's id; null over the list's empty space or beside the list.
        const rowAt = (x, y) => {
            if (!isInside(x, y)) {
                return null;
            }
            const row = document.elementFromPoint(x, y)?.closest(".tree-row");
            return row && tree.contains(row) ? row.id : null;
        };

        // The see-through copy of the row pressed that follows the pointer: made as the drag starts, gone as it ends.
        const makeGhost = row => {
            const ghost = document.createElement("div");
            ghost.className = "tree-drag-ghost";
            ghost.setAttribute("aria-hidden", "true");
            const item = document.createElement("div");
            item.className = "tree-drag-ghost-item";
            const glyph = row.querySelector(".tree-glyph");
            if (glyph) {
                item.appendChild(glyph.cloneNode(true));
            }
            const title = document.createElement("span");
            title.className = "tree-drag-ghost-title";
            title.textContent = (row.querySelector(".tree-title") ?? row).textContent.trim();
            item.appendChild(title);
            const count = document.createElement("span");
            count.className = "tree-drag-ghost-count";
            count.hidden = true;
            item.appendChild(count);
            const caption = document.createElement("div");
            caption.className = "tree-drag-ghost-caption";
            caption.hidden = true;
            ghost.append(item, caption);
            document.body.appendChild(ghost);
            return { element: ghost, count, caption };
        };

        const placeGhost = () => {
            if (drag?.ghost) {
                drag.ghost.element.style.transform = `translate(${drag.x + 14}px, ${drag.y + 16}px)`;
            }
        };

        const titleOf = id => {
            const row = id ? document.getElementById(id) : null;
            return (row?.querySelector(".tree-title") ?? row)?.textContent.trim() ?? "";
        };

        const tell = () => {
            const over = rowAt(drag.x, drag.y);
            if (over !== drag.over) {
                drag.over = over;
                const asked = drag;
                asked.ghost.caption.hidden = true;
                dotNet.invokeMethodAsync("Over", over)
                    .then(can => {
                        // Only for the row it's still over: an answer for one left since says nothing.
                        if (drag === asked && asked.over === over && can && over) {
                            asked.ghost.caption.textContent = "→ Move to " + titleOf(over);
                            asked.ghost.caption.hidden = false;
                        }
                    })
                    .catch(() => { });
            }
        };

        const scroll = dragScrolling(() => drag, tell);

        // The click the release makes, on the row the drag started from: swallowed before the page's own handlers see it.
        const swallowClick = () => {
            const swallow = e => {
                e.stopPropagation();
                e.preventDefault();
                window.removeEventListener("click", swallow, true);
            };
            window.addEventListener("click", swallow, true);
            setTimeout(() => window.removeEventListener("click", swallow, true), 400);
        };

        const end = drop => {
            if (!drag) {
                return;
            }
            const { pointerId, moving, frame, x, y, ghost } = drag;
            drag = null;
            cancelAnimationFrame(frame);
            ghost?.element.remove();
            tree.classList.remove("dragging-rows");
            document.removeEventListener("keydown", onKey, true);
            if (tree.hasPointerCapture(pointerId)) {
                tree.releasePointerCapture(pointerId);
            }
            if (!moving) {
                return;
            }
            swallowClick();
            if (drop && isInside(x, y)) {
                dotNet.invokeMethodAsync("Drop", rowAt(x, y)).catch(() => { });
            } else {
                dotNet.invokeMethodAsync("Cancel").catch(() => { });
            }
        };

        const onKey = e => {
            if (e.key === "Escape") {
                e.preventDefault();
                e.stopPropagation();
                end(false);
            }
        };

        const onDown = e => {
            if (drag?.moving) {
                return;
            }
            // A press that never moved, and was let go beside the list, left its drag behind: a new press starts afresh.
            drag = null;
            const row = e.button === 0 && !e.target.closest("input, textarea, select") ? e.target.closest(".tree-row[data-drag]") : null;
            if (!row || !tree.contains(row)) {
                return;
            }
            drag = {
                row, pointerId: e.pointerId, startX: e.clientX, startY: e.clientY, x: e.clientX, y: e.clientY,
                moving: false, over: undefined, frame: 0, pane: null, ghost: null
            };
        };

        const onMove = e => {
            if (!drag || e.pointerId !== drag.pointerId) {
                return;
            }
            // No button down: the press ended where the list never saw it, so nothing is being dragged. Without this the
            // pointer coming back over the list started the drag by itself, and the next click in the list dropped the
            // row there, a move saved at once.
            if (!(e.buttons & 1)) {
                end(false);
                return;
            }
            drag.x = e.clientX;
            drag.y = e.clientY;
            if (!drag.moving) {
                if (Math.abs(drag.x - drag.startX) < threshold && Math.abs(drag.y - drag.startY) < threshold) {
                    return;
                }
                drag.moving = true;
                drag.pane = scroller();
                drag.ghost = makeGhost(drag.row);
                tree.setPointerCapture(drag.pointerId);
                tree.classList.add("dragging-rows");
                document.addEventListener("keydown", onKey, true);
                const started = drag;
                dotNet.invokeMethodAsync("Start", drag.row.id)
                    .then(count => {
                        if (drag !== started) {
                            return;
                        }
                        // A row that can't be dragged drags nothing: no copy of it follows the pointer.
                        if (!count) {
                            started.ghost.element.remove();
                        } else if (count > 1) {
                            started.ghost.count.textContent = String(count);
                            started.ghost.count.hidden = false;
                        }
                    })
                    .catch(() => { });
            }
            e.preventDefault();
            placeGhost();
            tell();
            if (!drag.frame) {
                drag.frame = requestAnimationFrame(scroll);
            }
        };

        const onUp = e => {
            if (drag && e.pointerId === drag.pointerId) {
                drag.x = e.clientX;
                drag.y = e.clientY;
                end(true);
            }
        };

        const onCancel = e => {
            if (drag && e.pointerId === drag.pointerId) {
                end(false);
            }
        };

        tree.addEventListener("pointerdown", onDown);
        tree.addEventListener("pointermove", onMove);
        tree.addEventListener("pointerup", onUp);
        tree.addEventListener("pointercancel", onCancel);
        tree.addEventListener("lostpointercapture", onCancel);
        return {
            dispose() {
                end(false);
                tree.removeEventListener("pointerdown", onDown);
                tree.removeEventListener("pointermove", onMove);
                tree.removeEventListener("pointerup", onUp);
                tree.removeEventListener("pointercancel", onCancel);
                tree.removeEventListener("lostpointercapture", onCancel);
            }
        };
    },

    // A picker shown by a look-alike until it has the cursor (PickField's Deferred), its combo box now made beside it,
    // unseen: the cursor goes to the combo box, the Vim keys' mode staying as it was (a move the keys made stays a move);
    // a press on the look-alike's arrow is a click into the picker, which starts typing, as a click on the combo box's own
    // arrow did. What was typed into the look-alike meanwhile goes with it, and the combo box filters on it as it would on
    // a key (its input, then the key's keyup); else the combo box's text is selected, as any picker's is when it takes the
    // cursor. True if the combo box has the cursor: not when the cursor went on elsewhere first, unless the arrow was
    // pressed.
    handOverPick(cell, pressed) {
        const from = cell?.querySelector(".deferred-pick input");
        const to = cell?.querySelector("input.e-combobox");
        if (!to) {
            return false;
        }
        if (document.activeElement === to) {
            return true;
        }
        if (!from || (!pressed && document.activeElement !== from)) {
            return false;
        }

        const typed = from.value !== from.dataset.text ? from.value : null;
        if (window.tinapayanVim && !pressed) {
            window.tinapayanVim.focusKeepingMode(to);
        } else {
            to.focus();
        }
        if (typed !== null) {
            to.value = typed;
            to.setSelectionRange(typed.length, typed.length);
            const last = typed.slice(-1);
            const key = last || "Backspace";
            const code = !last ? "Backspace" : /[a-z]/i.test(last) ? "Key" + last.toUpperCase() : /\d/.test(last) ? "Digit" + last : last === " " ? "Space" : "";
            to.dispatchEvent(new Event("input", { bubbles: true }));
            to.dispatchEvent(new KeyboardEvent("keyup", { key, code, bubbles: true }));
        }
        return true;
    },

    // A number box (NumberField) with the cursor, not typed into since it took it, shown a new number the screen worked out
    // meanwhile: a section picked on a line, its grams filled in, with the cursor already in the Grams box by Tab. Only while
    // the box still holds `drawn`, what it was drawn with: a key typed that the server hasn't heard of yet changed it, and is
    // kept. The new number is selected, as the box was on taking the cursor, so typing replaces it. A text box (TextField) does
    // the same, `selects` false: the cursor goes to the text's end, for typing to go on from. True if it shows.
    showUntyped(input, drawn, value, selects = true) {
        // As a box gives its text back: the line breaks of several lines as \n, and none in a single line.
        const held = text => input instanceof HTMLTextAreaElement ? text.replace(/\r\n?/g, "\n") : text.replace(/[\r\n]/g, "");
        if (!(input instanceof HTMLInputElement || input instanceof HTMLTextAreaElement) || document.activeElement !== input || input.value !== held(drawn)) {
            return false;
        }
        input.value = value;
        if (selects) {
            input.select();
        }
        return true;
    },

    // Keeps the keys a component handles itself (a tree's arrows, say) from also scrolling the page.
    preventKeys(element, keys) {
        if (!element || element.__tinapayanKeys) {
            return;
        }
        element.__tinapayanKeys = true;
        element.addEventListener("keydown", e => {
            if (keys.includes(e.key) && !e.target.closest("input, textarea, select")) {
                e.preventDefault();
            }
        });
    },

    // Ctrl+Z, Ctrl+Y and Ctrl+Shift+Z for a screen with undo (UndoKeys), and on a Mac Cmd+Z and Cmd+Shift+Z as well, since
    // Cmd is a Mac's shortcut key: the field with the cursor is left first, so what's half-typed lands before the screen
    // steps back, and so the field shows what the step put in it (a field never has its text rewritten while it holds the
    // cursor). The cursor goes back once the screen has been drawn again, which it has by the time the call returns.
    // Not while a dialog is open over the screen (Settings, say): a step back in a form nobody can see would go unnoticed,
    // and a box of the dialog's own has the browser's undo. Returns an object whose dispose() unregisters it.
    registerUndoKeys(dotNet) {
        const isMac = /Mac|iPhone|iPad/.test(navigator.userAgentData?.platform || navigator.platform || "");
        const handler = e => {
            const shortcut = e.ctrlKey !== e.metaKey && (e.ctrlKey || isMac);
            if (!shortcut || e.altKey || document.querySelector(".e-dialog.e-popup-open")) {
                return;
            }
            const key = e.key.toLowerCase();
            let redo;
            if (key === "z") {
                redo = e.shiftKey;
            } else if (key === "y" && !e.shiftKey) {
                redo = true;
            } else {
                return;
            }
            e.preventDefault();
            const restore = window.tinapayanVim.holdCursor();
            const active = document.activeElement;
            if (active && active !== document.body) {
                active.blur();
            }
            // The cursor goes back whatever the step did: a step that failed left it in no field at all.
            setTimeout(() => dotNet.invokeMethodAsync("Undo", redo)
                .catch(error => console.error("Undo didn't go through.", error))
                .finally(restore), 0);
        };
        document.addEventListener("keydown", handler);
        return { dispose: () => document.removeEventListener("keydown", handler) };
    },

    // A Save (SaveButton) for Ctrl+S to press while it's on show: the button with the class `key`. Returns an object whose
    // dispose() unregisters it.
    registerSaveKey(dotNet, key) {
        saveButtons.set(key, dotNet);
        return { dispose: () => saveButtons.delete(key) };
    },

    // While the window is locked (Layout/SignInScreen), no key reaches the screens waiting under the sign-in panel: the
    // document's own key watches (Find, Undo, a list's keys) and Blazor's handlers never see one. Caught on the window, as
    // it starts down, before any of them. A key outside the panel is stopped there, and so is every Ctrl, Alt or Win
    // combination anywhere: the ones that edit a box's text (select all, copy, cut, paste, undo) still do so in the
    // panel's boxes, and the rest (Alt+Left, Ctrl+P, F5…) do nothing at all. Plain keys in the panel's boxes type, and
    // Enter signs in. Returns an object whose dispose() lets keys through again.
    lockKeys(panel) {
        const editing = ["a", "c", "v", "x", "z", "y"];
        const guard = e => {
            const inPanel = panel?.contains(e.target) ?? false;
            const combination = e.ctrlKey || e.altKey || e.metaKey;
            const browserKey = e.key === "F5" || e.key === "F3" || e.key === "F7" || e.key?.startsWith("Browser");
            if (inPanel && !combination && !browserKey) {
                return;
            }
            e.stopImmediatePropagation();
            const editsText = inPanel && e.ctrlKey && !e.altKey && !e.metaKey && editing.includes(e.key?.toLowerCase());
            if ((combination || browserKey) && !editsText) {
                e.preventDefault();
            }
        };
        window.addEventListener("keydown", guard, true);
        window.addEventListener("keyup", guard, true);
        return {
            dispose: () => {
                window.removeEventListener("keydown", guard, true);
                window.removeEventListener("keyup", guard, true);
            },
        };
    },

    // A key, click, scroll or mouse move anywhere in the window, told to the app at most once every everyMs, for its
    // auto-lock (AppLock.NoteActivity). Returns an object whose dispose() stops it.
    watchActivity(dotNet, everyMs) {
        let last = 0;
        const note = () => {
            const now = Date.now();
            if (now - last >= everyMs) {
                last = now;
                dotNet.invokeMethodAsync("NoteActivity")
                    .catch(error => console.error("The auto-lock wasn't told of a key or click.", error));
            }
        };
        const kinds = ["keydown", "pointerdown", "pointermove", "wheel"];
        kinds.forEach(kind => window.addEventListener(kind, note, { capture: true, passive: true }));
        return { dispose: () => kinds.forEach(kind => window.removeEventListener(kind, note, { capture: true })) };
    },

    // Opens the web view's print dialog for the page (the print views lay themselves out with @page CSS).
    print() {
        window.print();
    },

    // A printout's pages, for the preview, each time PrintDocument has drawn it: as printing works them out (above).
    layOutPrintoutPages() {
        try {
            layOutPrintoutPages();
        } catch (error) {
            console.warn("The printout's pages weren't worked out for the preview.", error);
        }
    },

    // The window's title bar, which the page draws (Layout/TitleBar.razor). The window is told where the bar is and where
    // its buttons are, in device pixels, so Windows takes the rest of the bar as the window's caption (IAppWindow): told
    // again whenever the bar or anything in it moves or changes size, as the window is resized or maximized, the heading
    // changes, or the Vim keys' mode shows. And Back and Forward follow the web view's history (the Navigation API), on
    // every move from one address to another, but with followsHistory false: the app keeps its own (window.tinapayanHistory, which the
    // Vim keys' H and L go by). Returns an object whose dispose() stops both.
    watchTitleBar(bar, dotNet, followsHistory = true) {
        let queued = false;
        const device = r => {
            const scale = window.devicePixelRatio || 1;
            return {
                x: Math.round(r.left * scale),
                y: Math.round(r.top * scale),
                width: Math.round(r.width * scale),
                height: Math.round(r.height * scale),
            };
        };
        // Sent only when something moved: the window keeps what it was told last, and sets it again itself after a change
        // of style (AppWindowChrome.AfterStyleChanged).
        let sent = "";
        const send = () => {
            queued = false;
            const titleBar = device(bar.getBoundingClientRect());
            const buttons = [...bar.querySelectorAll("button, a, input")]
                .filter(e => e.getClientRects().length > 0)
                .map(e => device(e.getBoundingClientRect()))
                .filter(r => r.width > 0 && r.height > 0);
            const told = JSON.stringify([titleBar, buttons]);
            if (told !== sent) {
                sent = told;
                dotNet.invokeMethodAsync("SetTitleBar", titleBar, buttons)
                    .catch(error => console.error("The window wasn't told where its title bar is.", error));
            }
        };
        const queue = () => {
            if (!queued) {
                queued = true;
                requestAnimationFrame(send);
            }
        };

        const sizes = new ResizeObserver(queue);
        const observeAll = () => {
            sizes.observe(bar);
            bar.querySelectorAll("*").forEach(e => sizes.observe(e));
        };
        const changes = new MutationObserver(() => {
            observeAll();
            queue();
        });
        observeAll();
        changes.observe(bar, { childList: true, subtree: true, characterData: true, attributes: true, attributeFilter: ["hidden", "class", "style", "disabled"] });
        window.addEventListener("resize", queue);
        queue();

        const history = () => dotNet.invokeMethodAsync(
            "HistoryChanged", window.navigation?.canGoBack ?? true, window.navigation?.canGoForward ?? true)
            .catch(error => console.error("Back and Forward weren't updated.", error));
        if (followsHistory) {
            window.navigation?.addEventListener("currententrychange", history);
            history();
        }

        return {
            dispose: () => {
                sizes.disconnect();
                changes.disconnect();
                window.removeEventListener("resize", queue);
                window.navigation?.removeEventListener("currententrychange", history);
            },
        };
    },
};
