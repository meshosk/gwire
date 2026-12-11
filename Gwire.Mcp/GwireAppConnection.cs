using ModelContextProtocol;
using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text.Json;

namespace Gwire.Mcp;

/// <summary>
/// The WebSocket connection of the Gwire app. Only one app is connected at a time; a new connection (for example after
/// a page reload) replaces the old one. Tool calls are sent as <c>{ id, tool, args }</c> and answered by the app with
/// <c>{ id, ok, result }</c> or <c>{ id, ok, error }</c>.
/// </summary>
public class GwireAppConnection(IConfiguration configuration, IHostApplicationLifetime lifetime, ILogger<GwireAppConnection> logger)
{
    public const int DefaultPort = 5190;

    /// <summary>Origins of the app: GitHub Pages, the local dev server (http and https profiles), and the desktop app.</summary>
    private static readonly string[] DefaultAllowedOrigins =
        [   
            "https://meshosk.github.io", // as web app from github
            "http://localhost:5188",  // as web app from local dev server (http profile)
            "https://localhost:7097", // as web app from local dev server (https profile)
            "gwire://app" // as electron app
            ];

    /// <summary>Long enough for the user to answer a confirmation the app shows (new_scheme).</summary>
    private static readonly TimeSpan ResponseTimeout = TimeSpan.FromMinutes(3);

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly ConcurrentDictionary<string, TaskCompletionSource<JsonElement>> pending = new();

    private readonly SemaphoreSlim sendLock = new(1, 1);

    private readonly Lock socketLock = new();

    private WebSocket? socket;

    /// <summary>Accepts the app's WebSocket request and reads the app's answers until the connection closes.</summary>
    public async Task AcceptAsync(HttpContext context)
    {
        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        var origin = context.Request.Headers.Origin.ToString();
        var allowedOrigins = configuration.GetSection("AllowedOrigins").Get<string[]>() ?? DefaultAllowedOrigins;
        if (!allowedOrigins.Contains(origin, StringComparer.OrdinalIgnoreCase))
        {
            logger.LogWarning("Rejected a connection from origin '{Origin}'. Add it with --AllowedOrigins:0=<origin>.", origin);
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        using var webSocket = await context.WebSockets.AcceptWebSocketAsync();
        WebSocket? previous;
        lock (socketLock)
        {
            previous = socket;
            socket = webSocket;
        }
        if (previous is not null)
        {
            previous.Abort();
            FailPending("The Gwire app reconnected; the previous request was lost.");
        }
        logger.LogInformation("Gwire app connected from {Origin}.", origin);

        // The connection stays open until the app disconnects, so it must also end when the server stops; otherwise
        // the server waits for it and does not exit.
        using var closing = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, lifetime.ApplicationStopping);
        try
        {
            await ReceiveAsync(webSocket, closing.Token);
        }
        catch (Exception exception) when (exception is WebSocketException or OperationCanceledException)
        {
            logger.LogInformation("Gwire app connection closed: {Message}", exception.Message);
        }
        finally
        {
            var wasCurrent = false;
            lock (socketLock)
            {
                if (ReferenceEquals(socket, webSocket))
                {
                    socket = null;
                    wasCurrent = true;
                }
            }
            if (wasCurrent)
            {
                FailPending("The Gwire app disconnected.");
                logger.LogInformation("Gwire app disconnected.");
            }
        }
    }

    /// <summary>
    /// Sends a tool call to the app and returns its result: a JSON string result as plain text, anything else as JSON.
    /// </summary>
    /// <exception cref="McpException">The app is not connected, did not answer, or reported an error.</exception>
    public async Task<string> CallAsync(string tool, object args, CancellationToken cancellationToken)
    {
        WebSocket? webSocket;
        lock (socketLock)
        {
            webSocket = socket;
        }
        if (webSocket is null)
        {
            throw new McpException("The Gwire app is not connected. Open Gwire and turn on the AI bridge button (robot icon) in its header.");
        }

        var id = Guid.NewGuid().ToString("N");
        var completion = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        pending[id] = completion;
        try
        {
            var request = JsonSerializer.SerializeToUtf8Bytes(new { id, tool, args }, JsonOptions);
            await sendLock.WaitAsync(cancellationToken);
            try
            {
                await webSocket.SendAsync(new ArraySegment<byte>(request), WebSocketMessageType.Text, true, cancellationToken);
            }
            finally
            {
                sendLock.Release();
            }

            var response = await completion.Task.WaitAsync(ResponseTimeout, cancellationToken);
            if (!response.GetProperty("ok").GetBoolean())
            {
                throw new McpException(response.TryGetProperty("error", out var error) ? error.GetString() ?? "Unknown error." : "Unknown error.");
            }

            return !response.TryGetProperty("result", out var result)
                ? "null"
                : result.ValueKind == JsonValueKind.String ? result.GetString()! : result.GetRawText();
        }
        catch (TimeoutException)
        {
            throw new McpException("The Gwire app did not answer in time.");
        }
        catch (WebSocketException exception)
        {
            throw new McpException($"The connection to the Gwire app failed: {exception.Message}");
        }
        finally
        {
            pending.TryRemove(id, out _);
        }
    }

    private async Task ReceiveAsync(WebSocket webSocket, CancellationToken cancellationToken)
    {
        var buffer = new byte[16 * 1024];
        while (webSocket.State == WebSocketState.Open)
        {
            using var message = new MemoryStream();
            WebSocketReceiveResult result;
            do
            {
                result = await webSocket.ReceiveAsync(new ArraySegment<byte>(buffer), cancellationToken);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    await webSocket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, cancellationToken);
                    return;
                }
                message.Write(buffer, 0, result.Count);
            }
            while (!result.EndOfMessage);

            try
            {
                using var response = JsonDocument.Parse(message.ToArray());
                if (response.RootElement.TryGetProperty("id", out var id) && id.GetString() is { } key
                    && pending.TryRemove(key, out var completion))
                {
                    completion.TrySetResult(response.RootElement.Clone());
                }
            }
            catch (JsonException exception)
            {
                logger.LogWarning(exception, "The Gwire app sent invalid JSON.");
            }
        }
    }

    private void FailPending(string message)
    {
        foreach (var key in pending.Keys)
        {
            if (pending.TryRemove(key, out var completion))
            {
                completion.TrySetException(new McpException(message));
            }
        }
    }
}
