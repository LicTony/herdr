using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using HerdrBtServer;

Console.WriteLine("herdr-bt-server v0.3.0");
Console.WriteLine();

// Parse mode flags
bool tcpOnly = args.Contains("--tcp-only");
bool btOnly  = args.Contains("--bt-only");

if (tcpOnly && btOnly)
{
    Console.Error.WriteLine("Error: --tcp-only and --bt-only are mutually exclusive.");
    return 1;
}

// The TCP listener is reachable from the whole network, so it only starts with a long enough shared secret.
// Without one, --tcp-only fails and the default mode runs Bluetooth only.
string? tcpToken = Environment.GetEnvironmentVariable("HERDR_BT_TOKEN");
string? tokenProblem =
    string.IsNullOrWhiteSpace(tcpToken) ? "HERDR_BT_TOKEN is not set"
    : tcpToken.Length < TcpServer.MinTokenLength ? $"HERDR_BT_TOKEN is shorter than {TcpServer.MinTokenLength} characters"
    : null;
string tokenHint = $"Set HERDR_BT_TOKEN to a shared secret of at least {TcpServer.MinTokenLength} characters to enable TCP/WiFi.";

if (tcpOnly && tokenProblem != null)
{
    Console.Error.WriteLine($"Error: {tokenProblem}. TCP clients must send it as \"token\" in every request.");
    Console.Error.WriteLine(tokenHint);
    return 1;
}

bool runTcp = !btOnly && tokenProblem == null;
if (!btOnly && tokenProblem != null)
    Console.WriteLine($"[TCP] Disabled: {tokenProblem}. {tokenHint}");

X509Certificate2? certificate = null;
if (runTcp)
{
    try
    {
        certificate = TlsCertificate.LoadOrCreate(TlsCertificate.DefaultPath);
    }
    catch (Exception ex) when (ex is CryptographicException or IOException or UnauthorizedAccessException)
    {
        string problem = $"cannot load the TLS certificate at {TlsCertificate.DefaultPath}: {ex.Message}";
        const string certHint = "Delete the file to create a new certificate; clients must then pin the new fingerprint.";
        if (tcpOnly)
        {
            Console.Error.WriteLine($"Error: {problem}");
            Console.Error.WriteLine(certHint);
            return 1;
        }

        // Same as a missing token: the default mode keeps Bluetooth running without TCP.
        Console.WriteLine($"[TCP] Disabled: {problem} {certHint}");
        runTcp = false;
    }

    if (runTcp)
        Console.WriteLine($"[TCP] TLS certificate: {TlsCertificate.DefaultPath}");
}

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
};

var tasks = new List<Task>();

if (runTcp)
{
    var tcp = new TcpServer(tcpToken!, certificate!, port: 7373);
    tasks.Add(tcp.RunAsync(cts.Token));
}

if (!tcpOnly)
{
    var bt = new BluetoothServer();
    tasks.Add(bt.RunAsync(cts.Token));
}

Console.WriteLine($"Running: {(!runTcp ? "Bluetooth only" : tcpOnly ? "TCP/WiFi only" : "TCP/WiFi + Bluetooth")}");
Console.WriteLine("Ctrl+C to stop.");
Console.WriteLine();

await Task.WhenAll(tasks);
return 0;
