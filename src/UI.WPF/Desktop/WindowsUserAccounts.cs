using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace ParentalControl.UI.WPF.Desktop;

// The enabled local accounts, read with NetUserEnum. The account running the interface is
// always listed, also when it is a domain or Microsoft Entra account.
public sealed class WindowsUserAccounts : IUserAccounts
{
    private const int InfoLevel = 20;
    private const int NormalAccounts = 2;
    private const int MaxPreferredLength = -1;
    private const int Success = 0;
    private const int MoreData = 234;
    private const int AccountDisabled = 0x0002;

    public UserAccount? Current
    {
        get
        {
            using var identity = WindowsIdentity.GetCurrent();
            return identity.User is { } sid
                ? new UserAccount(sid.Value, AccountName(identity.Name))
                : null;
        }
    }

    public IReadOnlyList<UserAccount> List()
    {
        var accounts = new List<UserAccount>();
        var resume = 0;
        int status;
        do
        {
            status = NetUserEnum(
                null,
                InfoLevel,
                NormalAccounts,
                out var buffer,
                MaxPreferredLength,
                out var read,
                out _,
                ref resume);
            if (status is not (Success or MoreData))
            {
                throw new Win32Exception(status);
            }

            try
            {
                var size = Marshal.SizeOf<UserInfo20>();
                for (var index = 0; index < read; index++)
                {
                    var info = Marshal.PtrToStructure<UserInfo20>(buffer + index * size);
                    if ((info.Flags & AccountDisabled) == 0 && ResolveSid(info.Name) is { } sid)
                    {
                        accounts.Add(new UserAccount(
                            sid,
                            string.IsNullOrWhiteSpace(info.FullName) ? info.Name : info.FullName));
                    }
                }
            }
            finally
            {
                NetApiBufferFree(buffer);
            }
        }
        while (status == MoreData);

        if (Current is { } current && accounts.TrueForAll(account => account.Sid != current.Sid))
        {
            accounts.Add(current);
        }
        return accounts;
    }

    private static string? ResolveSid(string name)
    {
        try
        {
            return new NTAccount(Environment.MachineName, name)
                .Translate(typeof(SecurityIdentifier))
                .Value;
        }
        catch (SystemException)
        {
            return null;
        }
    }

    private static string AccountName(string qualifiedName)
    {
        var separator = qualifiedName.LastIndexOf('\\');
        return separator < 0 ? qualifiedName : qualifiedName[(separator + 1)..];
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct UserInfo20
    {
        [MarshalAs(UnmanagedType.LPWStr)]
        public string Name;

        [MarshalAs(UnmanagedType.LPWStr)]
        public string FullName;

        [MarshalAs(UnmanagedType.LPWStr)]
        public string Comment;

        public int Flags;
        public int UserId;
    }

    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int NetUserEnum(
        string? serverName,
        int level,
        int filter,
        out IntPtr buffer,
        int preferredMaximumLength,
        out int entriesRead,
        out int totalEntries,
        ref int resumeHandle);

    [DllImport("netapi32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int NetApiBufferFree(IntPtr buffer);
}
