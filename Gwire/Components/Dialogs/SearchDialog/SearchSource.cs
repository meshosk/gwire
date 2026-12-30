namespace Gwire.Components.Dialogs.SearchDialog;

/// <summary>
/// Which items <see cref="SearchDialog{T}"/> shows.
/// </summary>
public enum SearchSource
{
    All,

    /// <summary>
    /// Items from the online catalog.
    /// </summary>
    Online,

    /// <summary>
    /// Items saved locally.
    /// </summary>
    Local
}
