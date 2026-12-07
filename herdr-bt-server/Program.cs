using HerdrBtServer;

Console.WriteLine("herdr-bt-server v0.2.0");
Console.WriteLine();

// Parse mode flags
bool tcpOnly = args.Contains("--tcp-only");
bool btOnly  = args.Contains("--bt-only");

if (tcpOnly && btOnly)
{
    Console.Error.WriteLine("Error: --tcp-only and --bt-only are mutually exclusive.");
    return 1;
}

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
};

var tasks = new List<Task>();

if (!btOnly)
{
    var tcp = new TcpServer(port: 7373);
    tasks.Add(tcp.RunAsync(cts.Token));
}

if (!tcpOnly)
{
    var bt = new BluetoothServer();
    tasks.Add(bt.RunAsync(cts.Token));
}

Console.WriteLine($"Running: {(btOnly ? "Bluetooth only" : tcpOnly ? "TCP/WiFi only" : "TCP/WiFi + Bluetooth")}");
Console.WriteLine("Ctrl+C to stop.");
Console.WriteLine();

await Task.WhenAll(tasks);
return 0;
