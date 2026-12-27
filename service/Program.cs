using System.Runtime.InteropServices;
using GuardianGate.Service;
using Microsoft.Extensions.Hosting.WindowsServices;

// One program, several roles:
//   gg <command>        the command line for admins (gg.cmd passes the arguments on)
//   --child-window      the small window in a child's session (started by the service)
//   --settings          GuardianGate settings (Start menu)
//   --uninstall         uninstall (Apps & features)
//   --cleanup           remove anything a broken uninstall left behind
//   no arguments        setup, or settings when already installed; as a Windows service: the service itself
//   --run               the service in a console window, for testing

// Every part writes a problem report when it crashes; the screens a parent uses also show it, with Copy and a
// link to GitHub issues. The child's window and the service only write it (the parent finds it under Protection).
CrashLog.Install(
    args.Length > 0 && Cli.Commands.Contains(args[0]) ? "command line"
    : args.Contains(RulesWorker.ChildWindowArgument) ? "child window"
    : args.Contains(SetupActions.TrayArgument) ? "tray"
    : args.Contains("--preview") || args.Contains("--preview-shots") || args.Contains("--preview-perf") ? "preview"
    : args.Contains("--self-update") ? "update"
    : args.Contains("--uninstall") ? "uninstall"
    : args.Contains("--cleanup") ? "cleanup"
    : args.Contains("--settings") ? "settings"
    : !args.Contains("--run") && !WindowsServiceHelpers.IsWindowsService() ? "setup"
    : "service",
    showDialog: !args.Contains(RulesWorker.ChildWindowArgument) && !args.Contains(SetupActions.TrayArgument));
// Reports leave out every account name and child name on this PC, not only the current user's.
CrashLog.NameSource = CrashLog.LocalNames;

if (args.Length > 0 && Cli.Commands.Contains(args[0]))
{
    // The program has no console of its own (so the screens open without a black window);
    // borrow the console of the command prompt that started gg.
    AttachConsole(-1);
    return Cli.Run(args);
}
if (args.Contains(RulesWorker.ChildWindowArgument)) return ChildWindow.Run();
if (args.Contains(SetupActions.TrayArgument)) return ParentTray.Run(); // the icon next to the clock, started at sign-in
if (args.Contains("--preview")) return Preview.Run();
if (args.Length == 3 && args[0] == "--make-icons") { Logo.WriteFiles(args[1], args[2]); return 0; } // for building: writes the icon files
if (args.Length > 0 && args[0] == "--preview-shots")
{
    // pictures of every screen, or only of the named pictures and groups; nothing appears on the desktop
    AttachConsole(-1);
    if (args.Length == 2) return Preview.Shots(args[1]);
    if (args.Length == 4 && args[2] == "--only") return Preview.Shots(args[1], args[3]);
    Console.WriteLine("usage: --preview-shots <folder> [--only picture,group,...]");
    return 2;
}
if (args.Length > 0 && args[0] == "--preview-perf")
{
    // measures window start, page changes, idle cost and sizes with sample data; nothing appears on the desktop
    AttachConsole(-1);
    if (args.Length == 2) return PreviewPerf.Run(args[1], PreviewPerf.DefaultRuns);
    if (args.Length == 4 && args[2] == "--runs" && int.TryParse(args[3], out var runs) && runs > 0) return PreviewPerf.Run(args[1], runs);
    Console.WriteLine("usage: --preview-perf <out.json> [--runs N]");
    return 2;
}
if (args.Contains("--self-update")) return SetupActions.IsAdmin ? Updater.SelfUpdate() : 1; // started by the service for an update
if (args.Contains("--uninstall")) return ParentApp.Uninstall(args);
if (args.Contains("--cleanup")) return ParentApp.Cleanup(args);
if (args.Contains("--settings")) return ParentApp.Settings(args);
if (!args.Contains("--run") && !WindowsServiceHelpers.IsWindowsService()) return ParentApp.Setup(args);

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(o => o.ServiceName = "GuardianGate");
builder.Services.AddSingleton<AccountService>();
builder.Services.AddSingleton(_ => new SettingsStore(keepGoodCopy: true)); // only the service keeps settings.good.json
builder.Services.AddSingleton<UsageStore>();
builder.Services.AddSingleton<ActivityStore>();
builder.Services.AddSingleton<Alerts>();
builder.Services.AddSingleton<LiveNow>(); // one for the rules, which fill it, and for the two links to the phones, which read it
builder.Services.AddSingleton<ChildSessions>();
builder.Services.AddSingleton<IPcHost, WindowsPcHost>();
builder.Services.AddSingleton<IPasswordCheck, WindowsPasswordCheck>();
builder.Services.AddSingleton(sp =>
{
    var log = sp.GetRequiredService<ILogger<ChildRequests>>();
    var usage = sp.GetRequiredService<UsageStore>();
    var activity = sp.GetRequiredService<ActivityStore>();
    var alerts = sp.GetRequiredService<Alerts>();
    return new ChildRequests(sp.GetRequiredService<SettingsStore>(), usage.Get, sp.GetRequiredService<AccountService>().ListAccounts,
        sp.GetRequiredService<IPasswordCheck>(), sp.GetRequiredService<ChildSessions>(), audit: m => log.LogInformation("{Message}", m),
        record: (sid, kind, count) => activity.AddEvent(sid, DateOnly.FromDateTime(DateTime.Now), kind, count),
        alert: (sid, kind, detail) => alerts.Raise(kind, sid, detail, oncePerDay: false));
});
builder.Services.AddHostedService<RulesWorker>();
builder.Services.AddHostedService<RelayClient>();
builder.Services.AddHostedService<ChildBridge>();
builder.Services.AddHostedService<LocalLink>();
builder.Services.AddHostedService<Updater>();
builder.Build().Run();
return 0;

[DllImport("kernel32.dll")]
static extern bool AttachConsole(int processId);
