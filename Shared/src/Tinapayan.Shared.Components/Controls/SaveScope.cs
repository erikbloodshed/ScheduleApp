namespace Tinapayan.Shared.Components.Controls;

/// <summary>What a <see cref="SaveButton"/> saves.</summary>
public enum SaveScope
{
    /// <summary>All that's typed on the screen, or on the dialog's page.</summary>
    Screen,

    /// <summary>Its own row of a table (a <c>tr</c>).</summary>
    Row,

    /// <summary>Its own card, on a page with others (a <c>.card</c>).</summary>
    Card,
}
