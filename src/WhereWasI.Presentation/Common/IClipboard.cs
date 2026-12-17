namespace WhereWasI.Presentation.Common;

/// <summary>
/// Puts text on the system clipboard. Implemented by each front end, so view models can copy text without
/// referencing a UI framework's clipboard API.
/// </summary>
public interface IClipboard
{
    /// <summary>Replaces the clipboard contents with <paramref name="text"/>. Must be called on the UI thread.</summary>
    /// <param name="text">The text to copy.</param>
    /// <returns>False when the clipboard could not be opened, typically because another program holds it; true otherwise.</returns>
    bool TrySetText(string text);
}
