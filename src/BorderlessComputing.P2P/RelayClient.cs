// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace BorderlessComputing.P2P;

internal sealed record RelayPeer(string Id, string Name, string Ip);

/// <summary>
/// Keeps one WebSocket open to the rendezvous Worker and reconnects with backoff. The Worker hibernates between
/// messages, and our "ping" keep-alives are answered without waking it, so an idle connection costs nothing.
/// </summary>
internal sealed class RelayClient : IAsyncDisposable
{
    private static readonly TimeSpan PingInterval = TimeSpan.FromSeconds(25);
    private readonly Uri connectUri;
    private readonly CancellationTokenSource stop = new();
    private readonly SemaphoreSlim sendLock = new(1, 1);
    private ClientWebSocket? socket;
    private CancellationTokenSource? connection;
    private Task? runner;

    public RelayClient(Uri relayBase, string roomId, string deviceId, string name)
    {
        var builder = new UriBuilder(relayBase)
        {
            Path = $"/v1/rooms/{roomId}/connect",
            Query = $"device={Uri.EscapeDataString(deviceId)}&name={Uri.EscapeDataString(name)}",
        };
        if (builder.Scheme == Uri.UriSchemeHttps)
        {
            builder.Scheme = "wss";
        }
        else if (builder.Scheme == Uri.UriSchemeHttp)
        {
            builder.Scheme = "ws";
        }

        connectUri = builder.Uri;
    }

    public event Action<RelayPeer, IReadOnlyList<RelayPeer>>? Welcome;

    public event Action<RelayPeer>? PeerJoined;

    public event Action<string>? PeerLeft;

    public event Action<string, JsonElement>? SignalReceived;

    public event Action? Disconnected;

    public bool IsConnected => socket?.State == WebSocketState.Open;

    public void Start() => runner ??= Task.Run(RunAsync);

    /// <summary>Drop the current connection and reconnect now (e.g. after the network changed).</summary>
    public void Reconnect() => connection?.Cancel();

    public async Task<bool> SendSignalAsync(string to, object data)
    {
        var current = socket;
        if (current?.State != WebSocketState.Open)
        {
            return false;
        }

        byte[] payload = JsonSerializer.SerializeToUtf8Bytes(new { t = "signal", to, data }, P2PJson.Options);
        return await SendAsync(current, payload).ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        stop.Cancel();
        connection?.Cancel();
        if (runner != null)
        {
            try
            {
                await runner.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
        }
    }

    private async Task RunAsync()
    {
        var backoff = TimeSpan.FromSeconds(1);
        while (!stop.IsCancellationRequested)
        {
            using var ws = new ClientWebSocket();
            ws.Options.KeepAliveInterval = TimeSpan.Zero; // We send our own text pings so the Worker can auto-answer them.
            using var current = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
            connection = current;
            try
            {
                using (var connectTimeout = CancellationTokenSource.CreateLinkedTokenSource(current.Token))
                {
                    connectTimeout.CancelAfter(TimeSpan.FromSeconds(15));
                    await ws.ConnectAsync(connectUri, connectTimeout.Token).ConfigureAwait(false);
                }

                socket = ws;
                backoff = TimeSpan.FromSeconds(1);
                P2PLog.Info("Connected to the rendezvous relay.");
                using var pinger = new Timer(_ => _ = SendAsync(ws, "ping"u8.ToArray()), null, PingInterval, PingInterval);
                await ReceiveLoop(ws, current.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e) when (e is WebSocketException or OperationCanceledException or IOException or System.Net.Http.HttpRequestException)
            {
                P2PLog.Info($"Relay connection lost or failed: {e.GetType().Name}: {e.Message} Retrying in {backoff.TotalSeconds:0}s.");
            }
            catch (Exception e)
            {
                // Anything else used to end this loop silently, leaving the PC offline with nothing in the log.
                P2PLog.Info($"Relay connection error: {e.GetType().Name}: {e.Message} Retrying in {backoff.TotalSeconds:0}s.");
            }
            finally
            {
                socket = null;
                try
                {
                    Disconnected?.Invoke();
                }
                catch (Exception e)
                {
                    P2PLog.Info($"Relay disconnect handler failed: {e.GetType().Name}: {e.Message}");
                }
            }

            try
            {
                await Task.Delay(backoff, stop.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            backoff = TimeSpan.FromSeconds(Math.Min(backoff.TotalSeconds * 2, 60));
        }
    }

    private async Task ReceiveLoop(ClientWebSocket ws, CancellationToken cancellationToken)
    {
        var buffer = new byte[64 * 1024];
        while (ws.State == WebSocketState.Open)
        {
            int count = 0;
            bool endOfMessage;
            do
            {
                if (count == buffer.Length)
                {
                    throw new IOException("Relay message too large.");
                }

                var result = await ws.ReceiveAsync(buffer.AsMemory(count), cancellationToken).ConfigureAwait(false);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    return;
                }

                count += result.Count;
                endOfMessage = result.EndOfMessage;
            }
            while (!endOfMessage);

            if (count == 4 && buffer.AsSpan(0, 4).SequenceEqual("pong"u8))
            {
                continue;
            }

            Dispatch(buffer.AsSpan(0, count));
        }
    }

    private void Dispatch(ReadOnlySpan<byte> json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json.ToArray());
            var root = doc.RootElement;
            switch (root.GetProperty("t").GetString())
            {
                case "welcome":
                    var self = ReadPeer(root.GetProperty("self"));
                    var peers = root.GetProperty("peers").EnumerateArray().Select(ReadPeer).ToList();
                    Welcome?.Invoke(self, peers);
                    break;
                case "peer-joined":
                    PeerJoined?.Invoke(ReadPeer(root.GetProperty("peer")));
                    break;
                case "peer-left":
                    PeerLeft?.Invoke(root.GetProperty("id").GetString() ?? string.Empty);
                    break;
                case "signal":
                    SignalReceived?.Invoke(root.GetProperty("from").GetString() ?? string.Empty, root.GetProperty("data").Clone());
                    break;
                case "error":
                    P2PLog.Info($"Relay reported: {root.GetProperty("code").GetString()}.");
                    break;
            }
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            P2PLog.Info($"Ignored a malformed relay message: {e.GetType().Name}.");
        }
    }

    private static RelayPeer ReadPeer(JsonElement e) =>
        new(e.GetProperty("id").GetString() ?? string.Empty, e.GetProperty("name").GetString() ?? string.Empty, e.GetProperty("ip").GetString() ?? string.Empty);

    private async Task<bool> SendAsync(ClientWebSocket ws, byte[] payload)
    {
        await sendLock.WaitAsync().ConfigureAwait(false);
        try
        {
            if (ws.State != WebSocketState.Open)
            {
                return false;
            }

            await ws.SendAsync(payload, WebSocketMessageType.Text, true, CancellationToken.None).ConfigureAwait(false);
            return true;
        }
        catch (Exception e) when (e is WebSocketException or ObjectDisposedException or IOException)
        {
            return false;
        }
        finally
        {
            sendLock.Release();
        }
    }
}
