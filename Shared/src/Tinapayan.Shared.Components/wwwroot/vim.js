// The Vim keys (Settings → Keyboard): NORMAL, where letters move and act, and
// INSERT, where they type. The keys are read here, in the browser, where the keyboard and the cursor are; the key table
// (VimKeymap) and the command list (VimCommandLine) come from the server as the keys are turned on, and the server makes
// the labels for f and runs what's typed after a colon (the VimKeys component). Everything is done the way a hand would:
// a key moves the cursor to a control, clicks it, or presses the arrow key it stands for.
window.tinapayanVim = (() => {
    let dotNet = null;
    let bindings = [];
    let commands = [];
    let on = false;
    let mode = "NORMAL";
    let pending = "";

    // A table on its way to a row it doesn't draw yet (goToRow): { keys }, what was typed for it since, to run once it's there.
    let goingToRow = null;

    // The row last given the cursor in a table that draws only the rows in view: { grid, row, number, column }.
    let lastRow = null;

    // A cursor move the keys made themselves: it doesn't start typing, as a click or Tab into a field does.
    let selfFocus = false;

    let hints = null;   // { items: [{ label, element, tag }], typed, layer }, while f's labels are up
    let bar = null;     // { element, input, before, sum }, while the command line, or the sum after Ctrl+R =, is open
    let register = false; // Ctrl+R pressed while typing: = next opens the sum
    let sheet = null;   // the cheat sheet's element, while it's up
    let flash = null;   // what the last command had to say, until a key or a few seconds pass
    let flashTimer = 0;

    const EDITABLE_TYPES = new Set(["", "text", "search", "number", "password", "email", "tel", "url"]);
    const KEY_CODES = { ArrowLeft: 37, ArrowUp: 38, ArrowRight: 39, ArrowDown: 40, Home: 36, End: 35, Enter: 13, Escape: 27, Delete: 46, F2: 113, z: 90, y: 89 };
    const TREE_KEYS = { Down: "ArrowDown", Up: "ArrowUp", Left: "ArrowLeft", Right: "ArrowRight", First: "Home", Last: "End", Open: "Enter", Delete: "Delete", Rename: "F2" };
    // The rows of a table where several can be picked (LineGrid's SelectedItems).
    const PICKED_ROWS = ".line-grid.picks-several > tbody > tr";
    const HINT_TARGETS = `a[href], button, summary, input, select, textarea, [role=tab], [role=treeitem], .e-toolbar-item, .e-checkbox-wrapper, .e-grid tr.e-row, ${PICKED_ROWS}, .e-popup-open .e-list-item, .tree-menu li`;
    const HINT_WRAPPERS = "a[href], button, [role=tab], .e-toolbar-item, .e-checkbox-wrapper";
    const CONTEXT_NAMES = { Field: "in a field", Table: "in a table", Tree: "in a list", Other: "on a button, a tab or a check box" };

    // ---- Where the cursor is. ----

    function isEditable(element) {
        if (element instanceof HTMLTextAreaElement) {
            return !element.readOnly && !element.disabled;
        }
        if (element instanceof HTMLInputElement) {
            return EDITABLE_TYPES.has((element.getAttribute("type") || "").toLowerCase()) && !element.readOnly && !element.disabled;
        }
        return element instanceof HTMLElement && element.isContentEditable;
    }

    // The table an element is in, among its rows or in its headings: in one only to read those are buttons, to sort and filter by.
    function lineGridOf(element) {
        return element.closest(".line-grid :is(thead, tbody)")?.closest(".line-grid") ?? null;
    }

    function pickGridOf(element) {
        return element.closest(".e-gridcontent, .e-gridheader") ? element.closest(".e-grid") : null;
    }

    // The row the cursor was in, once it's drawn no more: scrolled out of view, or the table drawn again with other rows. The
    // page has the cursor then, and the keys go on from there. Null for a table that's gone, out of sight, behind a dialog or
    // left with no row.
    function rowLeft() {
        return document.activeElement === document.body && lastRow && !lastRow.row.isConnected && scope().contains(lastRow.grid)
            && isVisible(lastRow.grid) && lineRows(lastRow.grid).length > 0 ? lastRow : null;
    }

    function contextOf(element) {
        if (!(element instanceof HTMLElement) || element === document.body) {
            return "Other";
        }
        // A row's name typed in place (TreeNameBox) is a field: its keys are text, not the tree's.
        if (element.closest(".folder-tree") && !isEditable(element)) {
            return "Tree";
        }
        if (lineGridOf(element) || pickGridOf(element)) {
            return "Table";
        }
        return isEditable(element) ? "Field" : "Other";
    }

    function isVisible(element) {
        return element.getClientRects().length > 0 && getComputedStyle(element).visibility !== "hidden";
    }

    // The top dialog while one is open, as its keys stay in it; else the page.
    function scope() {
        const dialogs = [...document.querySelectorAll(".e-dialog.e-popup-open")];
        return dialogs.length ? dialogs[dialogs.length - 1] : document.body;
    }

    // Past the keys' reach: the error bar, the keys' own labels, and what's inert (LineGrid's closed rows), which takes no
    // cursor and no click: stepped onto, the cursor stayed where it was.
    function isOutOfReach(element) {
        return element.closest("#blazor-error-ui, .vim-layer, [inert]") !== null;
    }

    // An open list: Syncfusion's, or one a component draws itself and marks open-list, under its box while it's open or as a
    // popover, on the page all along. While one is up, Esc goes to it to close it, and Ctrl+J and Ctrl+K move through it.
    // Unmarked, a component's own list stayed open on Esc, which only stopped the typing.
    function popupIsOpen() {
        return document.querySelector(".e-popup.e-popup-open .e-list-item, .e-popup.e-popup-open .e-nodata, .open-list:not([popover]), .open-list:popover-open") !== null;
    }

    // ---- The mode. ----

    function setMode(next) {
        mode = next;
        pending = "";
        const label = document.getElementById("vim-mode");

        // Written only when it changes, as it's set again on every move into a field: the title bar watches what's in it
        // (app.js's watchTitleBar), and each change in it tells the window where its caption is again.
        if (label && (label.hidden !== !on || label.textContent !== mode || label.classList.contains("vim-insert") !== (mode === "INSERT"))) {
            label.hidden = !on;
            label.textContent = mode;
            label.classList.toggle("vim-insert", mode === "INSERT");
        }
    }

    function focusQuietly(element) {
        selfFocus = true;
        try {
            element.focus();
        } finally {
            selfFocus = false;
        }
        element.scrollIntoView({ block: "nearest", inline: "nearest" });
    }

    // Presses a key the way the keyboard would, for the control that already knows what the key does.
    function press(target, key, modifiers = {}, bubbles = true) {
        const init = { key, code: key.length === 1 ? "Key" + key.toUpperCase() : key, bubbles, cancelable: true, composed: true, ...modifiers };
        for (const type of ["keydown", "keyup"]) {
            const event = new KeyboardEvent(type, init);
            Object.defineProperty(event, "keyCode", { get: () => KEY_CODES[key] || 0 });
            Object.defineProperty(event, "which", { get: () => KEY_CODES[key] || 0 });
            target.dispatchEvent(event);
        }
    }

    function swallow(event) {
        event.preventDefault();
        event.stopPropagation();
    }

    // ---- Moving between controls. ----

    function tabbables() {
        return [...scope().querySelectorAll("a[href], button, input, select, textarea, [tabindex]")].filter(element =>
            !element.disabled && element.tabIndex >= 0 && element.type !== "hidden" && element.type !== "file"
            && isVisible(element) && !isOutOfReach(element));
    }

    // The control after (1) or before (-1) the one with the cursor, as Tab and Shift+Tab find it; past `leaving` (a
    // list or table), when one is given.
    function stepControl(from, delta, leaving) {
        const list = tabbables();
        if (list.length === 0) {
            return;
        }

        let index = list.indexOf(from);
        if (index < 0) {
            if (!(from instanceof HTMLElement) || from === document.body || !document.body.contains(from)) {
                const page = document.querySelector(".app-page");
                const first = delta > 0 ? list.find(element => page && page.contains(element)) || list[0] : list[list.length - 1];
                focusQuietly(first);
                return;
            }

            // Not in the tab order itself (a row, say): start from where it sits in the page.
            index = list.findIndex(element => from.compareDocumentPosition(element) & Node.DOCUMENT_POSITION_FOLLOWING);
            index = index < 0 ? list.length : index;
            if (delta > 0) {
                index -= 1;
            }
        }

        // Round from the last to the first, so a dialog's few buttons are all a j or a k away.
        for (let steps = 1; steps <= list.length; steps++) {
            const next = list[(((index + delta * steps) % list.length) + list.length) % list.length];
            if (next !== from && (!leaving || !leaving.contains(next))) {
                focusQuietly(next);
                return;
            }
        }
    }

    // ---- A field's caret. ----

    function setCaret(element, position) {
        try {
            const length = element.value.length;
            const at = Math.max(0, Math.min(length, position));
            element.setSelectionRange(at, at);
        } catch {
            // Not a box with a caret.
        }
    }

    function moveCaret(element, action) {
        if (!isEditable(element)) {
            return;
        }

        const start = element.selectionStart ?? 0;
        const end = element.selectionEnd ?? start;
        switch (action) {
            case "Left": setCaret(element, start === end ? start - 1 : start); break;
            case "Right": setCaret(element, start === end ? end + 1 : end); break;
            case "LineStart": setCaret(element, 0); break;
            case "LineEnd": setCaret(element, element.value.length); break;
        }
    }

    // Starts typing in the field: at the caret, after it, at either end, or over what's there.
    function startTyping(element, where) {
        if (!isEditable(element)) {
            return;
        }

        if (document.activeElement !== element) {
            focusQuietly(element);
        }

        const start = element.selectionStart ?? 0;
        const end = element.selectionEnd ?? start;
        switch (where) {
            case "caret": setCaret(element, start); break;
            case "after": setCaret(element, start === end ? end + 1 : end); break;
            case "start": setCaret(element, 0); break;
            case "end": setCaret(element, element.value.length); break;
            case "over": element.select(); break;
        }
        setMode("INSERT");
    }

    // What's typed in a number box lands as the box is left; stopping typing lands it too.
    function commit(element) {
        if (isEditable(element) && !element.classList.contains("e-combobox")) {
            element.dispatchEvent(new Event("change", { bubbles: true }));
        }
    }

    // ---- A table typed straight into, or only to read (LineGrid). ----

    // What the cursor can be in, in a row: its fields, or in one with none its links, or a heading's buttons. A row only to read
    // that has nothing of the kind has the cursor itself (LineGrid gives it a tabindex).
    function cellControls(row) {
        for (const selector of ["td input, td textarea, td select", "td a[href]", "th button"]) {
            const shown = [...row.querySelectorAll(selector)].filter(element =>
                !element.disabled && element.type !== "hidden" && isVisible(element));
            if (shown.length > 0) {
                return shown;
            }
        }
        return row.hasAttribute("tabindex") ? [row] : [];
    }

    // The place of the column a control is in; -1 for a row that has the cursor itself.
    function columnOf(control) {
        return control.closest("td, th")?.cellIndex ?? -1;
    }

    // The rows the cursor can be in: a closed row (LineGrid's add rows under the first, inert) takes none, so j, k and G
    // pass it by.
    function lineRows(grid) {
        return [...grid.tBodies[0].rows].filter(row => !row.inert && !row.classList.contains("empty-row") && cellControls(row).length > 0);
    }

    // The control in `row` under the column the cursor is in, or the nearest it has.
    function controlInColumn(row, column, fallbackIndex) {
        const controls = cellControls(row);
        return controls.find(control => columnOf(control) === column) || controls[Math.min(fallbackIndex, controls.length - 1)];
    }

    function lineGridKey(grid, element, action) {
        const row = element.closest("tr");
        if (!row) {
            goOnFrom(lastRow, action);
            return;
        }

        const rows = lineRows(grid);
        const rowIndex = rows.indexOf(row);
        const controls = cellControls(row);
        const index = controls.indexOf(element);
        const column = columnOf(element);
        const inRow = target => target ? controlInColumn(target, column, Math.max(index, 0)) : null;

        let target = null;
        switch (action) {
            case "Down":
                // From a heading, down is to the first row.
                if (rowIndex < 0) {
                    goToEnd(grid, element, inRow, false);
                    return;
                }
                target = inRow(rows[rowIndex + 1]);
                break;
            case "Up": target = inRow(rows[rowIndex - 1]); break;
            case "First": goToEnd(grid, element, inRow, false); return;
            case "Last": goToEnd(grid, element, inRow, true); return;
            case "Left": target = controls[index - 1]; break;
            case "Right": target = controls[index + 1]; break;
            case "LineStart": target = controls[0]; break;
            case "LineEnd": target = controls[controls.length - 1]; break;
            case "Insert": startTyping(element, "start"); return;
            case "Append": startTyping(element, "end"); return;
            case "Change": startTyping(element, "over"); return;
            case "InsertAtStart": startTyping(controls.find(isEditable) || element, "start"); return;
            case "AppendAtEnd": startTyping([...controls].reverse().find(isEditable) || element, "end"); return;
            case "OpenAbove":
                // Insert Line, as the Insert key does in the ingredient tables: the line it puts in takes the cursor, ready to type.
                if (grid.classList.contains("inserts-lines")) {
                    press(grid, "Insert");
                }
                return;
            case "Open": {
                // The row typing goes to next (next-input): the add row, or while it waits, the line it waits on.
                const adding = grid.querySelector("tbody tr.next-input");
                const first = adding && cellControls(adding).find(isEditable);
                if (first) {
                    startTyping(first, "over");
                }
                return;
            }
            case "Delete":
                // A row only to read is no line to remove: the button found would be another table's.
                if (controls.some(control => control.matches("input, textarea, select"))) {
                    removeLine(grid, row, rowIndex, column);
                }
                return;
            case "NextControl": stepControl(element, 1, grid); return;
            case "PreviousControl": stepControl(element, -1, grid); return;
        }

        if (target) {
            goToCell(target);
        }
    }

    // The cursor to a table's row, or to a control in it. Where several rows can be picked (LineGrid's SelectedItems) the row it
    // comes to is, as by a click, since there the cursor alone picks none.
    function goToCell(target) {
        const row = target.closest("tr");
        const isNew = !row.contains(document.activeElement);
        focusQuietly(target);
        if (isNew && row.matches(PICKED_ROWS)) {
            row.click();
        }
    }

    // A key in a table whose row with the cursor is drawn no more (rowLeft): on from its place.
    function goOnFrom({ grid, number, column }, action) {
        const inRow = target => controlInColumn(target, column, 0);
        switch (action) {
            case "First": case "Last": goToEnd(grid, document.body, inRow, action === "Last"); return;
            case "NextControl": stepControl(grid, 1, grid); return;
            case "PreviousControl": stepControl(grid, -1, grid); return;
            default: goToRow(grid, number + (action === "Down" ? 1 : action === "Up" ? -1 : 0), document.body, inRow); return;
        }
    }

    // The cursor to the first or the last row, in its column.
    function goToEnd(grid, from, inRow, isLast) {
        if (grid.classList.contains("rows-in-view")) {
            goToRow(grid, isLast ? Infinity : 0, from, inRow);
            return;
        }

        const target = inRow(lineRows(grid).at(isLast ? -1 : 0));
        if (target) {
            goToCell(target);
        }
    }

    // The cursor to a row of a table that draws only the rows in view (LineGrid's RowHeight), by its number (aria-rowindex, the
    // headings being 1) or the nearest there is: it's scrolled to first, and is drawn a moment later. What's typed for the table
    // meanwhile waits (run), and the cursor taken elsewhere meanwhile, by a click or another key, stays there. A table with no
    // row left takes the keys typed for it along.
    function goToRow(grid, number, from, inRow) {
        const going = { keys: [] };
        const giveUpAt = Date.now() + 3000;
        goingToRow = going;
        const look = () => {
            if (goingToRow !== going) {
                return;
            }

            // The row the cursor was in goes as it's scrolled out of view, and the page has the cursor then.
            if (!grid.isConnected || (document.activeElement !== from && document.activeElement !== document.body)) {
                goingToRow = null;
                return;
            }

            // Of the rows it has by now: a report can be read again meanwhile, with fewer.
            const wanted = Math.max(2, Math.min(number, Number(grid.getAttribute("aria-rowcount"))));
            const away = row => Math.abs(Number(row.getAttribute("aria-rowindex")) - wanted);
            const nearest = lineRows(grid).reduce((near, row) => near && away(near) <= away(row) ? near : row, null);
            if (nearest && away(nearest) > 0 && Date.now() < giveUpAt) {
                tinapayan.scrollRowIntoView(grid.tBodies[0], wanted - 2, nearest.getBoundingClientRect().height);
                requestAnimationFrame(look);
                return;
            }

            goingToRow = null;
            const target = nearest && inRow(nearest);
            if (!target) {
                return;
            }

            goToCell(target);
            for (const action of going.keys) {
                run(action, contextOf(document.activeElement), document.activeElement);
            }
        };
        look();
    }

    // The nearest Remove button after the table, which takes the line picked: the one with the cursor.
    function removeButtonFor(grid) {
        for (let ancestor = grid.parentElement; ancestor && ancestor !== document.body; ancestor = ancestor.parentElement) {
            const buttons = [...ancestor.querySelectorAll("button.remove-line")];
            if (buttons.length > 0) {
                return buttons.find(button => grid.compareDocumentPosition(button) & Node.DOCUMENT_POSITION_FOLLOWING) || buttons[0];
            }
        }
        return null;
    }

    function removeLine(grid, row, rowIndex, column) {
        const button = removeButtonFor(grid);
        if (row.classList.contains("add-row") || !button || button.disabled) {
            return;
        }

        button.click();

        // The cursor goes to the line that took its place, once the table has been drawn without it.
        setTimeout(() => {
            if (!document.body.contains(grid)) {
                return;
            }
            const rows = lineRows(grid);
            const next = rows[Math.min(rowIndex, rows.length - 1)];
            const target = next && controlInColumn(next, column, 0);
            if (target) {
                focusQuietly(target);
            }
        }, 200);
    }

    // ---- A grid of rows to pick from (PickGrid, an SfGrid). ----

    function pickGridKey(grid, element, action) {
        if (action === "NextControl" || action === "PreviousControl") {
            stepControl(element, action === "NextControl" ? 1 : -1, grid);
            return;
        }

        const rows = gridRows(grid);
        if (rows.length === 0) {
            return;
        }

        const current = rows.findIndex(isPickedRow);
        let next;
        switch (action) {
            case "Down": next = Math.min(current + 1, rows.length - 1); break;
            case "Up": next = Math.max(current - 1, 0); break;
            case "First": next = 0; break;
            case "Last": next = rows.length - 1; break;
            default: return;
        }

        pickGridRow(rows[next]);
    }

    function gridRows(grid) {
        return [...grid.querySelectorAll(".e-gridcontent tr.e-row")];
    }

    function pickGridRow(row) {
        const cell = row.querySelector("td.e-rowcell:not(.e-hide)");
        if (cell) {
            cell.click();
            cell.focus({ preventScroll: true });
            row.scrollIntoView({ block: "nearest" });
        }
    }

    function isPickedRow(row) {
        return row.getAttribute("aria-selected") === "true" || row.querySelector("td.e-selectionbackground") !== null;
    }

    // ---- Search, screens, undo. ----

    function search() {
        const box = [...scope().querySelectorAll(".list-search input, input.list-search, input[placeholder^='Search' i]")].find(isVisible);
        if (box) {
            box.focus();
            box.select();
        }
    }

    // The next of the window's tabs (1) or the one before (-1), round from the last to the first; in an app without them, the next
    // screen down the activity bar or the one above, its Settings passed over. While Settings is open, its own tabs, and nothing while a question is up over it: a dialog in most of the
    // apps, a screen with its tabs as links in one.
    function stepScreen(delta) {
        const settings = document.querySelector(".settings-dialog.e-popup-open");
        if (settings) {
            const tabs = scope() === settings ? [...settings.querySelectorAll(".settings-tab")] : [];
            const current = tabs.findIndex(tab => tab.classList.contains("active"));
            tabs[(Math.max(current, 0) + delta + tabs.length) % tabs.length]?.click();
            return;
        }

        const settingsScreen = [...document.querySelectorAll(".settings-tabs a")];
        if (settingsScreen.length > 0) {
            const current = settingsScreen.findIndex(tab => tab.classList.contains("active"));
            settingsScreen[(Math.max(current, 0) + delta + settingsScreen.length) % settingsScreen.length].click();
            return;
        }

        const tabs = [...document.querySelectorAll(".workspace-tabs .record-tab-link")];
        const screens = tabs.length > 0 ? tabs : [...document.querySelectorAll("a.activity-item:not([href='settings'])")];
        if (screens.length === 0) {
            return;
        }

        const current = screens.findIndex(screen => screen.classList.contains("active") || screen.ariaCurrent === "page");
        screens[current < 0 ? (delta > 0 ? 0 : screens.length - 1) : (current + delta + screens.length) % screens.length].click();
    }

    function navigate(url) {
        window.Blazor.navigateTo(new URL(url, document.baseURI).href);
    }

    // Ctrl+Z and Ctrl+Y, which the screen's own undo keys (UndoKeys) answer.
    function undo(redo) {
        press(document.activeElement || document.body, redo ? "y" : "z", { ctrlKey: true });
    }

    // ---- f: labels on what can be clicked. ----

    // What shows of an element: the part of its box in the window and in each pane it scrolls in. Scrolled out of its pane, it has
    // its box in the window still, under what's beside the pane, and its label came over that one's.
    function shownPart(element) {
        const box = element.getBoundingClientRect();
        let [left, top, right, bottom] = [Math.max(box.left, 0), Math.max(box.top, 0), Math.min(box.right, innerWidth), Math.min(box.bottom, innerHeight)];
        let { position } = getComputedStyle(element);
        for (let at = element.parentElement; at && at !== document.body && position !== "fixed"; at = at.parentElement) {
            const style = getComputedStyle(at);

            // The tooltips' element has no box to cut by, though it has its parent's styles (Tooltips). And what opens over a pane
            // from inside it isn't cut by it: it's placed by something further out.
            if (style.display === "contents" || (position === "absolute" && style.position === "static")) {
                continue;
            }
            if (style.overflow !== "visible") {
                const pane = at.getBoundingClientRect();
                [left, top, right, bottom] = [Math.max(left, pane.left), Math.max(top, pane.top), Math.min(right, pane.right), Math.min(bottom, pane.bottom)];
            }
            position = style.position;
        }
        return { left, top, width: right - left, height: bottom - top };
    }

    // Whether enough of an element shows to be labelled: half of it, or 3 px of one that's bigger. A sliver at a pane's edge is nothing
    // to see, and its label would be over what's past the edge; a picker of several has a box a pixel high once something is ticked.
    function isShown(element) {
        const box = element.getBoundingClientRect();
        const part = shownPart(element);
        const isEnough = (shown, whole) => shown > 0 && shown >= Math.min(whole / 2, 3);
        return isEnough(part.width, box.width) && isEnough(part.height, box.height);
    }

    function hintTargets() {
        const root = scope();
        const found = [...root.querySelectorAll(HINT_TARGETS)];

        // A dropdown's list and a row's menu open outside the dialog or page they belong to.
        if (root !== document.body) {
            found.push(...document.querySelectorAll(".e-popup-open .e-list-item, .tree-menu li"));
        }

        const visible = found.filter(element => !element.disabled && element.type !== "hidden" && element.type !== "file"
            && !isOutOfReach(element) && isVisible(element) && isShown(element));

        // One label for a button, a tab or a check box, not one more for what's inside it.
        const set = new Set(visible);
        return visible.filter(element => {
            const wrapper = element.parentElement && element.parentElement.closest(HINT_WRAPPERS);
            return !(wrapper && set.has(wrapper));
        });
    }

    async function showHints() {
        const targets = hintTargets();
        if (targets.length === 0) {
            return;
        }

        const layer = document.createElement("div");
        layer.className = "vim-layer vim-hints";
        document.body.appendChild(layer);
        hints = { items: [], typed: "", layer };
        const mine = hints;

        const labels = await dotNet.invokeMethodAsync("HintLabelsFor", targets.length);
        if (hints !== mine) {
            return;
        }

        // Every position read before any label goes in: a read after a change makes the page lay itself out again, once
        // per label. The labels are put together off the page and added at once.
        const parts = targets.map(element => shownPart(element));
        const tags = document.createDocumentFragment();
        targets.forEach((element, index) => {
            const part = parts[index];
            const tag = document.createElement("span");
            tag.className = "vim-hint";
            tag.textContent = labels[index];
            tag.style.left = Math.min(part.left, innerWidth - 30) + "px";
            tag.style.top = part.top + "px";
            tags.appendChild(tag);
            mine.items.push({ label: labels[index], element, tag });
        });
        layer.appendChild(tags);
    }

    function closeHints() {
        if (hints) {
            hints.layer.remove();
            hints = null;
        }
    }

    function hintKey(event, isEscape) {
        if (isEscape) {
            closeHints();
            return;
        }

        if (event.key === "Backspace") {
            hints.typed = hints.typed.slice(0, -1);
        } else if (event.key.length === 1 && !event.ctrlKey && !event.altKey && !event.metaKey) {
            hints.typed += event.key.toLowerCase();
        } else if (["Shift", "Control", "Alt", "Meta"].includes(event.key)) {
            return;
        } else {
            closeHints();
            return;
        }

        const typed = hints.typed;
        const matching = hints.items.filter(item => item.label.startsWith(typed));
        if (matching.length === 0) {
            closeHints();
            return;
        }

        const exact = matching.find(item => item.label === typed);
        if (exact) {
            closeHints();
            activate(exact.element);
            return;
        }

        for (const item of hints.items) {
            const matches = item.label.startsWith(typed);
            item.tag.hidden = !matches;
            if (matches) {
                item.tag.innerHTML = `<b>${typed}</b>${item.label.slice(typed.length)}`;
            }
        }
    }

    // Clicks what a label was on; a field is typed into instead.
    function activate(element) {
        if (!document.body.contains(element)) {
            return;
        }

        if (isEditable(element)) {
            element.focus();
            element.select();
            setMode("INSERT");
        } else if (element.matches(".e-checkbox-wrapper")) {
            (element.querySelector("input") || element).click();
        } else if (element.matches(".e-toolbar-item")) {
            (element.querySelector(".e-tab-wrap") || element).click();
        } else if (element.matches("tr.e-row")) {
            (element.querySelector("td.e-rowcell:not(.e-hide)") || element).click();
        } else if (element.matches(PICKED_ROWS)) {
            focusQuietly(element);
            element.click();
        } else if (element.matches("[role=treeitem]")) {
            element.click();
            const tree = element.closest(".folder-tree");
            if (tree) {
                focusQuietly(tree);
            }
        } else {
            if (element.tabIndex >= 0) {
                focusQuietly(element);
            }
            element.click();
        }
    }

    // ---- The command line. ----

    function openBar() {
        clearFlash();
        const element = document.createElement("div");
        element.className = "vim-layer vim-bar";
        element.innerHTML = '<span class="vim-bar-colon">:</span><input type="text" spellcheck="false" autocomplete="off" aria-label="Command">';
        document.body.appendChild(element);
        bar = { element, input: element.querySelector("input"), before: document.activeElement };
        bar.input.focus();
    }

    // Ctrl+R = while typing (Vim's expression register): a sum typed in the bar, whose answer goes into the field or
    // cell where the caret is, over what's selected there, as typing it would.
    function openSumBar(target) {
        clearFlash();
        const element = document.createElement("div");
        element.className = "vim-layer vim-bar vim-sum";
        element.innerHTML = '<span class="vim-bar-colon">=</span><input type="text" spellcheck="false" autocomplete="off" aria-label="Sum"><span class="vim-sum-error"></span>';
        document.body.appendChild(element);
        bar = { element, input: element.querySelector("input"), before: target, sum: true };
        bar.input.focus();
    }

    // Closes the command line and puts the cursor back where it was, without starting to type there; or the sum's bar,
    // back to typing where it was.
    function closeBar() {
        if (!bar) {
            return;
        }

        const { before, sum } = bar;
        bar.element.remove();
        bar = null;
        if (before instanceof HTMLElement && before !== document.body && document.body.contains(before)) {
            focusQuietly(before);
        }
        setMode(sum ? "INSERT" : "NORMAL");
    }

    async function runSum() {
        const { input, before, element } = bar;
        const decimals = before?.dataset?.decimals;
        const result = await dotNet.invokeMethodAsync("EvaluateSum", input.value, decimals === undefined ? null : Number(decimals));
        if (!bar || bar.input !== input) {
            return;
        }
        if (result.error) {
            element.querySelector(".vim-sum-error").textContent = result.error;
            return;
        }

        closeBar();
        if (isEditable(before)) {
            const start = before.selectionStart ?? before.value.length;
            const end = before.selectionEnd ?? start;
            before.setRangeText(result.answer, start, end, "end");
            before.dispatchEvent(new Event("input", { bubbles: true }));
        }
    }

    function barKey(event, isEscape) {
        event.stopPropagation();
        if (bar.sum) {
            if (isEscape) {
                event.preventDefault();
                closeBar();
            } else if (event.key === "Enter") {
                event.preventDefault();
                runSum();
            } else {
                bar.element.querySelector(".vim-sum-error").textContent = "";
            }
            return;
        }
        if (isEscape) {
            event.preventDefault();
            closeBar();
        } else if (event.key === "Enter") {
            event.preventDefault();
            const line = bar.input.value;
            closeBar();
            runLine(line);
        }
    }

    async function runLine(line) {
        const result = await dotNet.invokeMethodAsync("RunCommandLine", line);
        if (result.help) {
            showSheet();
        } else if (result.url) {
            navigate(result.url);
        } else if (result.message) {
            showFlash(result.message);
        }
    }

    function showFlash(message) {
        clearFlash();
        flash = document.createElement("div");
        flash.className = "vim-layer vim-bar vim-flash";
        flash.textContent = message;
        document.body.appendChild(flash);
        flashTimer = setTimeout(clearFlash, 5000);
    }

    function clearFlash() {
        if (flash) {
            clearTimeout(flashTimer);
            flash.remove();
            flash = null;
        }
    }

    // ---- ?: the keys for wherever the cursor is. ----

    function showSheet() {
        closeSheet();
        const context = rowLeft() ? "Table" : contextOf(document.activeElement);
        const here = bindings.filter(binding => !binding.anywhere && binding.where.includes(context));
        const anywhere = bindings.filter(binding => binding.anywhere);
        const rows = list => list.map(item => `<dt>${escapeHtml(item.keys || item.usage)}</dt><dd>${escapeHtml(item.description)}</dd>`).join("");

        sheet = document.createElement("div");
        sheet.className = "vim-layer vim-sheet";
        sheet.innerHTML = `
            <div class="vim-sheet-card" role="dialog" aria-label="Vim keys">
                <h2>Vim keys</h2>
                <div class="vim-sheet-columns">
                    <section><h3>Here: ${CONTEXT_NAMES[context]}</h3><dl>${rows(here)}</dl></section>
                    <section><h3>Anywhere</h3><dl>${rows(anywhere)}</dl></section>
                    <section><h3>Commands, after :</h3><dl>${rows(commands)}</dl></section>
                </div>
                <p>Esc, q or ? closes this.</p>
            </div>`;
        document.body.appendChild(sheet);
    }

    function closeSheet() {
        if (sheet) {
            sheet.remove();
            sheet = null;
        }
    }

    function escapeHtml(text) {
        return text.replace(/[&<>"]/g, character => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;" }[character]));
    }

    // ---- Reading the keys. ----

    function run(action, context, element) {
        const going = goingToRow;
        goingToRow = null;
        switch (action) {
            case "Hints": showHints(); return;
            case "Search": search(); return;
            case "NextTab": stepScreen(1); return;
            case "PreviousTab": stepScreen(-1); return;
            case "Back": (window.tinapayanHistory ?? history).back(); return;
            case "Forward": (window.tinapayanHistory ?? history).forward(); return;
            case "Undo": undo(false); return;
            case "CommandLine": openBar(); return;
            case "CheatSheet": showSheet(); return;
        }

        // For a table still on its way to a row: it waits until that has the cursor.
        if (going) {
            going.keys.push(action);
            goingToRow = going;
            return;
        }

        if (context === "Tree") {
            const tree = element.closest(".folder-tree");
            if (action === "NextControl" || action === "PreviousControl") {
                stepControl(tree, action === "NextControl" ? 1 : -1, tree);
            } else if (TREE_KEYS[action]) {
                press(tree, TREE_KEYS[action]);
            }
            return;
        }

        if (context === "Table") {
            const lines = lineGridOf(element);
            if (lines) {
                lineGridKey(lines, element, action);
            } else {
                pickGridKey(pickGridOf(element), element, action);
            }
            return;
        }

        if (context === "Field") {
            switch (action) {
                case "Down": case "NextControl": stepControl(element, 1); break;
                case "Up": case "PreviousControl": stepControl(element, -1); break;
                case "Left": case "Right": case "LineStart": case "LineEnd": moveCaret(element, action); break;
                case "Insert": startTyping(element, "caret"); break;
                case "Append": startTyping(element, "after"); break;
                case "InsertAtStart": startTyping(element, "start"); break;
                case "AppendAtEnd": startTyping(element, "end"); break;
                case "Change": startTyping(element, "over"); break;
            }
            return;
        }

        switch (action) {
            case "Down": case "NextControl": stepControl(element, 1); break;
            case "Up": case "PreviousControl": stepControl(element, -1); break;
            case "Left": press(element || document.body, "ArrowLeft"); break;
            case "Right": press(element || document.body, "ArrowRight"); break;
        }
    }

    // One typed character: it completes a key, starts a two-key one (gg, gt, dd, cc), or means nothing, which drops
    // whatever was half typed, as Vim's own gx does.
    function feed(key, context, element) {
        const typed = pending + key;
        const binding = bindings.find(candidate => candidate.typed && candidate.keys === typed && (candidate.anywhere || candidate.where.includes(context)));
        if (binding) {
            pending = "";
            run(binding.action, context, element);
        } else if (!pending && bindings.some(candidate => candidate.typed && candidate.keys.length === 2 && candidate.keys[0] === key)) {
            pending = key;
        } else {
            pending = "";
        }
    }

    function onKeyDown(event) {
        // A key the keys pressed themselves (press) is the control's to answer.
        if (!on || !event.isTrusted) {
            return;
        }

        const control = event.ctrlKey && !event.altKey && !event.metaKey;
        const isEscape = event.key === "Escape" || (control && event.key === "[");

        if (sheet) {
            swallow(event);
            if (isEscape || event.key === "q" || event.key === "?") {
                closeSheet();
            }
            return;
        }

        if (bar) {
            if (bar.element.contains(event.target)) {
                barKey(event, isEscape);
                return;
            }
            closeBar();
        }

        clearFlash();

        if (hints) {
            swallow(event);
            hintKey(event, isEscape);
            return;
        }

        // While a dialog is open the keys are for it, wherever the cursor was left: the list behind it isn't moved
        // through, and Esc closes it.
        let element = document.activeElement;
        const dialog = scope();
        if (dialog !== document.body && !(element instanceof HTMLElement && (dialog.contains(element) || element.closest(".e-popup-open")))) {
            element = null;
            if (event.key === "Escape") {
                swallow(event);
                press(dialog, "Escape");
                return;
            }
        }

        // Down and up an open list, with the hands where they are.
        if (control && !event.shiftKey && popupIsOpen()) {
            const key = event.key.toLowerCase();
            if (key === "j" || key === "n" || key === "k" || key === "p") {
                swallow(event);
                press(element || document.body, key === "j" || key === "n" ? "ArrowDown" : "ArrowUp");
                return;
            }
        }

        if (mode === "INSERT") {
            if (register) {
                register = false;
                if (event.key === "=") {
                    swallow(event);
                    openSumBar(element);
                    return;
                }
            }
            if (control && !event.shiftKey && event.key.toLowerCase() === "r" && isEditable(element)) {
                swallow(event);
                register = true;
                return;
            }
            if (isEscape) {
                // Typing stops, and what was typed stays. An open list closes first; a window closes on the next Esc.
                // A window whose own keys all work while typing (Find, marked closes-on-first-esc) closes on this one,
                // as with the keys off, since a stop in NORMAL would only cost a key there: the Esc goes on to it, or
                // for Ctrl+[ one is raised.
                if (!popupIsOpen() && dialog.closest(".closes-on-first-esc")) {
                    setMode("NORMAL");
                    if (event.key !== "Escape") {
                        swallow(event);
                        press(element || dialog, "Escape");
                    }
                    return;
                }

                // The key the list is given bubbles: a Syncfusion list hears keys through Blazor, which listens at the
                // page's root, so one that didn't bubble left the list open. A Syncfusion window around the list
                // hears it too, but doesn't close on an Esc while a list is open.
                swallow(event);
                if (popupIsOpen()) {
                    press(element, "Escape");
                } else {
                    commit(element);
                }
                setMode("NORMAL");
            }
            return;
        }

        if (isEscape) {
            pending = "";
            if (event.key !== "Escape") {
                swallow(event);
                press(element || (dialog !== document.body ? dialog : document.body), "Escape");
            }
            return;
        }

        if (control && !event.shiftKey && event.key.toLowerCase() === "r") {
            swallow(event);
            undo(true);
            return;
        }

        if (event.ctrlKey || event.altKey || event.metaKey) {
            return;
        }

        // Letters don't type in NORMAL, and nor do the keys that rub out.
        if (event.key === "Backspace" || event.key === "Delete") {
            if (isEditable(element)) {
                swallow(event);
            }
            return;
        }

        // Space still presses a button or ticks a box; Enter, Tab and the arrows are never the keys'.
        if (event.key.length !== 1 || (event.key === " " && !isEditable(element))) {
            return;
        }

        // A table on its way to a row has the keys, though the row that had the cursor may be gone, and so has one scrolled away
        // from its row with the cursor.
        swallow(event);
        const left = rowLeft();
        feed(event.key, left || (goingToRow && element === document.body) ? "Table" : contextOf(element), left ? left.grid.tBodies[0] : element);
    }

    // A field that takes the cursor by a click or Tab is typed into; anything else ends the typing.
    function onFocusIn(event) {
        if (!on || (bar && bar.element.contains(event.target))) {
            return;
        }

        const row = event.target.closest(".line-grid.rows-in-view > tbody > tr");
        lastRow = row && { grid: row.closest(".line-grid"), row, number: Number(row.getAttribute("aria-rowindex")), column: columnOf(event.target) };

        if (isEditable(event.target)) {
            if (!selfFocus) {
                setMode("INSERT");
            }
        } else if (mode === "INSERT") {
            setMode("NORMAL");
        }
    }

    function onFocusOut() {
        setTimeout(() => {
            if (on && !bar && mode === "INSERT" && !isEditable(document.activeElement)) {
                setMode("NORMAL");
            }
        }, 0);
    }

    // Clicking the field the cursor is already in starts typing too.
    function onMouseDown(event) {
        if (on && mode === "NORMAL" && isEditable(event.target)) {
            setMode("INSERT");
        }
        if (hints) {
            closeHints();
        }
    }

    function closeEverything() {
        goingToRow = null;
        lastRow = null;
        closeHints();
        closeSheet();
        clearFlash();
        if (bar) {
            bar.element.remove();
            bar = null;
        }
    }

    return {
        // Turns the keys on, with the key table and the command list.
        enable(reference, keys, commandList) {
            dotNet = reference;
            bindings = keys;
            commands = commandList;
            if (!on) {
                on = true;
                document.addEventListener("keydown", onKeyDown, true);
                document.addEventListener("focusin", onFocusIn, true);
                document.addEventListener("focusout", onFocusOut, true);
                document.addEventListener("mousedown", onMouseDown, true);
            }
            setMode(isEditable(document.activeElement) ? "INSERT" : "NORMAL");
        },

        // Remembers where the cursor is and whether it was typing, for something that has to take it away for a moment
        // (undo leaves the field so the step shows in it). The function returned puts it back as it was, keys on or off:
        // in the same control, or, where the step drew a table's lines afresh, in the same cell of the same table, or, where
        // a save drew a new record's boxes afresh, in the box with the same id.
        holdCursor() {
            const element = document.activeElement;
            const was = mode;
            const grid = element instanceof HTMLElement ? lineGridOf(element) : null;
            const place = grid && {
                grid: [...document.querySelectorAll(".line-grid")].indexOf(grid),
                row: [...grid.tBodies[0].rows].indexOf(element.closest("tr")),
                column: columnOf(element),
            };
            return () => {
                let target = element instanceof HTMLElement && element !== document.body && document.body.contains(element) ? element : null;
                if (!target && element?.id) {
                    target = document.getElementById(element.id);
                }
                if (!target && place) {
                    const table = document.querySelectorAll(".line-grid")[place.grid];
                    const rows = table ? lineRows(table) : [];
                    const row = rows[Math.min(place.row, rows.length - 1)];
                    target = row ? controlInColumn(row, place.column, 0) : null;
                }
                if (target) {
                    focusQuietly(target);
                    if (on) {
                        setMode(was === "INSERT" && isEditable(target) ? "INSERT" : "NORMAL");
                    }
                }
            };
        },

        // Puts the cursor in a control that takes the place of the one that has it, the mode staying as it was: a picker's
        // combo box, made once its look-alike had the cursor (PickField's Deferred). A move the keys made stays a move.
        focusKeepingMode(element) {
            focusQuietly(element);
        },

        disable() {
            if (on) {
                document.removeEventListener("keydown", onKeyDown, true);
                document.removeEventListener("focusin", onFocusIn, true);
                document.removeEventListener("focusout", onFocusOut, true);
                document.removeEventListener("mousedown", onMouseDown, true);
            }
            on = false;
            closeEverything();
            setMode("NORMAL");
        },
    };
})();
