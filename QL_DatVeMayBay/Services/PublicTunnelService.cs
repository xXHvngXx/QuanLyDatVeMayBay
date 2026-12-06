using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace QL_DatVeMayBay.Services
{
    public interface IPublicTunnelService
    {
        string? PublicBaseUrl { get; }
        string Status { get; }
        string Provider { get; }
        Task<string?> WaitForPublicUrlAsync(TimeSpan timeout, CancellationToken ct = default);
    }

    /// <summary>
    /// Tự động mở đường hầm HTTPS công khai (Cloudflare Quick Tunnel, dự phòng localhost.run)
    /// để mã QR thanh toán có thể quét từ BẤT KỲ điện thoại nào (4G/5G, khác Wi-Fi, gửi ảnh QR từ xa).
    /// </summary>
    public sealed class PublicTunnelService : BackgroundService, IPublicTunnelService
    {
        private readonly IConfiguration _config;
        private readonly IWebHostEnvironment _env;
        private readonly IServer _server;
        private readonly IHostApplicationLifetime _lifetime;
        private readonly ILogger<PublicTunnelService> _logger;

        private readonly object _sync = new();
        private TaskCompletionSource<string?> _readyTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private Process? _activeProcess;

        private static readonly Regex CloudflareUrlRegex = new(@"https://[a-z0-9-]+\.trycloudflare\.com", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        // CHỈ khớp subdomain tunnel thật (*.lhr.life), tuyệt đối không khớp banner https://admin.localhost.run
        private static readonly Regex LocalhostRunUrlRegex = new(@"https://[a-z0-9-]+\.lhr\.life", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public string? PublicBaseUrl { get; private set; }
        public string Status { get; private set; } = "Starting";
        public string Provider { get; private set; } = "Initializing";

        public PublicTunnelService(
            IConfiguration config,
            IWebHostEnvironment env,
            IServer server,
            IHostApplicationLifetime lifetime,
            ILogger<PublicTunnelService> logger)
        {
            _config = config;
            _env = env;
            _server = server;
            _lifetime = lifetime;
            _logger = logger;
        }

        public async Task<string?> WaitForPublicUrlAsync(TimeSpan timeout, CancellationToken ct = default)
        {
            if (!string.IsNullOrWhiteSpace(PublicBaseUrl))
                return PublicBaseUrl;

            var tcsTask = _readyTcs.Task;
            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var delayTask = Task.Delay(timeout, linkedCts.Token);
            var completed = await Task.WhenAny(tcsTask, delayTask);
            if (completed == tcsTask)
            {
                linkedCts.Cancel();
                return await tcsTask;
            }
            return PublicBaseUrl;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            string? configured = _config["App:PublicBaseUrl"];
            if (!string.IsNullOrWhiteSpace(configured))
            {
                SetPublicUrl(configured.Trim().TrimEnd('/'), "Configured", "Configured");
                return;
            }

            if (string.Equals(_config["App:EnableAutoPublicTunnel"], "false", StringComparison.OrdinalIgnoreCase))
            {
                Status = "Disabled";
                Provider = "Local";
                _readyTcs.TrySetResult(null);
                return;
            }

            // Đợi Kestrel bind xong port thực tế
            var startedTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var reg = _lifetime.ApplicationStarted.Register(() => startedTcs.TrySetResult());
            using var stopReg = stoppingToken.Register(() => startedTcs.TrySetCanceled());
            try
            {
                await startedTcs.Task;
            }
            catch (TaskCanceledException)
            {
                return;
            }

            string? localTarget = ResolveLocalTargetUrl();
            if (string.IsNullOrWhiteSpace(localTarget))
            {
                _logger.LogWarning("PublicTunnel: Không xác định được địa chỉ lắng nghe cục bộ của ứng dụng.");
                Status = "Unavailable";
                Provider = "Local";
                _readyTcs.TrySetResult(null);
                return;
            }

            _logger.LogInformation("PublicTunnel: Bắt đầu tạo link công khai HTTPS trỏ tới {Target}", localTarget);

            while (!stoppingToken.IsCancellationRequested)
            {
                bool ok = await TryRunCloudflaredAsync(localTarget, stoppingToken);
                if (stoppingToken.IsCancellationRequested) break;

                if (!ok)
                {
                    await TryRunLocalhostRunAsync(localTarget, stoppingToken);
                }

                if (stoppingToken.IsCancellationRequested) break;

                // Nếu đường hầm bị ngắt đột ngột, đợi 4 giây rồi tự kết nối lại
                PublicBaseUrl = null;
                Status = "Reconnecting";
                await Task.Delay(TimeSpan.FromSeconds(4), stoppingToken);
            }
        }

        private string? ResolveLocalTargetUrl()
        {
            var addresses = _server.Features.Get<IServerAddressesFeature>()?.Addresses;
            if (addresses == null || addresses.Count == 0) return null;

            // Ưu tiên HTTP nội bộ để tránh lỗi self-signed cert khi tunnel forward
            string? httpAddr = addresses.FirstOrDefault(a => a.StartsWith("http://", StringComparison.OrdinalIgnoreCase));
            string chosen = httpAddr ?? addresses.First();

            if (Uri.TryCreate(chosen.Replace("*", "127.0.0.1").Replace("[::]", "127.0.0.1").Replace("0.0.0.0", "127.0.0.1"), UriKind.Absolute, out var uri))
            {
                string host = uri.Host is "localhost" or "127.0.0.1" or "::1" ? "127.0.0.1" : uri.Host;
                return $"{uri.Scheme}://{host}:{uri.Port}";
            }
            return chosen;
        }

        private async Task<bool> TryRunCloudflaredAsync(string localTarget, CancellationToken ct)
        {
            try
            {
                string? exePath = await EnsureCloudflaredBinaryAsync(ct);
                if (string.IsNullOrWhiteSpace(exePath))
                    return false;

                CleanupOrphanedLocalCloudflared(exePath);

                bool isHttpsLocal = localTarget.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
                // Dùng --protocol http2 để chạy ổn định qua TCP/443 trên mọi mạng Wi-Fi/trường học/công ty (kể cả khi UDP QUIC bị chặn)
                string args = $"tunnel --url \"{localTarget}\" --protocol http2 --no-autoupdate" + (isHttpsLocal ? " --no-tls-verify" : "");

                for (int attempt = 1; attempt <= 2 && !ct.IsCancellationRequested; attempt++)
                {
                    bool ok = await RunTunnelProcessAsync(
                        exePath,
                        args,
                        CloudflareUrlRegex,
                        "Cloudflare Tunnel",
                        TimeSpan.FromSeconds(25),
                        ct);
                    if (ok) return true;
                    if (attempt < 2) await Task.Delay(TimeSpan.FromSeconds(2), ct);
                }
                return false;
            }
            catch (OperationCanceledException)
            {
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "PublicTunnel: Cloudflare Tunnel gặp sự cố, sẽ chuyển sang phương án dự phòng.");
                return false;
            }
        }

        private static void CleanupOrphanedLocalCloudflared(string exePath)
        {
            try
            {
                string fullTarget = Path.GetFullPath(exePath);
                foreach (var p in Process.GetProcessesByName("cloudflared"))
                {
                    try
                    {
                        string? pPath = p.MainModule?.FileName;
                        if (!string.IsNullOrWhiteSpace(pPath) &&
                            string.Equals(Path.GetFullPath(pPath), fullTarget, StringComparison.OrdinalIgnoreCase))
                        {
                            p.Kill(entireProcessTree: true);
                        }
                    }
                    catch { }
                    finally { p.Dispose(); }
                }
            }
            catch { }
        }

        private async Task<bool> TryRunLocalhostRunAsync(string localTarget, CancellationToken ct)
        {
            try
            {
                if (!Uri.TryCreate(localTarget, UriKind.Absolute, out var uri))
                    return false;

                string sshExe = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "ssh.exe" : "ssh";
                string nullDevice = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "NUL" : "/dev/null";
                string args = $"-o StrictHostKeyChecking=no -o UserKnownHostsFile={nullDevice} -o ServerAliveInterval=30 -o ExitOnForwardFailure=yes -R 80:127.0.0.1:{uri.Port} nokey@localhost.run";

                return await RunTunnelProcessAsync(
                    sshExe,
                    args,
                    LocalhostRunUrlRegex,
                    "localhost.run",
                    TimeSpan.FromSeconds(20),
                    ct);
            }
            catch (OperationCanceledException)
            {
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "PublicTunnel: localhost.run fallback không khả dụng.");
                Status = "Unavailable";
                Provider = "Local";
                _readyTcs.TrySetResult(null);
                return false;
            }
        }

        private async Task<bool> RunTunnelProcessAsync(
            string fileName,
            string arguments,
            Regex urlRegex,
            string providerName,
            TimeSpan startupTimeout,
            CancellationToken ct)
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            using var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
            var urlFoundTcs = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);

            void HandleLine(string? line)
            {
                if (string.IsNullOrWhiteSpace(line)) return;
                var m = urlRegex.Match(line);
                if (m.Success)
                {
                    string url = m.Value.TrimEnd('/');
                    if (urlFoundTcs.TrySetResult(url))
                    {
                        SetPublicUrl(url, "Ready", providerName);
                        _logger.LogInformation("PublicTunnel ({Provider}) sẵn sàng: {Url}", providerName, url);
                    }
                }
            }

            proc.OutputDataReceived += (_, e) => HandleLine(e.Data);
            proc.ErrorDataReceived += (_, e) => HandleLine(e.Data);

            if (!proc.Start())
                return false;

            lock (_sync)
            {
                _activeProcess = proc;
            }

            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();

            try
            {
                var exitTask = proc.WaitForExitAsync(ct);
                var timeoutTask = Task.Delay(startupTimeout, ct);
                var first = await Task.WhenAny(urlFoundTcs.Task, exitTask, timeoutTask);

                if (first != urlFoundTcs.Task)
                {
                    KillProcessSafe(proc);
                    return false;
                }

                // Giữ tunnel chạy đến khi app tắt hoặc tiến trình thoát
                await exitTask;
                return true;
            }
            finally
            {
                KillProcessSafe(proc);
                lock (_sync)
                {
                    if (ReferenceEquals(_activeProcess, proc))
                        _activeProcess = null;
                }
            }
        }

        private async Task<string?> EnsureCloudflaredBinaryAsync(CancellationToken ct)
        {
            // 1. Kiểm tra đã cài sẵn trong PATH chưa
            string exeName = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "cloudflared.exe" : "cloudflared";
            string? fromPath = FindInPath(exeName);
            if (!string.IsNullOrWhiteSpace(fromPath))
                return fromPath;

            // 2. Kiểm tra trong App_Data/tools/
            string toolsDir = Path.Combine(_env.ContentRootPath, "App_Data", "tools");
            Directory.CreateDirectory(toolsDir);
            string localBin = Path.Combine(toolsDir, exeName);
            if (File.Exists(localBin) && new FileInfo(localBin).Length > 1_000_000)
                return localBin;

            // 3. Tự tải bản chính thức từ GitHub Releases của Cloudflare
            string? downloadUrl = ResolveCloudflaredDownloadUrl();
            if (string.IsNullOrWhiteSpace(downloadUrl))
                return null;

            _logger.LogInformation("PublicTunnel: Đang tải cloudflared tự động từ {Url}...", downloadUrl);
            string tmpFile = localBin + ".downloading";
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(90) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("SkyVNAir-PublicTunnel/1.0");
            using var resp = await http.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!resp.IsSuccessStatusCode)
                return null;

            await using (var fs = new FileStream(tmpFile, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                await resp.Content.CopyToAsync(fs, ct);
            }

            File.Move(tmpFile, localBin, overwrite: true);

            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                try
                {
                    using var chmod = Process.Start("chmod", $"+x \"{localBin}\"");
                    if (chmod != null) await chmod.WaitForExitAsync(ct);
                }
                catch { }
            }

            return localBin;
        }

        private static string? ResolveCloudflaredDownloadUrl()
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                return RuntimeInformation.OSArchitecture == Architecture.X86
                    ? "https://github.com/cloudflare/cloudflared/releases/latest/download/cloudflared-windows-386.exe"
                    : "https://github.com/cloudflare/cloudflared/releases/latest/download/cloudflared-windows-amd64.exe";
            }
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            {
                return RuntimeInformation.OSArchitecture == Architecture.Arm64
                    ? "https://github.com/cloudflare/cloudflared/releases/latest/download/cloudflared-linux-arm64"
                    : "https://github.com/cloudflare/cloudflared/releases/latest/download/cloudflared-linux-amd64";
            }
            return null;
        }

        private static string? FindInPath(string fileName)
        {
            string? pathEnv = Environment.GetEnvironmentVariable("PATH");
            if (string.IsNullOrWhiteSpace(pathEnv)) return null;
            foreach (var dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                try
                {
                    string candidate = Path.Combine(dir.Trim(), fileName);
                    if (File.Exists(candidate))
                        return candidate;
                }
                catch { }
            }
            return null;
        }

        private void SetPublicUrl(string url, string status, string provider)
        {
            PublicBaseUrl = url;
            Status = status;
            Provider = provider;
            _readyTcs.TrySetResult(url);
        }

        private static void KillProcessSafe(Process? proc)
        {
            if (proc == null) return;
            try
            {
                if (!proc.HasExited)
                    proc.Kill(entireProcessTree: true);
            }
            catch { }
        }

        public override void Dispose()
        {
            lock (_sync)
            {
                KillProcessSafe(_activeProcess);
                _activeProcess = null;
            }
            base.Dispose();
        }
    }
}
