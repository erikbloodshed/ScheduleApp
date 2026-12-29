using Tinapayan.Shared.Presentation.Screens;

namespace Tinapayan.Shared.Components.Controls;

/// <summary>The addresses of a record view (RecordViewBase), for its page and for whoever links to its tabs.</summary>
public static class RecordAddress
{
    /// <summary>
    /// The address of <paramref name="tab"/> in the view at <paramref name="root"/>: a saved record's by its id
    /// (sub-recipes/42), a new one's by the tab's own number (sub-recipes/new/3), or the view's own with none.
    /// </summary>
    public static string Of<TForm>(string root, RecordTab<TForm>? tab)
        where TForm : class, ITabForm => tab switch
        {
            null => root,
            { RecordId: > 0 and var id } => Of(root, id, null),
            _ => Of(root, null, tab.Number),
        };

    internal static string Of(string root, int? id, int? number) =>
        id is not null ? $"{root}/{id}" : number is not null ? $"{root}/new/{number}" : root;
}
