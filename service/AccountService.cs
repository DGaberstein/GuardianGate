using System.DirectoryServices.AccountManagement;
using System.Security.Principal;

namespace GuardianGate.Service;

public record WinAccount(string Name, string Sid, bool IsAdministrator);

// Lists the PC's local accounts so the parent can pick one in the app, and checks account type.
public class AccountService
{
    public List<WinAccount> ListAccounts()
    {
        if (Preview.On) return Preview.Accounts;
        using var ctx = new PrincipalContext(ContextType.Machine);
        using var admins = GroupPrincipal.FindByIdentity(ctx, IdentityType.Sid, "S-1-5-32-544");
        var adminSids = admins?.GetMembers().Select(m => m.Sid.Value).ToHashSet() ?? new HashSet<string>();

        var result = new List<WinAccount>();
        using var searcher = new PrincipalSearcher(new UserPrincipal(ctx));
        foreach (var p in searcher.FindAll().OfType<UserPrincipal>())
        {
            if (p.Enabled != true) continue;
            result.Add(new WinAccount(p.SamAccountName, p.Sid.Value, adminSids.Contains(p.Sid.Value)));
        }
        return result;
    }

    // Creates a standard (non-admin) local account. Runs only after the parent approves in the app.
    public WinAccount CreateStandardAccount(string name, string password)
    {
        using var ctx = new PrincipalContext(ContextType.Machine);
        using var user = new UserPrincipal(ctx, name, password, true) { PasswordNeverExpires = true };
        user.Save();
        using var users = GroupPrincipal.FindByIdentity(ctx, IdentityType.Sid, "S-1-5-32-545");
        users!.Members.Add(user);
        users.Save();
        return new WinAccount(user.SamAccountName, user.Sid.Value, false);
    }

    // Moves an account from Administrators to Standard. Runs only after the parent ticks the box.
    public void DemoteToStandard(string sid)
    {
        Preview.Guard(Txt.S("making an account standard", "Konto zum Standard-Konto machen"));
        using var ctx = new PrincipalContext(ContextType.Machine);
        using var admins = GroupPrincipal.FindByIdentity(ctx, IdentityType.Sid, "S-1-5-32-544");
        using var user = UserPrincipal.FindByIdentity(ctx, IdentityType.Sid, sid);
        if (admins == null || user == null) return;
        admins.Members.Remove(user);
        admins.Save();
    }
}
