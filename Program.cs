using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;

var baseFolder = AppContext.BaseDirectory;
var shareFolder = Path.Combine(baseFolder, "share");
Directory.CreateDirectory(shareFolder);
const int port = 8080;
var interfaces = GetNetworkInterfaces();
if (interfaces.Length == 0)
{
    Console.Error.WriteLine("No active network interface with an IPv4 address was found.");
    Console.ReadKey();
    return;
}

Console.WriteLine("Choose the network interface students will use:");
for (var i = 0; i < interfaces.Length; i++)
    Console.WriteLine($"{i + 1}. {interfaces[i].Name} — {interfaces[i].Address}");
Console.Write($"Selection (1-{interfaces.Length}): ");
var selection = Console.ReadLine();
if (!int.TryParse(selection, out var selected) || selected < 1 || selected > interfaces.Length)
{
    Console.Error.WriteLine("Invalid selection. Sharing cancelled.");
    return;
}

var chosen = interfaces[selected - 1];
var address = chosen.Address;
var listener = new TcpListener(IPAddress.Parse(address), port);
try { listener.Start(512); }
catch (SocketException ex)
{
    Console.Error.WriteLine($"Could not start on port {port}: {ex.Message}");
    Console.Error.WriteLine("Check whether another app is using this port.");
    Console.ReadKey();
    return;
}

var url = $"http://{address}:{port}/";
Console.WriteLine("GDG Folder Share is running");
Console.WriteLine($"Network: {chosen.Name}");
Console.WriteLine($"Students connect to: {url}");
Console.WriteLine($"Serving files from: {shareFolder}");
if (!GetSharedFiles(shareFolder).Any()) Console.WriteLine("The share folder is empty. Copy files into it to make them available.");
Console.WriteLine("Keep this window open. Press Ctrl+C to stop sharing.");
Console.WriteLine("Student devices must use the same Wi-Fi/LAN, with device-to-device traffic allowed.");
try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }

while (true)
{
    var client = await listener.AcceptTcpClientAsync();
    _ = Task.Run(() => Handle(client, shareFolder));
}

static async Task Handle(TcpClient client, string shareFolder)
{
    using (client)
    {
        try
        {
            client.NoDelay = true;
            await using var network = client.GetStream();
            var request = await ReadHeaders(network);
            var firstLine = request.Split("\r\n", 2)[0].Split(' ', 3);
            if (firstLine.Length < 2) { await SendError(network, 400, "Bad Request"); return; }
            var method = firstLine[0];
            if (method is not ("GET" or "HEAD")) { await SendError(network, 405, "Method Not Allowed"); return; }
            var target = firstLine[1];
            var pathOnly = target.Split('?', 2)[0];
            string decodedPath;
            try { decodedPath = Uri.UnescapeDataString(pathOnly); }
            catch { await SendError(network, 400, "Bad Request"); return; }

            if (decodedPath == "/")
            {
                var files = GetSharedFiles(shareFolder);
                var items = string.Join("\n", files.Select(f => $"<li><a href=\"/download/{Uri.EscapeDataString(f.Name)}\">{WebUtility.HtmlEncode(f.Name)}</a><span>{FormatSize(f.Length)}</span></li>"));
                var html = $$"""
                    <!doctype html><html><head><meta name="viewport" content="width=device-width,initial-scale=1"><meta charset="utf-8">
                    <title>GDG Student Downloads</title><style>
                    *{box-sizing:border-box}body{font:16px system-ui,sans-serif;background:#f3f6fb;color:#172033;margin:0;padding:32px 18px}
                    main{max-width:760px;margin:auto;background:white;border-radius:18px;padding:28px;box-shadow:0 8px 36px #17203318}
                    h1{margin:0 0 8px;font-size:clamp(24px,5vw,36px)}p{color:#536078}ul{padding:0;list-style:none}li{display:flex;justify-content:space-between;gap:16px;align-items:center;border-top:1px solid #e6eaf1;padding:18px 4px}
                    a{color:#145bd7;font-weight:650;overflow-wrap:anywhere}li span{white-space:nowrap;color:#667085;font-size:14px}.note{background:#edf4ff;border-radius:10px;padding:14px;color:#33415f;font-size:14px}
                    </style></head><body><main><h1>Student Downloads</h1><p>Select a file to download. Large downloads can be resumed if interrupted.</p>
                    <ul>{{items}}</ul><div class="note">Keep this sharing app open while downloading. Connect to the same Wi-Fi or local network.</div></main></body></html>
                    """;
                var body = Encoding.UTF8.GetBytes(html);
                await WriteHeaders(network, 200, "OK", "text/html; charset=utf-8", body.Length, method == "HEAD");
                if (method != "HEAD") await network.WriteAsync(body);
                return;
            }

            if (!decodedPath.StartsWith("/download/", StringComparison.Ordinal)) { await SendError(network, 404, "Not Found"); return; }
            var name = Path.GetFileName(decodedPath[10..]);
            var filePath = FindSharedFile(shareFolder, name);
            if (filePath is null)
            { await SendError(network, 404, "Not Found"); return; }

            var info = new FileInfo(filePath);
            var headers = ParseHeaders(request);
            var start = 0L;
            var end = info.Length - 1;
            var status = 200;
            if (headers.TryGetValue("range", out var range) && range.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase))
            {
                var parts = range[6..].Split('-', 2);
                if (long.TryParse(parts[0], out var parsedStart)) start = parsedStart;
                if (parts.Length > 1 && long.TryParse(parts[1], out var parsedEnd)) end = parsedEnd;
                if (start < 0 || end < start || start >= info.Length)
                {
                    await WriteHeaders(network, 416, "Range Not Satisfiable", "text/plain", 0, false, $"Content-Range: bytes */{info.Length}\r\n");
                    return;
                }
                end = Math.Min(end, info.Length - 1);
                status = 206;
            }

            var length = end - start + 1;
            var extra = $"Accept-Ranges: bytes\r\nContent-Disposition: attachment; filename*=UTF-8''{Uri.EscapeDataString(name)}\r\n";
            if (status == 206) extra += $"Content-Range: bytes {start}-{end}/{info.Length}\r\n";
            await WriteHeaders(network, status, status == 206 ? "Partial Content" : "OK", "application/octet-stream", length, method == "HEAD", extra);
            if (method == "HEAD") return;
            await using var file = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            file.Seek(start, SeekOrigin.Begin);
            var buffer = new byte[1024 * 1024];
            var remaining = length;
            while (remaining > 0)
            {
                var count = await file.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, remaining)));
                if (count == 0) break;
                await network.WriteAsync(buffer.AsMemory(0, count));
                remaining -= count;
            }
        }
        catch { /* A disconnected student should not stop other downloads. */ }
    }
}

