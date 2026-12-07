using System.Text;
using InTheHand.Net;
using InTheHand.Net.Bluetooth;
using InTheHand.Net.Sockets;

namespace HerdrBtServer;

/// <summary>
/// Bluetooth RFCOMM server using the Serial Port Profile (SPP) UUID.
/// Accepts one client at a time; reads newline-terminated JSON requests
/// and writes JSON responses — identical protocol to TcpServer.
/// </summary>
internal sealed class BluetoothServer
{
    // Standard SPP UUID — must match the Flutter app.
    private static readonly Guid SppUuid =
        new("00001101-0000-1000-8000-00805f9b34fb");

    private BluetoothListener? _listener;

    public async Task RunAsync(CancellationToken ct)
    {
        try
        {
            _listener = new BluetoothListener(SppUuid)
            {
                ServiceName = "herdr-remote"
            };
            _listener.Start();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[BT] Failed to start: {ex.Message}");
            Console.WriteLine("[BT] Make sure Bluetooth is enabled and the adapter is available.");
            return;
        }

        try
        {
            var localName = BluetoothRadio.Default?.Name ?? "unknown";
            Console.WriteLine($"[BT] Listening — radio: {localName}  UUID: {SppUuid}");
        }
        catch
        {
            Console.WriteLine($"[BT] Listening — UUID: {SppUuid}");
        }

        while (!ct.IsCancellationRequested)
        {
            BluetoothClient client;
            try
            {
                // AcceptBluetoothClient is blocking — run on thread pool
                // so we can respect cancellation.
                client = await Task.Run(
                    () => _listener.AcceptBluetoothClient(),
                    ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                if (!ct.IsCancellationRequested)
                    Console.WriteLine($"[BT] Accept error: {ex.Message}");
                break;
            }

            _ = HandleClientAsync(client, ct);
        }

        _listener.Stop();
        Console.WriteLine("[BT] Stopped.");
    }

    private static async Task HandleClientAsync(BluetoothClient client, CancellationToken ct)
    {
        var remote = client.RemoteMachineName ?? "unknown";
        Console.WriteLine($"[BT] Connected: {remote}");

        try
        {
            await using var stream = client.GetStream();
            using var reader = new StreamReader(stream, Encoding.UTF8, leaveOpen: true);
            await using var writer = new StreamWriter(stream, Encoding.UTF8, leaveOpen: true)
            {
                AutoFlush = true
            };

            while (!ct.IsCancellationRequested)
            {
                string? line = await reader.ReadLineAsync(ct);
                if (line == null) break;

                Console.WriteLine($"[BT] ← {line}");
                string response = CommandHandler.Handle(line);
                Console.WriteLine($"[BT] → {response}");

                await writer.WriteLineAsync(response.AsMemory(), ct);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Console.WriteLine($"[BT] Error ({remote}): {ex.Message}");
        }
        finally
        {
            client.Close();
            Console.WriteLine($"[BT] Disconnected: {remote}");
        }
    }
}
