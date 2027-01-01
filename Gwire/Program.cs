using Gwire;
using Gwire.Services;
using Gwire.Services.AiBridge;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

builder.Services.AddScoped(sp => new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) });
builder.Services.AddScoped<LocalLibraryService>();
builder.Services.AddScoped<GwirePartsService>();
builder.Services.AddScoped<RepositoryUpdateWatcher>();
builder.Services.AddScoped<MessageService>();
builder.Services.AddScoped<DialogService>();
builder.Services.AddScoped<ConfirmationService>();
builder.Services.AddScoped<UndoRedoService>();
builder.Services.AddScoped<EditorStateService>();
builder.Services.AddScoped<SchemePdfExporter>();
builder.Services.AddScoped<AiBridgeService>();

var host = builder.Build();
var updateWatcher = host.Services.GetRequiredService<RepositoryUpdateWatcher>();
await Task.WhenAll(host.RunAsync(), updateWatcher.RunAsync());
