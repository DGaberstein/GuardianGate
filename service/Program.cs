using GuardianGate.Service;

if (args.Length > 0 && Cli.Commands.Contains(args[0]))
    return Cli.Run(args);

// The small window in the child's session. The service starts it; it runs as the child, not as SYSTEM.
if (args.Contains(RulesWorker.ChildWindowArgument))
    return ChildWindow.Run();

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(o => o.ServiceName = "GuardianGate");
builder.Services.AddSingleton<AccountService>();
builder.Services.AddSingleton<SettingsStore>();
builder.Services.AddSingleton<UsageStore>();
builder.Services.AddSingleton<ChildSessions>();
builder.Services.AddSingleton<IPasswordCheck, WindowsPasswordCheck>();
builder.Services.AddSingleton(sp =>
{
    var log = sp.GetRequiredService<ILogger<ChildRequests>>();
    var usage = sp.GetRequiredService<UsageStore>();
    return new ChildRequests(sp.GetRequiredService<SettingsStore>(), usage.Get, sp.GetRequiredService<AccountService>().ListAccounts,
        sp.GetRequiredService<IPasswordCheck>(), sp.GetRequiredService<ChildSessions>(), audit: m => log.LogInformation("{Message}", m));
});
builder.Services.AddHostedService<RulesWorker>();
builder.Services.AddHostedService<RelayClient>();
builder.Services.AddHostedService<ChildBridge>();
builder.Build().Run();
return 0;
