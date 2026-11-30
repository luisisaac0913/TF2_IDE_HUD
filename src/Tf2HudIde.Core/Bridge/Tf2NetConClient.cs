using System.Net.Sockets;
using System.Text;

namespace Tf2HudIde.Core.Bridge;

public sealed class Tf2NetConClient : IDisposable
{
    private TcpClient? _client;
    private NetworkStream? _stream;
    private CancellationTokenSource? _cts;
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private CancellationTokenSource? _debounceCts;

    public string Host { get; private set; } = "127.0.0.1";
    public int Port { get; private set; } = 2121;
    public bool IsConnected => _client?.Connected == true;

    public event Action<bool, string>? ConnectionStateChanged;
    public event Action<string>? LogReceived;

    public async Task<bool> ConnectAsync(string host = "127.0.0.1", int port = 2121, CancellationToken ct = default)
    {
        Disconnect();
        Host = host;
        Port = port;

        try
        {
            var client = new TcpClient();
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(2));
            await client.ConnectAsync(host, port, timeoutCts.Token);

            _client = client;
            _stream = client.GetStream();
            _cts = new CancellationTokenSource();
            ConnectionStateChanged?.Invoke(true, $"Conectado a TF2 NetCon ({host}:{port})");
            _ = Task.Run(() => ReadLoopAsync(_cts.Token), _cts.Token);
            return true;
        }
        catch (Exception ex)
        {
            ConnectionStateChanged?.Invoke(false, $"TF2 NetCon no disponible en {host}:{port} ({ex.Message})");
            Disconnect();
            return false;
        }
    }

    public void Disconnect()
    {
        try { _cts?.Cancel(); } catch { /* ignore */ }
        _cts?.Dispose();
        _cts = null;

        try { _stream?.Dispose(); } catch { /* ignore */ }
        _stream = null;

        try { _client?.Dispose(); } catch { /* ignore */ }
        _client = null;

        ConnectionStateChanged?.Invoke(false, "Desconectado de TF2 NetCon");
    }

    public async Task<bool> SendCommandAsync(string command, CancellationToken ct = default)
    {
        if (!IsConnected || _stream == null)
        {
            LogReceived?.Invoke($"[Local] No conectado a TF2. Comando pendiente: {command}");
            return false;
        }

        await _sendLock.WaitAsync(ct);
        try
        {
            var bytes = Encoding.UTF8.GetBytes(command.TrimEnd() + "\r\n");
            await _stream.WriteAsync(bytes, ct);
            await _stream.FlushAsync(ct);
            LogReceived?.Invoke($"> {command}");
            return true;
        }
        catch (Exception ex)
        {
            LogReceived?.Invoke($"[Error NetCon] {ex.Message}");
            Disconnect();
            return false;
        }
        finally
        {
            _sendLock.Release();
        }
    }

    public void RequestReloadSchemeDebounced(int delayMs = 150)
    {
        _debounceCts?.Cancel();
        _debounceCts?.Dispose();
        _debounceCts = new CancellationTokenSource();
        var token = _debounceCts.Token;

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(delayMs, token);
                await SendCommandAsync("hud_reloadscheme", token);
            }
            catch (OperationCanceledException)
            {
                // Debounced by a newer save
            }
        }, token);
    }

    private async Task ReadLoopAsync(CancellationToken ct)
    {
        if (_stream == null) return;
        var buffer = new byte[4096];
        var sb = new StringBuilder();

        try
        {
            while (!ct.IsCancellationRequested && IsConnected)
            {
                int read = await _stream.ReadAsync(buffer, ct);
                if (read <= 0) break;
                sb.Append(Encoding.UTF8.GetString(buffer, 0, read));
                var text = sb.ToString();
                int lastNl = text.LastIndexOf('\n');
                if (lastNl >= 0)
                {
                    var chunk = text[..lastNl];
                    sb.Remove(0, lastNl + 1);
                    foreach (var line in chunk.Split('\n'))
                    {
                        var trimmed = line.TrimEnd('\r');
                        if (!string.IsNullOrWhiteSpace(trimmed))
                            LogReceived?.Invoke(trimmed);
                    }
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            LogReceived?.Invoke($"[NetCon cerrado] {ex.Message}");
        }
        finally
        {
            Disconnect();
        }
    }

    public void Dispose()
    {
        _debounceCts?.Cancel();
        _debounceCts?.Dispose();
        Disconnect();
        _sendLock.Dispose();
    }
}
