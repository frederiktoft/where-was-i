namespace WhereWasI.Presentation.Timeline;

/// <summary>An entry of the timeline's ticket filter drop-down.</summary>
/// <param name="TicketId">The ticket ID, e.g. "ABC-123"; null for the "All tickets" entry, which does not filter.</param>
/// <param name="Label">The text shown, e.g. "ABC-123 (5)" with the number of matching events, or "All tickets".</param>
public sealed record TicketFilterOption(string? TicketId, string Label);
