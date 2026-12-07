using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace HerdrBtServer;

/// <summary>
/// TCP server on port 7373 (WiFi/LAN).
/// Connections use TLS 1.2 or 1.3 with the server's self-signed certificate (see TlsCertificate);
/// clients verify it by its SHA-256 fingerprint. There is no plaintext mode.
/// Each connection reads newline-terminated JSON requests and writes one JSON response per request.
/// Every request must carry the shared secret (HERDR_BT_TOKEN) in a "token" field.
/// A request without a valid token gets {"ok":false,"error":"Unauthorized"} and the connection is closed.
/// After 5 failed attempts within 1 minute, the remote IP address is refused for 5 minutes.
/// </summary>
internal sealed class TcpServer(string token, X509Certificate2 certificate, int port = 7373)
{
    // A client that connects but never finishes the TLS handshake is dropped after this long.
    private static readonly TimeSpan HandshakeTimeout = TimeSpan.FromSeconds(10);

    /// <summary>Shortest accepted HERDR_BT_TOKEN, so the token cannot be guessed.</summary>
    public const int MinTokenLength = 16;

    private static readonly string UnauthorizedResponse =
        new JsonObject { ["ok"] = false, ["error"] = "Unauthorized" }.ToJsonString();

    private static readonly string BlockedResponse =
        new JsonObject { ["ok"] = false, ["error"] = "Too many failed attempts. Try again later." }.ToJsonString();

    // Keeps non-ASCII text readable in the log; the output is only logged and parsed, never embedded in HTML.
    private static readonly JsonSerializerOptions SanitizedJsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly TcpListener _listener = new(IPAddress.Any, port);
    private readonly byte[] _tokenHash = SHA256.HashData(Encoding.UTF8.GetBytes(token));
    private readonly AuthThrottle _throttle = new(
        maxFailures: 5, window: TimeSpan.FromMinutes(1), blockDuration: TimeSpan.FromMinutes(5));
    private readonly SslServerAuthenticationOptions _tlsOptions = new()
    {
        ServerCertificate = certificate,
        EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
        ClientCertificateRequired = false,
    };

    public async Task RunAsync(CancellationToken ct)
    {
        _listener.Start();
        Console.WriteLine($"[TCP] Listening on 0.0.0.0:{port}  (WiFi: 192.168.0.47:{port})");
        Console.WriteLine($"[TCP] TLS certificate SHA-256 fingerprint (pin it in the client): {TlsCertificate.Fingerprint(certificate)}");
        Console.WriteLine("[TCP] Send newline-terminated JSON with a \"token\" field over TLS. Ctrl+C to stop.");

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

    private async Task HandleClientAsync(TcpClient client, CancellationToken ct)
    {
        string remote = client.Client.RemoteEndPoint?.ToString() ?? "unknown";
        IPAddress address = (client.Client.RemoteEndPoint as IPEndPoint)?.Address ?? IPAddress.None;
        Console.WriteLine($"[TCP] Connected: {remote}");

        try
        {
            await using var stream = new SslStream(client.GetStream(), leaveInnerStreamOpen: false);
            if (!await TryHandshakeAsync(stream, remote, ct))
                return;

            using var reader = new StreamReader(stream, Encoding.UTF8, leaveOpen: true);
            await using var writer = new StreamWriter(stream, Encoding.UTF8, leaveOpen: true)
            {
                AutoFlush = true,
            };

            while (!ct.IsCancellationRequested)
            {
                string? line = await reader.ReadLineAsync(ct);
                if (line == null) break; // client disconnected

                // Checked on every request, so connections opened before a block cannot keep guessing.
                if (_throttle.IsBlocked(address))
                {
                    Console.WriteLine($"[TCP] Refused {remote}: blocked after too many failed attempts.");
                    await writer.WriteLineAsync(BlockedResponse.AsMemory(), ct);
                    break;
                }

                // The token is stripped before logging and dispatching.
                string? sanitized = Authenticate(line);
                if (sanitized == null)
                {
                    Console.WriteLine($"[TCP] Unauthorized request from {remote}; closing connection.");
                    if (_throttle.RecordFailure(address))
                        Console.WriteLine($"[TCP] Blocking {address} for {_throttle.BlockDuration.TotalMinutes:0} minutes after too many failed attempts.");
                    await writer.WriteLineAsync(UnauthorizedResponse.AsMemory(), ct);
                    break;
                }

                _throttle.RecordSuccess(address);
                Console.WriteLine($"[TCP] ← {sanitized}");
                string response = CommandHandler.Handle(sanitized);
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

    /// <summary>
    /// Runs the TLS handshake. Returns false, after logging why, when the client does not speak TLS,
    /// rejects the certificate, or takes longer than HandshakeTimeout.
    /// </summary>
    private async Task<bool> TryHandshakeAsync(SslStream stream, string remote, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(HandshakeTimeout);
        try
        {
            await stream.AuthenticateAsServerAsync(_tlsOptions, timeout.Token);
            return true;
        }
        catch (Exception ex) when (ex is AuthenticationException or IOException
                                   || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            Console.WriteLine($"[TCP] TLS handshake failed ({remote}): {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Returns the request as JSON without its "token" field when the token matches the shared secret;
    /// otherwise null (missing, non-string or wrong token, or a line that is not a valid JSON object,
    /// such as one with duplicate keys or invalid Unicode).
    /// </summary>
    private string? Authenticate(string line)
    {
        try
        {
            if (JsonNode.Parse(line) is not JsonObject request
                || request["token"] is not JsonValue value
                || !value.TryGetValue(out string? provided))
                return null;

            // Hashing both sides gives equal-length inputs, so the comparison time leaks nothing.
            byte[] providedHash = SHA256.HashData(Encoding.UTF8.GetBytes(provided));
            if (!CryptographicOperations.FixedTimeEquals(providedHash, _tokenHash))
                return null;

            request.Remove("token");
            return request.ToJsonString(SanitizedJsonOptions);
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }
}
