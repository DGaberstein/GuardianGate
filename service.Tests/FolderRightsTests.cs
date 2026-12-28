using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.RegularExpressions;
using GuardianGate.Service;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GuardianGate.Service.Tests;

// The data folder must belong to SYSTEM or the Administrators group. These tests check rights as objects in memory:
// on disk they only read the owner of a folder they made or rename it, because changing an owner or narrowing the
// rights of a folder can lock it for good where the tests run.
public class FolderRightsTests : IDisposable
{
    private static readonly SecurityIdentifier SystemSid = new(WellKnownSidType.LocalSystemSid, null);
    private static readonly SecurityIdentifier Admins = new(WellKnownSidType.BuiltinAdministratorsSid, null);
    private static readonly SecurityIdentifier SomeUser = new("S-1-5-21-1111111111-2222222222-3333333333-1001");
    private const InheritanceFlags Both = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;

    private readonly string _root = Directory.CreateTempSubdirectory("gg-rights-").FullName;
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    [Theory]
    [InlineData("S-1-5-18", true)]      // SYSTEM
    [InlineData("S-1-5-32-544", true)]  // Administrators
    [InlineData("S-1-5-32-545", false)] // Users
    [InlineData("S-1-1-0", false)]      // Everyone
    [InlineData("S-1-5-21-1111111111-2222222222-3333333333-1001", false)] // one account
    public void OnlySystemAndAdministratorsAreTrusted(string sid, bool trusted) =>
        Assert.Equal(trusted, FolderRights.Trusted(new SecurityIdentifier(sid)));

    [Fact]
    public void TheWantedRightsAreAdministratorsAsOwnerAndTwoRules()
    {
        var sddl = FolderRights.Wanted().GetSecurityDescriptorSddlForm(AccessControlSections.Owner | AccessControlSections.Access);
        Assert.StartsWith("O:BA", sddl);
        Assert.Contains("D:P", sddl); // protected: nothing inherited from ProgramData, where every user may make folders
        Assert.Equal(2, Regex.Matches(sddl, @"\(").Count);
        Assert.Contains("(A;OICI;FA;;;SY)", sddl);
        Assert.Contains("(A;OICI;FA;;;BA)", sddl);
    }

