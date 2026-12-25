using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;

namespace AccessiblePlex.Services.Ai;

public sealed class LocalAiServerService : IAsyncDisposable
{
    private const string QwenModelUrl = "https://huggingface.co/ggml-org/Qwen2.5-VL-3B-Instruct-GGUF/resolve/main/Qwen2.5-VL-3B-Instruct-Q4_K_M.gguf";
    private const string QwenMmprojUrl = "https://huggingface.co/ggml-org/Qwen2.5-VL-3B-Instruct-GGUF/resolve/main/mmproj-Qwen2.5-VL-3B-Instruct-Q8_0.gguf";

    private readonly HttpClient _httpClient;
    private Process? _process;
    private int _port;
    private string? _loadedPreset;
    private readonly SemaphoreSlim _startLock = new(1, 1);

    public LocalAiServerService(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public bool IsRunning => _process is { HasExited: false } && _port > 0;
    public string EndpointUrl => $"http://127.0.0.1:{_port}/v1/chat/completions";

    public static string UserModelsDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AccessiblePlex", "ai", "models");

    public static string? FindLlamaServerExe()
    {
        var roots = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "tools", "ai", "bin"),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "tools", "ai", "bin")),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AccessiblePlex", "tools", "ai", "bin")
        };

        foreach (var root in roots)
        {
            if (!Directory.Exists(root)) continue;
            var exact = Path.Combine(root, "llama-server.exe");
            if (File.Exists(exact)) return exact;
            var found = Directory.GetFiles(root, "llama-server.exe", SearchOption.AllDirectories).FirstOrDefault();
            if (found is not null) return found;
        }
        return null;
    }

    public static (string? ModelPath, string? MmprojPath) FindModelFiles(string preset)
    {
        var wantQwen = preset.Contains("Qwen", StringComparison.OrdinalIgnoreCase);
        var modelFile = wantQwen ? "Qwen2.5-VL-3B-Instruct-Q4_K_M.gguf" : "SmolVLM2-500M-Video-Instruct-Q8_0.gguf";
        var mmprojFile = wantQwen ? "mmproj-Qwen2.5-VL-3B-Instruct-Q8_0.gguf" : "mmproj-SmolVLM2-500M-Video-Instruct-Q8_0.gguf";

        var dirs = new[]
        {
            UserModelsDirectory,
            Path.Combine(AppContext.BaseDirectory, "tools", "ai", "models"),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "tools", "ai", "models"))
        };

        foreach (var d in dirs)
        {
            var m = Path.Combine(d, modelFile);
            var mm = Path.Combine(d, mmprojFile);
            if (File.Exists(m) && File.Exists(mm))
            {
                return (m, mm);
            }
        }

        // Fall back to bundled SmolVLM2 if Qwen wasn't downloaded yet.
        if (wantQwen)
        {
            return FindModelFiles("SmolVLM2-500M");
        }
        return (null, null);
    }

    public bool IsQwenInstalled
    {
        get
        {
            var m = Path.Combine(UserModelsDirectory, "Qwen2.5-VL-3B-Instruct-Q4_K_M.gguf");
            var mm = Path.Combine(UserModelsDirectory, "mmproj-Qwen2.5-VL-3B-Instruct-Q8_0.gguf");
            return File.Exists(m) && File.Exists(mm);
        }
    }

    public async Task<string?> EnsureStartedAsync(string preset, CancellationToken ct = default)
    {
        await _startLock.WaitAsync(ct);
        try
        {
            if (IsRunning && string.Equals(_loadedPreset, preset, StringComparison.OrdinalIgnoreCase))
            {
                return EndpointUrl;
            }

            Stop();

            var exe = FindLlamaServerExe();
            var (modelPath, mmprojPath) = FindModelFiles(preset);
            if (exe is null || modelPath is null || mmprojPath is null)
            {
                return null;
            }

            // Try GPU/Vulkan acceleration first (-ngl 99), then fall back cleanly to CPU (-ngl 0).
            if (await TryStartProcessAsync(exe, modelPath, mmprojPath, gpuLayers: 99, ct) ||
                await TryStartProcessAsync(exe, modelPath, mmprojPath, gpuLayers: 0, ct))
            {
                _loadedPreset = preset;
                return EndpointUrl;
            }
            return null;
        }
        finally
        {
            _startLock.Release();
        }
    }

    private async Task<bool> TryStartProcessAsync(string exe, string modelPath, string mmprojPath, int gpuLayers, CancellationToken ct)
    {
        _port = FindFreeLoopbackPort();
        var psi = new ProcessStartInfo
        {
            FileName = exe,
            WorkingDirectory = Path.GetDirectoryName(exe) ?? string.Empty,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true
        };
        psi.ArgumentList.Add("-m");
        psi.ArgumentList.Add(modelPath);
        psi.ArgumentList.Add("--mmproj");
        psi.ArgumentList.Add(mmprojPath);
        psi.ArgumentList.Add("--host");
        psi.ArgumentList.Add("127.0.0.1");
        psi.ArgumentList.Add("--port");
        psi.ArgumentList.Add(_port.ToString());
        psi.ArgumentList.Add("-ngl");
        psi.ArgumentList.Add(gpuLayers.ToString());
        psi.ArgumentList.Add("-c");
        psi.ArgumentList.Add("2048");

        _process = Process.Start(psi);
        if (_process is null) return false;

        var healthUrl = $"http://127.0.0.1:{_port}/health";
        var deadline = DateTime.UtcNow.AddSeconds(45);
        while (DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
        {
            if (_process.HasExited)
            {
                Stop();
                return false;
            }
            try
            {
                using var resp = await _httpClient.GetAsync(healthUrl, ct);
                if (resp.IsSuccessStatusCode)
                {
                    return true;
                }
            }
            catch
            {
                // Still warming up model weights.
            }
            await Task.Delay(500, ct);
        }

        Stop();
        return false;
    }

    public async Task DownloadQwenUpgradeAsync(IProgress<double>? progress, CancellationToken ct = default)
    {
        Directory.CreateDirectory(UserModelsDirectory);
        await DownloadFileAsync(QwenModelUrl, Path.Combine(UserModelsDirectory, "Qwen2.5-VL-3B-Instruct-Q4_K_M.gguf"), 0, 75, progress, ct);
        await DownloadFileAsync(QwenMmprojUrl, Path.Combine(UserModelsDirectory, "mmproj-Qwen2.5-VL-3B-Instruct-Q8_0.gguf"), 75, 100, progress, ct);
    }

    private async Task DownloadFileAsync(string url, string dest, double pctStart, double pctEnd, IProgress<double>? progress, CancellationToken ct)
    {
        using var resp = await _httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        resp.EnsureSuccessStatusCode();
        var total = resp.Content.Headers.ContentLength ?? 1;
        await using var src = await resp.Content.ReadAsStreamAsync(ct);
        var temp = dest + ".part";
        await using (var dst = File.Create(temp))
        {
            var buf = new byte[128 * 1024];
            long readTotal = 0;
            int read;
            while ((read = await src.ReadAsync(buf, ct)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, read), ct);
                readTotal += read;
                var frac = Math.Clamp((double)readTotal / total, 0.0, 1.0);
                progress?.Report(pctStart + (pctEnd - pctStart) * frac);
            }
        }
        File.Move(temp, dest, overwrite: true);
    }

    private static int FindFreeLoopbackPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    public void Stop()
    {
        try
        {
            if (_process is { HasExited: false })
            {
                _process.Kill(entireProcessTree: true);
            }
        }
        catch { }
        _process?.Dispose();
        _process = null;
        _port = 0;
        _loadedPreset = null;
    }

    public ValueTask DisposeAsync()
    {
        Stop();
        _startLock.Dispose();
        return ValueTask.CompletedTask;
    }
}
