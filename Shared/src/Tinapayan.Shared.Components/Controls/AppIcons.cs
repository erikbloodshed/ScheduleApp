using System.Collections.Frozen;
using Tinapayan.Shared.Presentation.Screens;

namespace Tinapayan.Shared.Components.Controls;

/// <summary>
/// The Bootstrap icon each of the apps' icons is drawn with (docs/adr/0016-bootstrap-icons.md), by its name on
/// https://icons.getbootstrap.com, from the font in wwwroot/bootstrap-icons. <see cref="Icon"/> draws one; a row drawn
/// hundreds of times (a tree's) puts <see cref="CssOf"/> on a span itself, without a component per row.
/// </summary>
public static class AppIcons
{
    public static string NameOf(AppIcon icon) => icon switch
    {
        AppIcon.Add => "plus-lg",
        AppIcon.Save => "floppy",
        AppIcon.Undo => "arrow-counterclockwise",
        AppIcon.Redo => "arrow-clockwise",
        AppIcon.Apply => "check-lg",
        AppIcon.Delete => "trash",
        AppIcon.Remove => "dash-circle",
        AppIcon.Cancel => "x-lg",
        AppIcon.Edit => "pencil",
        AppIcon.Rename => "input-cursor-text",
        AppIcon.Calculate => "calculator",
        AppIcon.Copy => "copy",
        AppIcon.Link => "link-45deg",
        // The set has no broken link.
        AppIcon.Unlink => "x-circle",
        AppIcon.MoveUp => "arrow-up",
        AppIcon.MoveDown => "arrow-down",
        AppIcon.Move => "arrow-left-right",
        AppIcon.Settings => "gear",
        AppIcon.Columns => "layout-three-columns",
        AppIcon.Print => "printer",
        AppIcon.Restore => "clock-history",
        AppIcon.Reopen => "unlock",
        AppIcon.Folder => "folder2",
        AppIcon.FolderOpen => "folder2-open",
        AppIcon.NewFolder => "folder-plus",
        AppIcon.ExportToExcel => "file-earmark-excel",
        AppIcon.ExportToPdf => "file-earmark-pdf",
        // Raw Materials' own: what Make In-House Ingredient and Move to In-House make is a raw material (a house read as Home).
        AppIcon.InHouse => "basket",
        AppIcon.Composite => "boxes",
        AppIcon.RawMaterials => "basket",
        AppIcon.SubRecipes => "layers",
        AppIcon.Products => "cake2",
        AppIcon.ProductList => "grid",
        AppIcon.Reports => "bar-chart",
        AppIcon.SalesReports => "graph-up",
        AppIcon.PriceSimulator => "tags",
        AppIcon.Section => "list-ul",
        AppIcon.Packaging => "box-seam",
        AppIcon.Expanded => "chevron-down",
        AppIcon.Collapsed => "chevron-right",
        AppIcon.ExpandAll => "arrows-expand",
        AppIcon.CollapseAll => "arrows-collapse",
        AppIcon.CurrentRow => "caret-right-fill",
        AppIcon.DragHandle => "grip-vertical",
        AppIcon.Search => "search",
        AppIcon.Filter => "funnel",
        AppIcon.Filtered => "funnel-fill",
        AppIcon.Warning => "exclamation-triangle",
        AppIcon.Back => "arrow-left",
        AppIcon.Forward => "arrow-right",
        AppIcon.ScrollLeft => "chevron-left",
        AppIcon.ScrollRight => "chevron-right",
        AppIcon.Download => "download",
        AppIcon.Upload => "upload",
        AppIcon.Lock => "lock",
        AppIcon.Cut => "scissors",
        AppIcon.Paste => "clipboard",
        AppIcon.Prepare => "list-check",
        AppIcon.Plan => "calendar3",
        AppIcon.Packs => "bag",
        AppIcon.Mixes => "layers",
        AppIcon.Groups => "collection",
        AppIcon.Orders => "file-earmark-text",
        AppIcon.StandingOrders => "calendar2-week",
        AppIcon.BatchSheets => "journal-text",
        AppIcon.DailyChecks => "clipboard2-check",
        AppIcon.Stock => "boxes",
        AppIcon.Batches => "grid-3x3-gap",
        AppIcon.Sync => "arrow-repeat",
        AppIcon.Refresh => "arrow-repeat",
        AppIcon.SalesOrders => "receipt",
        AppIcon.Customers => "people",
        AppIcon.Items => "box-seam",
        AppIcon.Suppliers => "truck",
        AppIcon.PurchaseOrders => "cart3",
        AppIcon.Receiving => "box-arrow-in-down",
        AppIcon.Requisitions => "clipboard-check",
        AppIcon.Returns => "arrow-return-left",
        AppIcon.StockControl => "sliders",
        AppIcon.Menu => "list",
        AppIcon.Home => "house",
        AppIcon.Reset => "eraser",
        AppIcon.Account => "person",
        AppIcon.About => "info-circle",
        AppIcon.Preview => "eye",
        _ => throw new ArgumentOutOfRangeException(nameof(icon), icon, null),
    };

    // Each icon's classes, put together once.
    private static readonly FrozenDictionary<AppIcon, string> Classes =
        Enum.GetValues<AppIcon>().ToFrozenDictionary(icon => icon, icon => "glyph bi bi-" + NameOf(icon));

    /// <summary>The classes that draw <paramref name="icon"/> on a span: the app's glyph, and Bootstrap's icon.</summary>
    public static string CssOf(AppIcon icon) => Classes[icon];
}
