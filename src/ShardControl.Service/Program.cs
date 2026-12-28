using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using ShardControl.Checks;
using ShardControl.Checks.Sample;
using ShardControl.Checks.Windows;
using ShardControl.Service;
using ShardControl.Service.Api;
using ShardControl.Service.Background;
using ShardControl.Service.Cloud;
using ShardControl.Service.Cloud.Development;
using ShardControl.Service.Core;
using ShardControl.Service.Security;
using ShardControl.Service.Storage;

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    // da servizio Windows la cartella corrente è System32: si usa quella dell'eseguibile
    ContentRootPath = AppContext.BaseDirectory,
});

builder.Host.UseWindowsService(o => o.ServiceName = "ShardControl");

var options = builder.Configuration.GetSection(ShardControlOptions.Section).Get<ShardControlOptions>() ?? new ShardControlOptions();
builder.Services.Configure<ShardControlOptions>(builder.Configuration.GetSection(ShardControlOptions.Section));

// solo loopback: le API non sono mai raggiungibili da altri PC della rete
builder.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Loopback, options.Port));

var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
json.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
builder.Services.AddSingleton(json);
builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
});

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<DataPaths>();
builder.Services.AddSingleton<HistoryStore>();
builder.Services.AddSingleton<DeviceStateStore>();
builder.Services.AddSingleton<LocalApiToken>();
builder.Services.AddSingleton<LocalTokenFilter>();
builder.Services.AddSingleton<CheckupService>();
builder.Services.AddSingleton<DeviceService>();
builder.Services.AddSingleton<CustomerAreaService>();
builder.Services.AddSingleton<InsightsStore>();
builder.Services.AddSingleton<InsightsService>();
builder.Services.AddSingleton<EmergencyService>();
var gestioProHttp = builder.Services.AddHttpClient<GestioProClient>(c => c.Timeout = TimeSpan.FromSeconds(20));
var portalHttp = builder.Services.AddHttpClient<CustomerPortalClient>(c => c.Timeout = TimeSpan.FromSeconds(20));

// GestioPro finto per provare il giro completo (codici di prova, area cliente): SOLO in Development
var useFakeGestioPro = options.FakeGestioPro && builder.Environment.IsDevelopment();
if (useFakeGestioPro)
{
    builder.Services.AddSingleton<FakeGestioPro>();
    builder.Services.PostConfigure<ShardControlOptions>(o => o.GestioProBaseUrl = FakeGestioPro.BaseUrl);
    gestioProHttp.ConfigurePrimaryHttpMessageHandler(sp => sp.GetRequiredService<FakeGestioPro>().CreateHandler());
    portalHttp.ConfigurePrimaryHttpMessageHandler(sp => sp.GetRequiredService<FakeGestioPro>().CreateHandler());
}

var useSample = options.UseSampleData || !OperatingSystem.IsWindows();
if (useSample)
{
    builder.Services.AddSingleton<SampleMachine>();
    builder.Services.AddSingleton<ICheckSource, SampleCheckSource>();
    builder.Services.AddSingleton<IScanService, SampleScanService>();
    builder.Services.AddSingleton<IFixService, SampleFixService>();
    builder.Services.AddSingleton<IInsightSource, SampleInsightSource>();
    builder.Services.AddSingleton<INetworkIsolation, SampleNetworkIsolation>();
}
else if (OperatingSystem.IsWindows())
{
    builder.Services.AddSingleton<WindowsProbe>();
    builder.Services.AddSingleton<ICheckSource, WindowsCheckSource>();
    builder.Services.AddSingleton<IScanService, DefenderScanService>();
    builder.Services.AddSingleton<IFixService, WindowsFixService>();
    builder.Services.AddSingleton<IInsightSource, WindowsInsightSource>();
    builder.Services.AddSingleton<INetworkIsolation, WindowsNetworkIsolation>();
}

builder.Services.AddSingleton<ISecretProtector>(_ =>
    OperatingSystem.IsWindows() ? new DpapiSecretProtector() : new DevelopmentSecretProtector());

builder.Services.AddHostedService<CheckupScheduler>();
builder.Services.AddHostedService<HeartbeatScheduler>();
builder.Services.AddHostedService<InsightsCollector>();

if (builder.Environment.IsDevelopment())
{
    builder.Services.AddCors(c => c.AddDefaultPolicy(p => p
        .WithOrigins(options.DevCorsOrigins).AllowAnyHeader().AllowAnyMethod()));
}

var app = builder.Build();

// il token locale si scrive nel file ui-token solo quando il server ascolta: se la porta è occupata
// (un altro Shard Control acceso) il file resta quello del servizio già in esecuzione
var token = app.Services.GetRequiredService<LocalApiToken>();
var dataRoot = app.Services.GetRequiredService<DataPaths>().Root;
app.Lifetime.ApplicationStarted.Register(() =>
{
    token.Publish();
    // solo a server avviato: se la porta è occupata questa riga non compare
    app.Logger.LogInformation("Shard Control {Version} su http://127.0.0.1:{Port} · dati in {Data} · {Mode}",
        DeviceService.AppVersion, options.Port, dataRoot, useSample ? "dati di prova" : "controlli reali di Windows");
});

if (useFakeGestioPro)
    app.Logger.LogWarning("GestioPro FINTO attivo (solo sviluppo) · codici: {Codes} · area cliente: {Users} con password \"{Password}\"",
        string.Join(", ", FakeGestioPro.Codes.Keys), string.Join(", ", app.Services.GetRequiredService<FakeGestioPro>().Usernames), FakeGestioPro.Password);
else if (options.FakeGestioPro)
    app.Logger.LogWarning("FakeGestioPro ignorato: il GestioPro finto funziona solo nell'ambiente Development");

if (app.Environment.IsDevelopment()) app.UseCors();

// interfaccia compilata (wwwroot), servita dallo stesso indirizzo
app.UseDefaultFiles();
// index.html va sempre richiesto: dopo un aggiornamento deve puntare ai file nuovi (gli altri hanno l'hash nel nome)
var staticFiles = new StaticFileOptions
{
    OnPrepareResponse = c =>
    {
        if (c.File.Name == "index.html") c.Context.Response.Headers.CacheControl = "no-cache";
    },
};
app.UseStaticFiles(staticFiles);

app.MapShardControlApi();
app.MapCustomerAreaApi();
app.MapInsightsApi();
app.MapFallbackToFile("index.html", staticFiles);

try
{
    app.Run();
}
catch (IOException ex) when (ex.InnerException is Microsoft.AspNetCore.Connections.AddressInUseException)
{
    app.Logger.LogError("Shard Control è già in esecuzione: la porta {Port} è occupata. Il token locale non è stato toccato.", options.Port);
    Environment.ExitCode = 1;
}

/// <summary>Esposto per i test di integrazione.</summary>
public partial class Program;
