namespace ParentalControl.Platform;

// A session with a signed-in user. Windows numbers its sessions; logind names them, as "2" or "c1".
public sealed record UserSession(
    string SessionId,
    string? UserSid,
    string UserName,
    bool IsActive,
    bool IsConsole);

public interface IUserSessionSource
{
    IReadOnlyList<UserSession> GetSessions();
}

// For a system whose sessions cannot be read yet: nobody is recognised as exempt, so every block
// applies to everyone.
public sealed class NoUserSessions : IUserSessionSource
{
    public IReadOnlyList<UserSession> GetSessions()
    {
        return [];
    }
}