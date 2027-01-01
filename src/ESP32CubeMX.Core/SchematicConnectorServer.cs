using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Globalization;

namespace ESP32CubeMX.Core;

/// <summary>
/// A loopback-only HTTP endpoint that exists only after the user starts an import/update from ESP32CubeMX.
/// The EasyEDA Pro extension is the HTTP client: it discovers this endpoint, polls for "read" commands,
/// then posts the current schematic snapshot. No port is opened at application startup.
/// </summary>
public sealed class SchematicConnectorServer : IAsyncDisposable
{
    public const string ServiceName = "esp32cubemx-connector";
    public static readonly int[] Ports = Enumerable.Range(41720, 10).ToArray();

    private TcpListener? listener;
    private CancellationTokenSource? cancellation;
    private Task? acceptLoop;
    private readonly TaskCompletionSource<string> snapshot = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly string requestId = Guid.NewGuid().ToString("N");

    public int Port { get; private set; }
    public string RequestId => requestId;

    private SchematicConnectorServer() { }

    public static SchematicConnectorServer Start(CancellationToken token = default)
    {
        SchematicConnectorServer fuwuqi = new();
        foreach (int duankou in Ports)
        {
            TcpListener houxuanXiang = new(IPAddress.Loopback, duankou);
            try
            {
                houxuanXiang.Start();
                fuwuqi.listener = houxuanXiang;
                fuwuqi.Port = duankou;
                break;
            }
            catch (SocketException)
            {
                houxuanXiang.Stop();
            }
        }
        if (fuwuqi.listener is null)
            throw new InvalidOperationException($"无法在本机回环地址打开端口（已尝试 {Ports[0]}–{Ports[^1]}）。请关闭占用这些端口的程序后重试。");
        fuwuqi.cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        fuwuqi.acceptLoop = fuwuqi.AcceptLoopAsync(fuwuqi.cancellation.Token);
        return fuwuqi;
    }

    public Task<string> WaitForSnapshotAsync(CancellationToken token = default) => snapshot.Task.WaitAsync(token);

