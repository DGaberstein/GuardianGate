using GuardianGate.Service;

if (args.Length > 0 && Cli.Commands.Contains(args[0]))
    return Cli.Run(args);

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(o => o.ServiceName = "GuardianGate");
builder.Services.AddSingleton<AccountService>();
builder.Services.AddSingleton<SettingsStore>();
builder.Services.AddHostedService<RulesWorker>();
builder.Services.AddHostedService<RelayClient>();
builder.Build().Run();
return 0;
