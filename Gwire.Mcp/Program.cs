using Gwire.Mcp;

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
    .WithTools<GwireTools>();

var app = builder.Build();
app.UseWebSockets();
app.MapMcp("/mcp");
app.Map("/gwire", (HttpContext context, GwireAppConnection connection) => connection.AcceptAsync(context));
await app.RunAsync();
