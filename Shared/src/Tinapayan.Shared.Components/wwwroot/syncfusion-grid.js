// What Syncfusion's table script (SfGrid's, sf-grid) leaves undone, for the apps whose syncfusion.js asks for it.

// As a table is drawn, its script has .NET rule off the last row where the rows end above the table's foot (LastRowBorder),
// and never looks at the answer. A table that has gone by then, its screen left at once on a busy PC, is one .NET no longer
// knows, and its refusal came out as an error of the page's: "There is no tracked object with id '42'". No row is left to
// rule off, so that refusal is dropped, and nothing else is: any other failure, this request's or another's, is reported as
// ever. GoneGridTests runs this over Syncfusion's own script, and fails once an upgrade looks at the answer itself, when this
// can go, or moves what's changed here.
//
// To be called once Syncfusion's scripts are in and before Blazor starts, which keeps the functions it has looked up.
export function ignoreGoneGrids() {
    const grid = window.sfBlazor.Grid;
    const initialize = grid.initialize;
    grid.initialize = function (dataId, element, options, dotNet, ...rest) {
        // The table's link to .NET, made for this call: its script keeps it, and asks everything through it.
        if (dotNet) {
            const invoke = dotNet.invokeMethodAsync;
            dotNet.invokeMethodAsync = function (method, ...args) {
                const answer = invoke.call(this, method, ...args);
                return method === "LastRowBorder" ? answer.catch(dropIfGone) : answer;
            };
        }
        return initialize.call(this, dataId, element, options, dotNet, ...rest);
    };
}

function dropIfGone(error) {
    if (!error?.message?.includes("There is no tracked object with id")) {
        throw error;
    }
}
