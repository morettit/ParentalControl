namespace ParentalControl.Tracking;

public sealed record TrackingRecord(
    DateTimeOffset Timestamp,
    string Domain,
    string Category,
    string Source,
    bool Blocked);
