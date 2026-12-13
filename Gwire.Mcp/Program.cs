using Gwire.Mcp;
using Gwire.Mcp.Tools;
using ModelContextProtocol.Protocol;
using System.Text.Json;

// The Gwire MCP server. While it runs, an AI client (Claude Code, ...) connects over HTTP at
// http://127.0.0.1:<port>/mcp; the Gwire app connects over the WebSocket /gwire (the AI bridge button)
// and executes the tools.
var builder = WebApplication.CreateBuilder(args);

// appsettings.json is copied next to the server, so it is read whatever the working directory is.
builder.Configuration.AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.json"), optional: true);
var catalogPath = CatalogTools.FindCatalog(builder.Configuration);

var port = builder.Configuration.GetValue("Port", GwireAppConnection.DefaultPort);
builder.WebHost.UseUrls($"http://127.0.0.1:{port}");

// Open MCP client streams must not keep the server running for the default 30 seconds after Ctrl+C.
builder.Services.Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromSeconds(2));
builder.Services.AddSingleton<GwireAppConnection>();
var mcpServer = builder.Services.AddMcpServer()
    .WithHttpTransport()
    // Logs every tool call as "[app:model][command] parameters". The MCP client sends only its app name and version
    // (ClientInfo), never the AI model, so the model is "unknown".
    .WithRequestFilters(filters => filters.AddCallToolFilter(next => async (context, cancellationToken) =>
    {
        var logger = context.Services!.GetRequiredService<ILoggerFactory>().CreateLogger("Gwire.Mcp.Tools");
        var call = $"[{context.Server.ClientInfo?.Name ?? "unknown"}:unknown][{context.Params?.Name}]";
        logger.LogInformation("{Call} {Parameters}", call, JsonSerializer.Serialize(context.Params?.Arguments ?? new Dictionary<string, JsonElement>()));
        try
        {
            var result = await next(context, cancellationToken);
            if (result.IsError == true)
            {
                logger.LogWarning("{Call} failed: {Error}", call, string.Join(" ", result.Content.OfType<TextContentBlock>().Select(block => block.Text)));
            }
            return result;
        }
        catch (Exception exception)
        {
            logger.LogWarning("{Call} failed: {Error}", call, exception.Message);
            throw;
        }
    }))
    .WithTools<CommonTools>()
    .WithTools<PartTools>()
    .WithTools<SchemeTools>();
if (catalogPath is not null)
{
    // The catalog tools exist only with a local catalog repository.
    mcpServer.WithTools<CatalogTools>();
}

var app = builder.Build();
if (catalogPath is not null)
{
    app.Logger.LogInformation("Catalog tools are on for {CatalogPath}.", catalogPath);
}
else
{
    app.Logger.LogInformation("Catalog tools are off: CatalogPath in appsettings.json is not a directory with index.json.");
}
app.UseWebSockets();
app.MapMcp("/mcp");
app.Map("/gwire", (HttpContext context, GwireAppConnection connection) => connection.AcceptAsync(context));
await app.RunAsync();