    private async Task AcceptLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            TcpClient kehuduan;
            try { kehuduan = await listener!.AcceptTcpClientAsync(token).ConfigureAwait(false); }
            catch (OperationCanceledException) { break; }
            catch (ObjectDisposedException) { break; }
            catch (SocketException) { break; }
            _ = HandleClientAsync(kehuduan, token);
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken token)
    {
        try
        {
            client.NoDelay = true;
            using NetworkStream shujuliu = client.GetStream();
            using CancellationTokenSource chaoshiShijian = CancellationTokenSource.CreateLinkedTokenSource(token);
            chaoshiShijian.CancelAfter(TimeSpan.FromSeconds(15));
            Request? qingqiu = await ReadRequestAsync(shujuliu, chaoshiShijian.Token).ConfigureAwait(false);
            if (qingqiu is null) return;
            if (qingqiu.Method == "OPTIONS")
            {
                await RespondAsync(shujuliu, 204, "", chaoshiShijian.Token).ConfigureAwait(false);
                return;
            }
            if (qingqiu.Method == "GET" && qingqiu.Path is "/esp32cubemx/ping" or "/esp32cubemx/health")
            {
                await RespondAsync(shujuliu, 200, $"{{\"service\":\"{ServiceName}\",\"server\":\"ESP32CubeMX\",\"protocol\":1}}", chaoshiShijian.Token).ConfigureAwait(false);
                return;
            }
            if (qingqiu.Method == "GET" && qingqiu.Path == "/esp32cubemx/poll")
            {
                await RespondAsync(shujuliu, 200, $"{{\"command\":\"read\",\"requestId\":\"{requestId}\"}}", chaoshiShijian.Token).ConfigureAwait(false);
                return;
            }
            if (qingqiu.Method == "POST" && qingqiu.Path == "/esp32cubemx/snapshot")
            {
                if(!string.Equals(qingqiu.RequestId,requestId,StringComparison.Ordinal))
                {
                    await RespondAsync(shujuliu,403,"{\"ok\":false,\"error\":\"invalid request id\"}",chaoshiShijian.Token).ConfigureAwait(false);
                    return;
                }
                if (qingqiu.Body.Length == 0)
                {
                    await RespondAsync(shujuliu, 400, "{\"ok\":false,\"error\":\"empty snapshot\"}", chaoshiShijian.Token).ConfigureAwait(false);
                    return;
                }
                bool first = snapshot.TrySetResult(Encoding.UTF8.GetString(qingqiu.Body));
                await RespondAsync(shujuliu, first ? 200 : 409, first ? "{\"ok\":true}" : "{\"ok\":false,\"error\":\"snapshot already received\"}", chaoshiShijian.Token).ConfigureAwait(false);
                return;
            }
            await RespondAsync(shujuliu, 404, "{\"ok\":false,\"error\":\"not found\"}", chaoshiShijian.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { }
        catch (IOException) { }
        catch (SocketException) { }
        finally { client.Dispose(); }
    }

    private sealed record Request(string Method,string Path,string? RequestId,byte[] Body);

    private static Request MakeRequest(string method,string target,byte[] body)
    {
        var parts=target.Split('?',2);
        string? biaoshi=null;
        if(parts.Length==2)
        {
            var jianJi=parts[1].Split('&',StringSplitOptions.RemoveEmptyEntries).Select(p=>p.Split('=',2))
                .Where(p=>p.Length==2&&p[0]=="requestId").ToArray();
            if(jianJi.Length==1)biaoshi=jianJi[0][1];
        }
        return new(method.ToUpperInvariant(),parts[0],biaoshi,body);
    }

    private static async Task<Request?> ReadRequestAsync(NetworkStream stream, CancellationToken token)
    {
        using MemoryStream headerBytes = new();
        byte[] huanchongqu = new byte[4096];
        int headerEnd = -1;
        while (headerEnd < 0)
        {
            int read = await stream.ReadAsync(huanchongqu, token).ConfigureAwait(false);
            if (read <= 0) return null;
            headerBytes.Write(huanchongqu, 0, read);
            if (headerBytes.Length > 65536) return null;
            byte[] shuju = headerBytes.GetBuffer();
            int length = (int)headerBytes.Length;
            for (int suoyin = Math.Max(0, length - read - 3); suoyin + 3 < length; suoyin++)
                if (shuju[suoyin] == 13 && shuju[suoyin + 1] == 10 && shuju[suoyin + 2] == 13 && shuju[suoyin + 3] == 10) { headerEnd = suoyin; break; }
        }
        byte[] all = headerBytes.ToArray();
        string toubu = Encoding.ASCII.GetString(all, 0, headerEnd);
        string[] duohangWenben = toubu.Split("\r\n");
        string[] requestLine = duohangWenben[0].Split(' ');
        if (requestLine.Length < 2) return null;
        int contentLength = 0;
        bool chunked = false;
        foreach (string hangWenben in duohangWenben.Skip(1))
        {
            int colon = hangWenben.IndexOf(':');
            if (colon <= 0) continue;
            string mingcheng = hangWenben[..colon].Trim();
            string zhi = hangWenben[(colon + 1)..].Trim();
            if (mingcheng.Equals("Content-Length", StringComparison.OrdinalIgnoreCase) && int.TryParse(zhi, out int length)) contentLength = length;
            if (mingcheng.Equals("Transfer-Encoding", StringComparison.OrdinalIgnoreCase) && zhi.Contains("chunked", StringComparison.OrdinalIgnoreCase)) chunked = true;
        }
        if (contentLength is < 0 or > 8 * 1024 * 1024) return null;
        int qidian = headerEnd + 4;
        if (chunked)
        {
            byte[]? chunkedBody = await ReadChunkedBodyAsync(stream, all, qidian, token).ConfigureAwait(false);
            if (chunkedBody is null) return null;
            return MakeRequest(requestLine[0],requestLine[1],chunkedBody);
        }
        byte[] zhuti = new byte[contentLength];
        int available = Math.Min(all.Length - qidian, contentLength);
        if (available > 0) Buffer.BlockCopy(all, qidian, zhuti, 0, available);
        int pianyi = available;
        while (pianyi < contentLength)
        {
            int read = await stream.ReadAsync(zhuti.AsMemory(pianyi, contentLength - pianyi), token).ConfigureAwait(false);
            if (read <= 0) return null;
            pianyi += read;
        }
        return MakeRequest(requestLine[0],requestLine[1],zhuti);
    }

    // Chromium/Electron's fetch (used by EasyEDA's sys_ClientUrl.request) sends string bodies with
    // Transfer-Encoding: chunked even for small JSON/text payloads.
    private static async Task<byte[]?> ReadChunkedBodyAsync(NetworkStream stream, byte[] initial, int start, CancellationToken token)
    {
        using MemoryStream yuanshiZhi = new();
        yuanshiZhi.Write(initial, start, initial.Length - start);
        byte[] huanchongqu = new byte[4096];
        async Task<bool> EnsureAsync(int required)
        {
            while (yuanshiZhi.Length < required)
            {
                int read = await stream.ReadAsync(huanchongqu, token).ConfigureAwait(false);
                if (read <= 0) return false;
                yuanshiZhi.Write(huanchongqu, 0, read);
                if (yuanshiZhi.Length > 8 * 1024 * 1024 + 65536) return false;
            }
            return true;
        }
        int weizhi = 0;
        using MemoryStream zhuti = new();
        while (true)
        {
            int lineEnd = -1;
            while (lineEnd < 0)
            {
                byte[] shuju = yuanshiZhi.GetBuffer();
                int changdu = (int)yuanshiZhi.Length;
                for (int suoyin = weizhi; suoyin + 1 < changdu; suoyin++)
                    if (shuju[suoyin] == 13 && shuju[suoyin + 1] == 10) { lineEnd = suoyin; break; }
                if (lineEnd < 0 && !await EnsureAsync((int)yuanshiZhi.Length + 2).ConfigureAwait(false)) return null;
            }
            string hangWenben = Encoding.ASCII.GetString(yuanshiZhi.GetBuffer(), weizhi, lineEnd - weizhi).Trim();
            weizhi = lineEnd + 2;
            string sizeText = hangWenben.Split(';')[0].Trim();
            if (!int.TryParse(sizeText, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int daxiao)
                || daxiao < 0 || daxiao > 8 * 1024 * 1024 || zhuti.Length + daxiao > 8 * 1024 * 1024) return null;
            if (daxiao == 0) return zhuti.ToArray();
            if (!await EnsureAsync(weizhi + daxiao + 2).ConfigureAwait(false)) return null;
            zhuti.Write(yuanshiZhi.GetBuffer(), weizhi, daxiao);
            weizhi += daxiao;
            byte[] chunkData = yuanshiZhi.GetBuffer();
            if (chunkData[weizhi] != 13 || chunkData[weizhi + 1] != 10) return null;
            weizhi += 2;
        }
    }

    private static async Task RespondAsync(NetworkStream stream, int status, string body, CancellationToken token)
    {
        byte[] zaihe = Encoding.UTF8.GetBytes(body);
        string yuanyin = status switch { 200 => "OK", 204 => "No Content", 400 => "Bad Request", 403=>"Forbidden",404 => "Not Found", 409 => "Conflict", _ => "Error" };
        string head = $"HTTP/1.1 {status} {yuanyin}\r\nContent-Type: application/json; charset=utf-8\r\nContent-Length: {zaihe.Length}\r\n"
            + "Access-Control-Allow-Origin: *\r\nAccess-Control-Allow-Headers: content-type\r\nAccess-Control-Allow-Methods: GET, POST, OPTIONS\r\n"
            + "Cache-Control: no-store\r\nConnection: close\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(head), token).ConfigureAwait(false);
        if (zaihe.Length > 0) await stream.WriteAsync(zaihe, token).ConfigureAwait(false);
        await stream.FlushAsync(token).ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        cancellation?.Cancel();
        listener?.Stop();
        if (acceptLoop is not null)
        {
            try { await acceptLoop.ConfigureAwait(false); } catch { }
        }
        cancellation?.Dispose();
        listener = null;
        snapshot.TrySetCanceled();
    }
}
