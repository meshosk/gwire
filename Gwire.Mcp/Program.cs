using Gwire.Mcp;
using Gwire.Mcp.Tools;
using ModelContextProtocol.Protocol;
using System.Text.Json;

// The Gwire MCP server. While it runs, an AI client (Claude Code, ...) connects over HTTP at
// http://127.0.0.1:<port>/mcp; the Gwire app connects over the WebSocket /gwire (the AI bridge button)
// and executes the tools.
var builder = WebApplication.CreateBuilder(args);

var port = builder.Configuration.GetValue("Port", GwireAppConnection.DefaultPort);
builder.WebHost.UseUrls($"http://127.0.0.1:{port}");

// Open MCP client streams must not keep the server running for the default 30 seconds after Ctrl+C.
builder.Services.Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromSeconds(2));
builder.Services.AddSingleton<GwireAppConnection>();
builder.Services.AddMcpServer()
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

var app = builder.Build();
app.UseWebSockets();
app.MapMcp("/mcp");
app.Map("/gwire", (HttpContext context, GwireAppConnection connection) => connection.AcceptAsync(context));
await app.RunAsync();
