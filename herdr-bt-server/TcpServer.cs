using System.Net;
using System.Net.Sockets;
using System.Text;

namespace HerdrBtServer;

/// <summary>
/// TCP server on port 7373 for local testing.
/// Each connection reads a newline-terminated JSON request and writes a JSON response.
/// Replace this with BluetoothServer in Phase 2.
/// </summary>
internal sealed class TcpServer(int port = 7373)
{
    private readonly TcpListener _listener = new(IPAddress.Any, port);

    public async Task RunAsync(CancellationToken ct)
    {
        _listener.Start();
        Console.WriteLine($"[TCP] Listening on 0.0.0.0:{port}  (WiFi: 192.168.0.47:{port})");
        Console.WriteLine("[TCP] Send newline-terminated JSON. Ctrl+C to stop.");

        while (!ct.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            // Handle each client on its own task (fire-and-forget for prototype)
            _ = HandleClientAsync(client, ct);
        }

        _listener.Stop();
        Console.WriteLine("[TCP] Stopped.");
    }

    private static async Task HandleClientAsync(TcpClient client, CancellationToken ct)
    {
        string remote = client.Client.RemoteEndPoint?.ToString() ?? "unknown";
        Console.WriteLine($"[TCP] Connected: {remote}");

        try
        {
            await using var stream = client.GetStream();
            using var reader = new StreamReader(stream, Encoding.UTF8, leaveOpen: true);
            await using var writer = new StreamWriter(stream, Encoding.UTF8, leaveOpen: true)
            {
                AutoFlush = true,
            };

            while (!ct.IsCancellationRequested)
            {
                string? line = await reader.ReadLineAsync(ct);
                if (line == null) break; // client disconnected

                Console.WriteLine($"[TCP] ← {line}");
                string response = CommandHandler.Handle(line);
                Console.WriteLine($"[TCP] → {response}");

                await writer.WriteLineAsync(response.AsMemory(), ct);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Console.WriteLine($"[TCP] Error ({remote}): {ex.Message}");
        }
        finally
        {
            client.Close();
            Console.WriteLine($"[TCP] Disconnected: {remote}");
        }
    }
}
