namespace ParentalControl.Tracking;

// The user is the one of the active Windows session when the request was blocked; rows written
// before users were recorded have empty values.
public sealed record TrackingRecord(
    DateTimeOffset Timestamp,
    string Domain,
    string Category,
    string Source,
    bool Blocked,
    string UserSid = "",
    string UserName = "");