    // What ProtectedFolder.Ensure wrote on every install before the owner was checked.
    private static DirectorySecurity AsBefore(SecurityIdentifier owner)
    {
        var s = new DirectorySecurity();
        s.SetOwner(owner);
        s.SetAccessRuleProtection(true, false);
        foreach (var sid in new[] { SystemSid, Admins })
            s.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl, Both, PropagationFlags.None, AccessControlType.Allow));
        return s;
    }

    [Fact]
    public void TheWantedRightsAndThoseOfInstalledFoldersAreAsWanted()
    {
        Assert.True(FolderRights.IsAsWanted(FolderRights.Wanted()));
        Assert.True(FolderRights.IsAsWanted(AsBefore(Admins)));
        Assert.True(FolderRights.IsAsWanted(AsBefore(SystemSid)));
    }

    [Fact]
    public void AnotherOwnerAnExtraRuleOrInheritedRightsAreNotAsWanted()
    {
        Assert.False(FolderRights.IsAsWanted(AsBefore(SomeUser)));

        var extra = AsBefore(Admins);
        extra.AddAccessRule(new FileSystemAccessRule(SomeUser, FileSystemRights.ReadAndExecute, Both, PropagationFlags.None, AccessControlType.Allow));
        Assert.False(FolderRights.IsAsWanted(extra));

        var open = AsBefore(Admins);
        open.SetAccessRuleProtection(false, false);
        Assert.False(FolderRights.IsAsWanted(open));

        var oneRule = new DirectorySecurity();
        oneRule.SetOwner(Admins);
        oneRule.SetAccessRuleProtection(true, false);
        oneRule.AddAccessRule(new FileSystemAccessRule(SystemSid, FileSystemRights.FullControl, Both, PropagationFlags.None, AccessControlType.Allow));
        Assert.False(FolderRights.IsAsWanted(oneRule));
    }

    [Fact]
    public void AFolderThisAccountMadeIsNotOursAndAMissingOneIsMissing()
    {
        var made = Directory.CreateDirectory(Path.Combine(_root, "GuardianGate")).FullName;
        Assert.Equal(FolderVerdict.NotOurs, FolderRights.Judge(made));
        Assert.Equal(FolderVerdict.Missing, FolderRights.Judge(Path.Combine(_root, "none")));
    }

    [Fact]
    public void SetAsideKeepsEveryFileAndFreesThePath()
    {
        var dir = Path.Combine(_root, "GuardianGate");
        Directory.CreateDirectory(Path.Combine(dir, "bundle"));
        var settings = new byte[] { 123, 34, 76, 34, 58, 91, 93, 125 };
        var keys = Enumerable.Range(0, 300).Select(i => (byte)i).ToArray();
        File.WriteAllBytes(Path.Combine(dir, "settings.json"), settings);
        File.WriteAllBytes(Path.Combine(dir, "bundle", "x.dll"), keys);
        var at = new DateTime(2026, 12, 27, 10, 15, 0);

        var aside = FolderRights.SetAside(dir, at);
        Assert.Equal(dir + ".not-ours-20261227-101500", aside);
        Assert.False(Directory.Exists(dir));
        Assert.Equal(settings, File.ReadAllBytes(Path.Combine(aside, "settings.json")));
        Assert.Equal(keys, File.ReadAllBytes(Path.Combine(aside, "bundle", "x.dll")));

        Directory.CreateDirectory(dir);
        Assert.Equal(dir + ".not-ours-20261227-101500-2", FolderRights.SetAside(dir, at));
        Directory.CreateDirectory(dir);
        Assert.Equal(dir + ".not-ours-20261227-101500-3", FolderRights.SetAside(dir, at));
        Assert.True(Directory.Exists(aside));
    }

    [Theory]
    [InlineData(false, FolderVerdict.Missing, DataStep.None)]
    [InlineData(false, FolderVerdict.Ours, DataStep.None)]
    [InlineData(false, FolderVerdict.NotOurs, DataStep.SetAside)] // first install: nothing in it is GuardianGate's
    [InlineData(true, FolderVerdict.Missing, DataStep.None)]
    [InlineData(true, FolderVerdict.Ours, DataStep.None)]
    [InlineData(true, FolderVerdict.NotOurs, DataStep.TakeBack)]  // the parent's settings are in it: kept
    public void SetupMovesAsideOnlyBeforeTheFirstInstall(bool wasInstalled, FolderVerdict verdict, DataStep step) =>
        Assert.Equal(step, FolderRights.DataFolderStep(wasInstalled, verdict));

    // "Installed" means the service exists. If setup registered the service before moving a foreign folder aside, a
    // failed move would make the next setup take the folder back and keep the files in it.
    [Fact]
    public void SetupJudgesTheDataFolderBeforeItCopiesOrRegistersAnything()
    {
        var source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "service", "SetupActions.cs"));
        var start = source.IndexOf("public static void Install(", StringComparison.Ordinal);
        var body = source[start..source.IndexOf("private static void CheckDataFolder(", start, StringComparison.Ordinal)];
        var check = body.IndexOf("CheckDataFolder(wasInstalled", StringComparison.Ordinal);
        Assert.True(check > 0);
        Assert.Equal(check, body.LastIndexOf("CheckDataFolder(", StringComparison.Ordinal)); // called once
        Assert.True(check < body.IndexOf("File.Copy(Environment.ProcessPath", StringComparison.Ordinal));
        Assert.True(check < body.IndexOf("Scm.CreateOrUpdate(", StringComparison.Ordinal));
        Assert.True(body.IndexOf("Find()", StringComparison.Ordinal) < check); // wasInstalled is read before
    }
}

