namespace Gwire.Models;

/// <summary>
/// The result of a dialog; after a cancel the value is the default one of its type.
/// </summary>
public record DialogResult<T>(T? Value, bool WasCanceled);
