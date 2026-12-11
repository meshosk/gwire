using System.Net.WebSockets;
using System.Text.Json;

namespace Gwire.Services;

/// <summary>
/// Connects the app to the local Gwire MCP server (the Gwire.Mcp project), so an AI client can create parts and build
/// and test schemes. While turned on with the button in the header, it tries to connect every second and reconnects
/// after the connection is lost. Each request from the server is executed by <see cref="AiBridgeCommands"/> and answered
/// on the same connection.
/// </summary>
public class AiBridgeService(AiBridgeCommands commands, ILogger<AiBridgeService> logger)
{
    /// <summary>The WebSocket endpoint of the Gwire MCP server on this computer.</summary>
    public static Uri ServerUri { get; } = new("ws://127.0.0.1:5190/gwire");

    public AiBridgeStatus Status { get; private set; }

    /// <summary>Raised when <see cref="Status"/> changes.</summary>
    public event Action? Changed;

    /// <summary>
    /// Raised after each command, so the scheme editor re-renders also for changes that are not recorded in the history
    /// (scheme details).
    /// </summary>
    public event Action? CommandExecuted;

    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(1);

    private CancellationTokenSource? cancellation;

    private Task? connectionLoop;

    /// <summary>Turns the bridge on or off.</summary>
    public Task ToggleAsync()
    {
        if (Status == AiBridgeStatus.Off)
        {
            cancellation = new CancellationTokenSource();
            connectionLoop = RunAsync(cancellation.Token);
            return Task.CompletedTask;
        }

        return StopAsync();
    }

    private async Task StopAsync()
    {
        if (cancellation is null || connectionLoop is null)
        {
            return;
        }

        cancellation.Cancel();
        await connectionLoop;
        cancellation.Dispose();
        cancellation = null;
        connectionLoop = null;
        SetStatus(AiBridgeStatus.Off);
    }

    private async Task RunAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            SetStatus(AiBridgeStatus.Connecting);
            using (var socket = new ClientWebSocket())
            {
                try
                {
                    await socket.ConnectAsync(ServerUri, token);
                    SetStatus(AiBridgeStatus.Connected);
                    await ServeAsync(socket, token);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    break;
                }
                catch (WebSocketException exception)
                {
                    // The server is not running yet or the connection was lost; try again after the delay.
                    logger.LogDebug(exception, "AI bridge connection failed.");
                }
            }

            try
            {
                await Task.Delay(RetryDelay, token);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task ServeAsync(ClientWebSocket socket, CancellationToken token)
    {
        var buffer = new byte[16 * 1024];
        while (socket.State == WebSocketState.Open)
        {
            using var message = new MemoryStream();
            WebSocketReceiveResult result;
            do
            {
                result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), token);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    return;
                }
                message.Write(buffer, 0, result.Count);
            }
            while (!result.EndOfMessage);

            var response = await HandleRequestAsync(message.ToArray());
            await socket.SendAsync(new ArraySegment<byte>(response), WebSocketMessageType.Text, true, token);
        }
    }

    /// <summary>
    /// Executes one request <c>{ id, tool, args }</c> and returns <c>{ id, ok, result }</c> or <c>{ id, ok, error }</c>.
    /// </summary>
    private async Task<byte[]> HandleRequestAsync(byte[] message)
    {
        string? id = null;
        try
        {
            using var request = JsonDocument.Parse(message);
            id = request.RootElement.GetProperty("id").GetString();
            var tool = request.RootElement.GetProperty("tool").GetString() ?? string.Empty;
            var args = request.RootElement.TryGetProperty("args", out var value) ? value.Clone() : default;
            var result = await commands.ExecuteAsync(tool, args);
            return JsonSerializer.SerializeToUtf8Bytes(new { id, ok = true, result }, AiBridgeCommands.JsonOptions);
        }
        catch (Exception exception) when (exception is AiBridgeException or JsonException or KeyNotFoundException
            or InvalidOperationException or InvalidDataException or ArgumentException or FormatException)
        {
            logger.LogWarning(exception, "AI bridge command failed.");
            return JsonSerializer.SerializeToUtf8Bytes(new { id, ok = false, error = exception.Message }, AiBridgeCommands.JsonOptions);
        }
        finally
        {
            CommandExecuted?.Invoke();
        }
    }

    private void SetStatus(AiBridgeStatus status)
    {
        if (Status != status)
        {
            Status = status;
            Changed?.Invoke();
        }
    }
}
