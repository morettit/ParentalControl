using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace ParentalControl.Windows;

// One registry value the protection sets in the profile of a filtered account: a string or a
// 32-bit number, as the browsers expect them.
public sealed record BrowserPolicy(string Browser, string KeyPath, string Name, object Value);

// The browser policies that close the ways around the DNS filter. The browsers read them from
// Software\Policies in the profile of the account that runs them, so they apply per account.
public static class BrowserPolicies
{
    public const string Chrome = "Chrome";
    public const string Edge = "Edge";
    public const string Firefox = "Firefox";
    public const string Brave = "Brave";
    public const string Vivaldi = "Vivaldi";
    public const string Chromium = "Chromium";
    public const string Opera = "Opera";

    // ALL APPLICATION PACKAGES, which reads the policies keys of a profile like RESTRICTED.
    private const string AllApplicationPackagesSid = "S-1-15-2-1";

    public static IReadOnlyList<BrowserPolicy> All { get; } =
    [
        new(Chrome, @"Software\Policies\Google\Chrome", "DnsOverHttpsMode", "off"),
        new(Edge, @"Software\Policies\Microsoft\Edge", "DnsOverHttpsMode", "off"),
        new(Brave, @"Software\Policies\BraveSoftware\Brave", "DnsOverHttpsMode", "off"),
        new(Brave, @"Software\Policies\BraveSoftware\Brave", "TorDisabled", 1),
        new(Vivaldi, @"Software\Policies\Vivaldi", "DnsOverHttpsMode", "off"),
        new(Chromium, @"Software\Policies\Chromium", "DnsOverHttpsMode", "off"),
        new(Firefox, @"Software\Policies\Mozilla\Firefox\DNSOverHTTPS", "Enabled", 0),
        new(Firefox, @"Software\Policies\Mozilla\Firefox\DNSOverHTTPS", "Locked", 1)
    ];

    // Browsers whose secure DNS the policies turn off.
    public static bool IsManaged(string browser)
    {
        return All.Any(policy => policy.Browser.Equals(browser, StringComparison.OrdinalIgnoreCase));
    }

    // Names a browser registered under Software\Clients\StartMenuInternet, from the name of its
    // key and its display name. Internet Explorer is left out: it has no secure DNS and is no
    // longer available on current Windows versions.
    public static string? Identify(string keyName, string? displayName)
    {
        var text = $"{keyName} {displayName}";
        if (Mentions(text, "iexplore") || Mentions(text, "internet explorer"))
        {
            return null;
        }

        // The display name decides first: some key names end with a random suffix.
        return FindKnown(displayName)
               ?? FindKnown(keyName)
               ?? (string.IsNullOrWhiteSpace(displayName) ? keyName.Trim() : displayName.Trim());
    }

    // The keys created for the policies can be read, but not changed or deleted, by the account
    // they apply to: Software\Policies grants the account full control, so nothing is inherited
    // from it, the protection (SYSTEM) owns them and only it and the administrators can write.
    [SupportedOSPlatform("windows")]
    public static RegistrySecurity CreateKeySecurity(string userSid)
    {
        var security = new RegistrySecurity();
        security.SetOwner(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null));
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        Allow(security, new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), RegistryRights.FullControl);
        Allow(security, new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), RegistryRights.FullControl);
        Allow(security, new SecurityIdentifier(userSid), RegistryRights.ReadKey);
        Allow(security, new SecurityIdentifier(WellKnownSidType.RestrictedCodeSid, null), RegistryRights.ReadKey);
        Allow(security, new SecurityIdentifier(AllApplicationPackagesSid), RegistryRights.ReadKey);
        return security;
    }

    [SupportedOSPlatform("windows")]
    private static void Allow(RegistrySecurity security, SecurityIdentifier identity, RegistryRights rights)
    {
        security.AddAccessRule(new RegistryAccessRule(
            identity,
            rights,
            InheritanceFlags.ContainerInherit,
            PropagationFlags.None,
            AccessControlType.Allow));
    }

    private static string? FindKnown(string? name)
    {
        // Chromium comes before Chrome, which its name contains.
        string[] known = [Edge, Chromium, Chrome, Firefox, Brave, Vivaldi, Opera];
        return name is null ? null : known.FirstOrDefault(browser => Mentions(name, browser));
    }

    private static bool Mentions(string text, string word)
    {
        return text.Contains(word, StringComparison.OrdinalIgnoreCase);
    }
}
