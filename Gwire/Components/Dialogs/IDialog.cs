using Gwire.Models;

namespace Gwire.Components.Dialogs;

/// <summary>
/// A dialog that <see cref="Services.DialogService"/> can open.
/// </summary>
public interface IDialog<TResult>
{
    /// <summary>
    /// Shows the dialog and returns its result or a cancel after it has closed.
    /// </summary>
    Task<DialogResult<TResult>> ShowAsync();
}
