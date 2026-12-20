using ParentalControl.Configuration;
using ParentalControl.Management;

namespace ParentalControl.Platform;

// Forgets the DNS answers given before a change of blocks or of the user at the computer.
public interface IDnsCacheFlusher
{
    Task FlushAsync();
}

// Turns off the secure DNS of the browsers for the filtered accounts and reports where it is in
// force, for status.json.
public interface IBrowserPolicyEnforcer
{
    BrowserPolicyStatus Refresh(UserFilterOptions users, IEnumerable<string?> signedInSids);

    // Undoes every change, for example when the protection is removed.
    BrowserPolicyCleanup RemoveAll();
}

// How the undo went: the accounts whose browsers had their policies removed, and those whose
// policies could not be removed.
public sealed record BrowserPolicyCleanup(int Cleaned, IReadOnlyList<string> Failed);