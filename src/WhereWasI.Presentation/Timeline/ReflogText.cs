using WhereWasI.Application.Timelines;
using WhereWasI.Domain;

namespace WhereWasI.Presentation.Timeline;

/// <summary>
/// Plain-language titles for reflog entries on the timeline, e.g. "Switched to feature/x" or "Rebased feature/x".
/// </summary>
/// <remarks>
/// The wording comes from <see cref="ReflogDescriber"/>, shared with the command line and the Markdown export, so the
/// timeline and a copied standup note say the same thing. The short SHA appears in the event's detail line, so titles
/// only mention it when there is nothing better to name (a detached checkout, a pull, an amend).
/// </remarks>
internal static class ReflogText
{
    /// <summary>Plain-text wording without the hash after a named target: the event's detail line shows the hash.</summary>
    private static readonly ReflogFormat TitleFormat = ReflogFormat.PlainText with { ShaAfterRef = false };

    /// <summary>Describes a reflog entry in a few words, for the event title.</summary>
    /// <param name="entry">The reflog entry.</param>
    /// <returns>The title, e.g. "Switched to feature/x", "Amended a1b2c3d: Fix login" or "Pulled, now at a1b2c3d".</returns>
    public static string Title(ReflogEntry entry) => ReflogDescriber.Describe(entry, TitleFormat);

    /// <summary>Replaces line breaks with spaces, so a message always fits the one-line detail.</summary>
    /// <param name="text">The raw text.</param>
    /// <returns>The text on one line.</returns>
    public static string SingleLine(string text) => ReflogDescriber.SingleLine(text);

    /// <summary>A short name for the action, used as the event icon's tooltip, e.g. "Branch switch" or "Rebase".</summary>
    /// <param name="action">The reflog action.</param>
    /// <returns>The name; "Branch activity" for an action this version does not know.</returns>
    public static string ActionLabel(ReflogAction action) => action switch
    {
        ReflogAction.Checkout => "Branch switch",
        ReflogAction.Reset => "Reset",
        ReflogAction.Rebase => "Rebase",
        ReflogAction.Amend => "Amend",
        ReflogAction.Merge => "Merge",
        ReflogAction.Pull => "Pull",
        ReflogAction.CherryPick => "Cherry-pick",
        _ => "Branch activity",
    };

}
