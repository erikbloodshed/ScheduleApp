// What the Menu (Layout/MainMenu.razor) needs of the whole window. On the window, so before the Vim keys, which listen on the
// document and take Esc for a dialog that's open (Settings, under the Menu). Returns an object whose dispose() stops it.
export function watchMenu(dotNet) {
    const stopping = new AbortController();
    const listen = (kind, handler) => window.addEventListener(kind, handler, { capture: true, signal: stopping.signal });
    const tell = method => dotNet.invokeMethodAsync(method).catch(error => console.error("The Menu wasn't told.", error));
    const open = () => document.querySelector(".main-menu");
    const isButton = target => target instanceof Element && target.closest(".menu-button") !== null;

    // F10, from anywhere, a field included, opens and closes it; Esc closes it wherever the cursor is. Settings leaves the title
    // bar in reach, and so the Menu; while any other dialog is open the keys are its own.
    listen("keydown", e => {
        const isF10 = e.key === "F10" && !e.ctrlKey && !e.altKey && !e.shiftKey && !e.metaKey;
        if (!isF10 && !(e.key === "Escape" && open())) {
            return;
        }

        e.preventDefault();
        e.stopPropagation();
        if (!e.repeat && (open() || !document.querySelector(".e-dialog.e-popup-open:not(.settings-dialog)"))) {
            tell("ToggleFromKeyAsync");
        }
    });

    // A press anywhere else closes it, the title bar and a banner included, and so does the cursor arriving anywhere else (Tab past
    // the last entry). Not at its button, which closes it itself.
    const closeIfOutside = e => {
        if (open() && !open().contains(e.target) && !isButton(e.target)) {
            tell("CloseFromPageAsync");
        }
    };
    listen("pointerdown", closeIfOutside);
    listen("focusin", closeIfOutside);

    // Opened under a pointer that lies still, it's entered without being pointed at: said once the pointer is somewhere else.
    let told = null;
    let last = null;
    listen("mousemove", e => {
        const menu = open();
        const moved = last !== null && (e.screenX !== last.x || e.screenY !== last.y);
        last = { x: e.screenX, y: e.screenY };
        if (menu && menu !== told && moved) {
            told = menu;
            tell("PointerMovedAsync");
        }
    });

    return { dispose: () => stopping.abort() };
}
