namespace SportHub.API.Enums
{
    public enum ConversationStatus
    {
        Pending = 0,     // Waiting for staff assigned; public API: OPEN
        InProgress = 1,  // Assigned; public API: OPEN
        Closed = 2,
        Resolved = 3     // Append only: never renumber persisted legacy values.
    }
}
