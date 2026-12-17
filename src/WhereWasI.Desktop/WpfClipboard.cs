using System.Runtime.InteropServices;
using System.Windows;
using WhereWasI.Presentation.Common;

namespace WhereWasI.Desktop;

/// <summary>WPF implementation of <see cref="IClipboard"/>, using the Windows clipboard.</summary>
internal sealed class WpfClipboard : IClipboard
{
    /// <summary>Copies <paramref name="text"/> to the clipboard. Must be called on the UI thread.</summary>
    /// <param name="text">The text to copy.</param>
    /// <returns>False when the clipboard stayed locked by another program; true otherwise.</returns>
    /// <remarks>
    /// <see cref="Clipboard.SetText(string)"/> already retries a few times when another program holds the
    /// clipboard, then throws a <see cref="COMException"/> (an <see cref="ExternalException"/>), which is reported
    /// as false instead.
    /// </remarks>
    public bool TrySetText(string text)
    {
        try
        {
            Clipboard.SetText(text);
            return true;
        }
        catch (ExternalException)
        {
            return false;
        }
    }
}