// The parent is told for a week after the data folder was taken back.
[Collection("data-dir")]
public class FolderNoteAlertTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "gg-note-" + Guid.NewGuid().ToString("N"));
    private readonly Alerts _alerts = new();
    private readonly RulesWorker _worker;

    public FolderNoteAlertTests()
    {
        Environment.SetEnvironmentVariable("GUARDIANGATE_DATA", _dir);
        var store = new SettingsStore();
        store.Save(new FamilySettings(new()));
        var host = new FakePcHost { Now = new DateTime(2026, 11, 9, 16, 0, 0) };
        _worker = new RulesWorker(NullLogger<RulesWorker>.Instance, host, store, new UsageStore(), new ChildSessions(), new ActivityStore(), _alerts);
    }
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private List<Alert> Sent()
    {
        var list = new List<Alert>();
        while (_alerts.Reader.TryRead(out var a)) list.Add(a);
        return list;
    }

    [Fact]
    public void AFreshNoteRaisesTheFolderProblemOnce()
    {
        FolderNote.Write(new FolderNote(DateTime.UtcNow.AddDays(-2), "taken-back", BundleCleared: true));
        _worker.RunTick(5);
        _worker.RunTick(5);
        var sent = Sent().Where(a => a.Kind == AlertKinds.Problem).ToList();
        Assert.Single(sent);
        Assert.Equal("folder", sent[0].Detail);
        Assert.Equal("", sent[0].ChildSid);
    }

    [Fact]
    public void ANoteOlderThanAWeekRaisesNothing()
    {
        FolderNote.Write(new FolderNote(DateTime.UtcNow.AddDays(-8), "taken-back", BundleCleared: true));
        _worker.RunTick(5);
        Assert.DoesNotContain(Sent(), a => a.Kind == AlertKinds.Problem);
    }

    [Fact]
    public void NoNoteRaisesNothing()
    {
        _worker.RunTick(5);
        Assert.DoesNotContain(Sent(), a => a.Kind == AlertKinds.Problem);
    }

    private static void PairTwice()
    {
        PhoneKeys.Change(f => f with { Bound = new() { ["planted-phone"] = "a2V5" } });
        PhoneKeys.Change(f => f with { Bound = new(f.Bound) { ["second-phone"] = "a2V5Mg" } }); // so there is a .bak too
    }

    private static string[] KeptFiles() =>
        Directory.Exists(Updater.BackupDir) ? Directory.GetFiles(Updater.BackupDir, "phonekeys-taken-back-*.json") : Array.Empty<string>();

    // Whoever owned the folder could have put a phone of their own in phonekeys.json: a take-back ends every pairing.
    [Fact]
    public void ATakeBackUnpairsEveryPhoneAndKeepsTheOldFileInTheBackupFolder()
    {
        PairTwice();
        var note = FolderNote.TakenBack(bundleCleared: false);
        Assert.True(note.PhonesUnpaired);
        Assert.True(FolderNote.Read()!.PhonesUnpaired);
        Assert.Empty(PhoneKeys.Load().Bound); // neither the file nor its .bak is read any more
        var kept = KeptFiles();
        Assert.Equal(2, kept.Length);
        Assert.Contains(kept, f => File.ReadAllText(f).Contains("planted-phone"));
        Assert.Empty(Updater.BackupsToDelete(Directory.GetDirectories(Updater.BackupDir).Select(d => Path.GetFileName(d)!), 0)); // files, not a settings copy
    }

    [Fact]
    public void ThePairingsAreEndedLaterWhenTheyCouldNotBeAtOnce()
    {
        PairTwice();
        FolderNote.Write(new FolderNote(DateTime.UtcNow, "taken-back", BundleCleared: true)); // as if the unpairing failed
        _worker.RunTick(5);
        Assert.Empty(PhoneKeys.Load().Bound);
        Assert.True(FolderNote.Read()!.PhonesUnpaired);
    }

    [Fact]
    public void ASetAsideFolderUnpairsNothing()
    {
        PairTwice();
        FolderNote.Write(new FolderNote(DateTime.UtcNow, "set-aside", BundleCleared: true));
        FolderNote.UnpairIfStillDue();
        Assert.Equal(2, PhoneKeys.Load().Bound.Count);
        Assert.Empty(KeptFiles());
    }

    // The settings window warns (pc-info "phonesUnpaired") for a week, until a phone is paired again.
    [Fact]
    public void TheSettingsWindowWarnsUntilAPhoneIsPairedAgain()
    {
        bool Warns() => PcBridge.Info()["phonesUnpaired"]!.GetValue<bool>();
        Assert.False(Warns());
        PairTwice();
        FolderNote.TakenBack(bundleCleared: true);
        Assert.True(Warns());
        PhoneKeys.Change(f => f with { Bound = new() { ["parents-phone"] = "a2V5Mw" } });
        Assert.False(Warns());
        PhoneKeys.Change(f => f with { Bound = new() });
        FolderNote.Write(FolderNote.Read()! with { AtUtc = DateTime.UtcNow.AddDays(-8) });
        Assert.False(Warns());
    }

    // The older settings window (used when WebView2 cannot start) gives the same warning, word for word, and both
    // ask the parent to check the PIN: the phones that could have carried that advice were just unpaired.
    [Fact]
    public void TheOlderWindowWarnsWithTheSameWords()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..");
        var live = File.ReadAllText(Path.Combine(root, "app", "src", "liveText.js"));
        var form = File.ReadAllText(Path.Combine(root, "service", "SettingsUi.cs"));
        // English first, German second, as liveText.js lists its languages.
        var web = System.Text.RegularExpressions.Regex.Matches(live, "pc_phones_unpaired: \"([^\"]+)\"").Select(m => m.Groups[1].Value).ToList();
        Assert.Equal(2, web.Count);
        Assert.Contains("parent PIN", web[0]);
        Assert.Contains("Eltern-PIN", web[1]);
        foreach (var text in web) Assert.Contains($"\"{text}\"", form);
        Assert.Contains(SettingsForm.PhonesUnpairedText, web);
    }

    [Fact]
    public void ANoteFromBeforeThePairingsWereEndedStillReads()
    {
        File.WriteAllText(FolderNote.FilePath, "{\"AtUtc\":\"2026-12-20T10:00:00Z\",\"How\":\"taken-back\",\"BundleCleared\":true}");
        Assert.False(FolderNote.Read()!.PhonesUnpaired);
    }
}
