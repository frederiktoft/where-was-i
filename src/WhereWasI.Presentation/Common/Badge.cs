namespace WhereWasI.Presentation.Common;

public enum BadgeTone
{
    Neutral,
    Info,
    Success,
    Warning,
    Danger,
}

/// <summary>A short label with a semantic color.</summary>
public sealed record Badge(string Text, BadgeTone Tone);