static async Task<string> ReadHeaders(NetworkStream stream)
{
    using var buffer = new MemoryStream();
    var one = new byte[1];
    while (buffer.Length < 16 * 1024)
    {
        var count = await stream.ReadAsync(one);
        if (count == 0) break;
        buffer.WriteByte(one[0]);
        var n = buffer.Length;
        if (n >= 4)
        {
            var a = buffer.GetBuffer();
            if (a[n - 4] == 13 && a[n - 3] == 10 && a[n - 2] == 13 && a[n - 1] == 10) break;
        }
    }
    return Encoding.ASCII.GetString(buffer.ToArray());
}

static Dictionary<string, string> ParseHeaders(string request)
{
    var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    foreach (var line in request.Split("\r\n").Skip(1))
    {
        var colon = line.IndexOf(':');
        if (colon > 0) result[line[..colon].Trim()] = line[(colon + 1)..].Trim();
    }
    return result;
}

static async Task WriteHeaders(NetworkStream stream, int status, string reason, string contentType, long length, bool head, string extra = "")
{
    var header = $"HTTP/1.1 {status} {reason}\r\nContent-Type: {contentType}\r\nContent-Length: {length}\r\nConnection: close\r\nX-Content-Type-Options: nosniff\r\n{extra}\r\n";
    await stream.WriteAsync(Encoding.ASCII.GetBytes(header));
}

static async Task SendError(NetworkStream stream, int status, string reason)
{
    try { await WriteHeaders(stream, status, reason, "text/plain; charset=utf-8", 0, false); } catch { }
}

static (string Name, string Address)[] GetNetworkInterfaces()
{
    return NetworkInterface.GetAllNetworkInterfaces()
        .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
        .SelectMany(n => n.GetIPProperties().UnicastAddresses
            .Where(u => u.Address.AddressFamily == AddressFamily.InterNetwork
                     && !IPAddress.IsLoopback(u.Address)
                     && !u.Address.ToString().StartsWith("169.254."))
            .Select(u => (Name: $"{n.Name} ({n.NetworkInterfaceType})", Address: u.Address.ToString())))
        .DistinctBy(x => x.Address)
        .ToArray();
}

static string FormatSize(long bytes) => bytes >= 1024L * 1024 * 1024 ? $"{bytes / (1024d * 1024 * 1024):0.##} GB" : bytes >= 1024 * 1024 ? $"{bytes / (1024d * 1024):0.##} MB" : $"{bytes / 1024d:0.##} KB";

static FileInfo[] GetSharedFiles(string shareFolder)
{
    return Directory.EnumerateFiles(shareFolder, "*", SearchOption.TopDirectoryOnly)
        .Select(p => new FileInfo(p)).OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToArray();
}

static string? FindSharedFile(string shareFolder, string name)
{
    if (string.IsNullOrWhiteSpace(name) || name != Path.GetFileName(name)) return null;
    var path = Path.GetFullPath(Path.Combine(shareFolder, name));
    var fullShare = Path.GetFullPath(shareFolder).TrimEnd(Path.DirectorySeparatorChar);
    if (!string.Equals(Path.GetDirectoryName(path), fullShare, StringComparison.OrdinalIgnoreCase)) return null;
    return File.Exists(path) ? path : null;
}
