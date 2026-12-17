namespace WhereWasI.Presentation.Common;

/// <summary>
/// Semantic meaning of a <see cref="Badge"/>. Views map each tone to a color, so view models never
/// deal with brushes or theme resources.
/// </summary>
public enum BadgeTone
{
    /// <summary>No particular meaning, e.g. untracked files or an approximate timestamp.</summary>
    Neutral,

    /// <summary>Informational, e.g. staged files or stashes.</summary>
    Info,

    /// <summary>Something is in a good state.</summary>
    Success,

    /// <summary>Work that is not safe yet, e.g. unstaged changes or unpushed commits.</summary>
    Warning,

    /// <summary>Needs attention now, e.g. conflicts, a failed scan or a deleted upstream.</summary>
    Danger,
}

/// <summary>
/// A short label with a semantic color, shown as a pill next to timeline events and in the
/// repository list.
/// </summary>
/// <param name="Text">The label shown to the user, e.g. "3 staged" or "unpushed".</param>
/// <param name="Tone">Semantic meaning the view translates into a color.</param>
public sealed record Badge(string Text, BadgeTone Tone);
