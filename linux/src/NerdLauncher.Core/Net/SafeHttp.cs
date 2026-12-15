using System.Diagnostics;
using System.Net;

namespace NerdLauncher.Core.Net;

/// <summary>
/// Cliente HTTPS com lista de hosts permitidos, sem redirecionamentos, com limite de tamanho e tempo.
/// Mesmas regras do Vanilla.Request/Fetch/Download do Windows, sobre HttpClient.
/// </summary>
public static class SafeHttp
{
    static readonly HttpClient Client = Create();

    static HttpClient Create()
    {
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.None,
            ConnectTimeout = TimeSpan.FromSeconds(15),
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            MaxConnectionsPerServer = 16
        };
        var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", ProductInfo.UserAgent);
        return client;
    }

    public static Uri Authorize(string url, IEnumerable<string> hosts)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || !uri.IsDefaultPort ||
            uri.UserInfo.Length != 0 || !hosts.Contains(uri.Host, StringComparer.OrdinalIgnoreCase))
            throw new InvalidDataException("Fonte de rede não autorizada: " + url);
        return uri;
    }

    static async Task<HttpResponseMessage> Send(string url, IEnumerable<string> hosts, CancellationToken token)
    {
        var uri = Authorize(url, hosts);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        var response = await Client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.OK) return response;
        var status = (int)response.StatusCode;
        response.Dispose();
        throw new IOException("Resposta inesperada da fonte (HTTP " + status + "): " + uri.Host);
    }

    public static async Task<byte[]> Fetch(string url, IEnumerable<string> hosts, int maximum, CancellationToken token = default)
    {
        using var response = await Send(url, hosts, token).ConfigureAwait(false);
        await using var input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        using var output = new MemoryStream();
        await Copy(input, output, maximum, token).ConfigureAwait(false);
        return output.ToArray();
    }

    public static async Task Copy(Stream input, Stream output, long maximum, CancellationToken token)
    {
        var buffer = new byte[65536];
        long received = 0; int read;
        var clock = Stopwatch.StartNew();
        var limit = TimeSpan.FromMinutes(maximum > 16L * 1024 * 1024 ? 45 : 10);
        while ((read = await input.ReadAsync(buffer, token).ConfigureAwait(false)) != 0)
        {
            received += read;
            if (received > maximum || clock.Elapsed > limit) throw new IOException("O download ultrapassou o limite de tamanho ou tempo.");
            await output.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
        }
    }

    /// <summary>Baixa para um .part na mesma pasta, confere SHA-1/tamanho e só então troca atomicamente.</summary>
    public static async Task Download(string url, string path, string sha1, long? size, IEnumerable<string> hosts, long limit, CancellationToken token)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(sha1, @"\A[0-9a-f]{40}\z") || size is < 0 || size > limit)
            throw new InvalidDataException("Tamanho ou hash inválido nos metadados.");
        token.ThrowIfCancellationRequested();
        if (IO.SafeFs.Valid(path, sha1, size)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = Path.Combine(Path.GetDirectoryName(path)!, ".nerd-" + Guid.NewGuid().ToString("N") + ".part");
        try
        {
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    using (var response = await Send(url, hosts, token).ConfigureAwait(false))
                    await using (var input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false))
                    await using (var file = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                        await Copy(input, file, size ?? limit, token).ConfigureAwait(false);
                    break;
                }
                catch (Exception ex) when (attempt < 3 && !token.IsCancellationRequested && ex is IOException or HttpRequestException or TaskCanceledException)
                {
                    await Task.Delay(500 * attempt, token).ConfigureAwait(false);
                }
            }
            if (!IO.SafeFs.Valid(temp, sha1, size)) throw new IOException("A verificação de integridade falhou em " + Path.GetFileName(path));
            File.Move(temp, path, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
