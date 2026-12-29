namespace Tinapayan.Shared.Presentation.Screens;

/// <summary>
/// The apps' icons, by what each stands for. A screen state names one (a menu item's, a tree row's, a tab's); the screens
/// draw it from Bootstrap Icons (AppIcons picks the icon for each), so an action shows the same icon wherever it's offered.
/// </summary>
public enum AppIcon
{
    Add,
    Save,
    Undo,
    Redo,
    Apply,
    Delete,

    /// <summary>Removes a line from a table, as against Delete, which deletes a record.</summary>
    Remove,
    Cancel,
    Edit,
    Rename,
    Calculate,
    Copy,
    Link,
    Unlink,
    MoveUp,
    MoveDown,

    /// <summary>Moves records to another folder.</summary>
    Move,
    Settings,
    Columns,
    Print,

    /// <summary>Goes back to an earlier version, or to a backup.</summary>
    Restore,

    /// <summary>Opens a closed record again: an open padlock, apart from Restore, which puts a record back as last saved.</summary>
    Reopen,
    Folder,
    FolderOpen,
    NewFolder,
    ExportToExcel,
    ExportToPdf,

    /// <summary>Made in-house: a made ingredient, or a section moved to one.</summary>
    InHouse,

    /// <summary>A composite product, made of other products.</summary>
    Composite,

    // The screens, as the activity bar shows them.
    RawMaterials,
    SubRecipes,
    Products,

    /// <summary>The products as a list to cost, rather than as what's baked.</summary>
    ProductList,
    Reports,

    /// <summary>The sales' reports, whose figures are by day and by customer.</summary>
    SalesReports,
    PriceSimulator,

    /// <summary>A product's sub-recipe section, typed in on its own tab.</summary>
    Section,
    Packaging,

    /// <summary>A folder open on its rows, as its expander shows it.</summary>
    Expanded,

    /// <summary>A folder closed, as its expander shows it.</summary>
    Collapsed,
    ExpandAll,
    CollapseAll,

    /// <summary>The row being edited, as a table's row header marks it.</summary>
    CurrentRow,

    /// <summary>Where a row is dragged by to move it.</summary>
    DragHandle,
    Search,

    /// <summary>A column's filter, in a table's heading.</summary>
    Filter,

    /// <summary>The same while it leaves rows out.</summary>
    Filtered,
    Warning,
    Back,
    Forward,

    /// <summary>Scrolls tabs there's no room for into view: those before the ones showing.</summary>
    ScrollLeft,

    /// <summary>The same for those after them.</summary>
    ScrollRight,
    Download,
    Upload,

    /// <summary>
    /// The title bar's Lock, which puts the sign-in panel over the window (AppLock), and a Products section's Lock, which makes
    /// it only the ingredient of the sections that use it again.
    /// </summary>
    Lock,

    // The Products list's Cut and Paste, which move products and folders as a drag does.
    Cut,
    Paste,

    // The screens, as the activity bar shows them.
    Prepare,

    Plan,

    Packs,

    Mixes,

    Groups,

    Orders,

    StandingOrders,

    BatchSheets,

    DailyChecks,

    Stock,

    Batches,

    /// <summary>Copies another app's recipes into this database again: the title bar's Sync.</summary>
    Sync,

    /// <summary>Reads a screen's lists again.</summary>
    Refresh,

    // The screens, as the activity bar shows them.
    SalesOrders,

    Customers,

    // The screens, as the activity bar shows them.
    Items,

    Suppliers,

    PurchaseOrders,

    Receiving,

    Requisitions,

    Returns,

    StockControl,

    // The Menu, its modules and entries, and the window's tabs.

    /// <summary>The Menu itself, from the title bar.</summary>
    Menu,

    Home,

    /// <summary>Puts the app back as it was installed: Master Reset.</summary>
    Reset,

    /// <summary>The person signed in: My Account.</summary>
    Account,

    About,

    /// <summary>A tab the next record picked takes the place of.</summary>
    Preview,
}
