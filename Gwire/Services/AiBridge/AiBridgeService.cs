using System.Net.WebSockets;
using System.Text.Json;
namespace Gwire.Services.AiBridge;

/// <summary>
/// Connects the app to the local Gwire MCP server (the Gwire.Mcp project), so an AI client can create parts and build
/// and test schemes. While turned on with the button in the header, it tries to connect every second and reconnects
/// after the connection is lost. Each request from the server is executed by <see cref="CommonCommands"/>,
/// <see cref="PartCommands"/>, or <see cref="SchemeCommands"/> and answered on the same connection. The service creates
/// the command classes itself and gives them the services they need.
/// </summary>
public class AiBridgeService
{
    /// <summary>
    /// The WebSocket endpoint of the Gwire MCP server on this computer.
    /// </summary>
    public static Uri ServerUri { get; } = new("ws://127.0.0.1:5190/gwire");

    public AiBridgeConnectionStatus ConnectionStatus { get; private set; }

    /// <summary>
    /// Raised when <see cref="ConnectionStatus"/> changes.
    /// </summary>
    public event Action? ConnectionStatusChanged;

    /// <summary>
    /// Raised after each command, so the scheme editor re-renders also for changes that are not recorded in the history
    /// (scheme details), and after the scheme was replaced by a confirmation the user answered.
    /// </summary>
    public event Action? CommandExecuted;

    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(1);

    private CancellationTokenSource? connectionCancellation;

    private Task? connectionLoop;

    private readonly ILogger<AiBridgeService> logger;

    private readonly CommonCommands commonCommands;

    private readonly PartCommands partCommands;

    private readonly SchemeCommands schemeCommands;

    /// <summary>
    /// The tools of all command classes by name.
    /// </summary>
    private readonly Dictionary<string, Func<JsonElement, Task<object?>>> commands;

    /// <summary>
    /// Creates the command classes and gives them the services they work on.
    /// </summary>
    public AiBridgeService(EditorStateService editorState, UndoRedoService undoRedo, GwirePartsService parts,
        ConfirmationService confirmation, DialogService dialogs, ILogger<AiBridgeService> logger)
    {
        this.logger = logger;
        commonCommands = new CommonCommands(parts);
        partCommands = new PartCommands(editorState, parts);
        schemeCommands = new SchemeCommands(editorState, undoRedo, parts, confirmation, dialogs);
        schemeCommands.SchemeReplaced += () => CommandExecuted?.Invoke();
        // A tool name registered twice throws here.
        commands = new AiCommandsBase[] { commonCommands, partCommands, schemeCommands }
            .SelectMany(commandClass => commandClass.Commands)
            .ToDictionary(command => command.Key, command => command.Value);
    }

    /// <summary>
    /// Turns the bridge on or off.
    /// </summary>
    public Task ToggleAsync()
    {
        if (ConnectionStatus == AiBridgeConnectionStatus.Off)
        {
            connectionCancellation = new CancellationTokenSource();
            connectionLoop = RunConnectionLoopAsync(connectionCancellation.Token);
            return Task.CompletedTask;
        }

        return StopAsync();
    }

    /// <summary>
    /// Cancels the connection loop, waits until it ends, and sets the status to off.
    /// </summary>
    private async Task StopAsync()
    {
        if (connectionCancellation is null || connectionLoop is null)
        {
            return;
        }

        connectionCancellation.Cancel();
        await connectionLoop;
        connectionCancellation.Dispose();
        connectionCancellation = null;
        connectionLoop = null;
        SetConnectionStatus(AiBridgeConnectionStatus.Off);
    }

    /// <summary>
    /// Connects to the MCP server and serves its requests; after a failed attempt or a lost connection it waits
    /// <see cref="RetryDelay"/> and connects again, until the token is canceled.
    /// </summary>
    private async Task RunConnectionLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            SetConnectionStatus(AiBridgeConnectionStatus.Connecting);
            using (var socket = new ClientWebSocket())
            {
                try
                {
                    await socket.ConnectAsync(ServerUri, token);
                    SetConnectionStatus(AiBridgeConnectionStatus.Connected);
                    await ReceiveRequestsAsync(socket, token);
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

    /// <summary>
    /// Reads the server's requests while the connection is open and sends the answer to each one.
    /// </summary>
    private async Task ReceiveRequestsAsync(ClientWebSocket socket, CancellationToken token)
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
            var result = await ExecuteAsync(tool, args);
            return JsonSerializer.SerializeToUtf8Bytes(new { id, ok = true, result }, AiCommandsBase.JsonOptions);
        }
        catch (Exception exception) when (exception is AiBridgeException or JsonException or KeyNotFoundException
            or InvalidOperationException or InvalidDataException or ArgumentException or FormatException or IOException)
        {
            logger.LogWarning(exception, "AI bridge command failed.");
            return JsonSerializer.SerializeToUtf8Bytes(new { id, ok = false, error = exception.Message }, AiCommandsBase.JsonOptions);
        }
        finally
        {
            CommandExecuted?.Invoke();
        }
    }

    /// <summary>
    /// Executes one tool with its JSON arguments in the command class it belongs to and returns the result to serialize.
    /// </summary>
    /// <exception cref="AiBridgeException">The tool is unknown, the arguments are invalid, or the command cannot be done now.</exception>
    private Task<object?> ExecuteAsync(string tool, JsonElement args)
    {
        if (!commands.TryGetValue(tool, out var execute))
        {
            throw new AiBridgeException($"Unknown tool '{tool}'.");
        }
        if (schemeCommands.IsConfirmationPending && tool != "answer_confirmation")
        {
            throw new AiBridgeException("The app shows a confirmation about unsaved changes. Answer it with answer_confirmation first.");
        }
        return execute(args);
    }

    /// <summary>
    /// Sets the connection status and raises <see cref="ConnectionStatusChanged"/> when it changed.
    /// </summary>
    private void SetConnectionStatus(AiBridgeConnectionStatus status)
    {
        if (ConnectionStatus != status)
        {
            ConnectionStatus = status;
            ConnectionStatusChanged?.Invoke();
        }
    }
}
