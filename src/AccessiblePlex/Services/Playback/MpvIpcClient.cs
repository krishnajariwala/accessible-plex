using System.Collections.Concurrent;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AccessiblePlex.Services.Playback;

public sealed record MpvAudioDevice(string Name, string Description)
{
    public override string ToString() => Description;
}

public sealed class MpvIpcClient : IAsyncDisposable
{
    private readonly string _pipeName;
    private NamedPipeClientStream? _pipe;
    private StreamWriter? _writer;
    private CancellationTokenSource? _readCts;
    private Task? _readTask;
    private int _nextRequestId = 1;
    private readonly ConcurrentDictionary<int, TaskCompletionSource<JsonNode?>> _pending = new();
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    public MpvIpcClient(string pipeName)
    {
        _pipeName = pipeName;
    }

    public event Action<string, JsonNode?>? PropertyChanged;
    public event Action<string>? EndOfFile;
    public event Action? Disconnected;

    public bool IsConnected => _pipe?.IsConnected == true;

    public async Task ConnectAsync(TimeSpan timeout, CancellationToken ct = default)
    {
        _pipe = new NamedPipeClientStream(".", _pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        await _pipe.ConnectAsync((int)timeout.TotalMilliseconds, ct);

        _writer = new StreamWriter(_pipe, new UTF8Encoding(false), leaveOpen: true)
        {
            AutoFlush = true,
            NewLine = "\n"
        };

        _readCts = new CancellationTokenSource();
        _readTask = Task.Run(() => ReadLoopAsync(_readCts.Token));
    }

    public async Task<JsonNode?> SendCommandAsync(object[] commandArgs, CancellationToken ct = default)
    {
        if (_writer is null || !IsConnected)
        {
            return null;
        }

        var reqId = Interlocked.Increment(ref _nextRequestId);
        var tcs = new TaskCompletionSource<JsonNode?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[reqId] = tcs;

        var payload = BuildCommandJson(commandArgs, reqId);

        await _writeLock.WaitAsync(ct);
        try
        {
            await _writer.WriteLineAsync(payload);
        }
        finally
        {
            _writeLock.Release();
        }

        using var reg = ct.Register(() => tcs.TrySetCanceled(ct));
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(5));
        using var timeoutReg = timeoutCts.Token.Register(() => tcs.TrySetResult(null));

        try
        {
            return await tcs.Task;
        }
        finally
        {
            _pending.TryRemove(reqId, out _);
        }
    }

    public Task<JsonNode?> SetPropertyAsync(string name, object value, CancellationToken ct = default)
        => SendCommandAsync(["set_property", name, value], ct);

    public async Task<JsonNode?> GetPropertyAsync(string name, CancellationToken ct = default)
    {
        var resp = await SendCommandAsync(["get_property", name], ct);
        return resp?["data"];
    }

    public Task<JsonNode?> ObservePropertyAsync(int id, string name, CancellationToken ct = default)
        => SendCommandAsync(["observe_property", id, name], ct);

    public static string BuildCommandJson(object[] commandArgs, int requestId)
    {
        var cmdArray = new JsonArray();
        foreach (var arg in commandArgs)
        {
            cmdArray.Add(arg switch
            {
                null => null,
                bool b => JsonValue.Create(b),
                int i => JsonValue.Create(i),
                long l => JsonValue.Create(l),
                double d => JsonValue.Create(d),
                string s => JsonValue.Create(s),
                IEnumerable<string> list => new JsonArray(list.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray()),
                _ => JsonValue.Create(arg.ToString())
            });
        }

        var obj = new JsonObject
        {
            ["command"] = cmdArray,
            ["request_id"] = requestId
        };
        return obj.ToJsonString();
    }

    public static IReadOnlyList<MpvAudioDevice> ParseAudioDeviceList(JsonNode? dataNode)
    {
        var list = new List<MpvAudioDevice>();
        if (dataNode is not JsonArray arr)
        {
            return list;
        }

        foreach (var item in arr)
        {
            var name = item?["name"]?.GetValue<string>();
            var desc = item?["description"]?.GetValue<string>();
            if (!string.IsNullOrWhiteSpace(name))
            {
                list.Add(new MpvAudioDevice(name, string.IsNullOrWhiteSpace(desc) ? name : desc));
            }
        }
        return list;
    }

    private async Task ReadLoopAsync(CancellationToken ct)
    {
        if (_pipe is null) return;
        try
        {
            using var reader = new StreamReader(_pipe, Encoding.UTF8, leaveOpen: true);
            while (!ct.IsCancellationRequested && _pipe.IsConnected)
            {
                var line = await reader.ReadLineAsync(ct);
                if (line is null)
                {
                    break;
                }
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                JsonNode? node;
                try
                {
                    node = JsonNode.Parse(line);
                }
                catch (JsonException)
                {
                    continue;
                }

                if (node is null) continue;

                if (node["request_id"] is JsonValue reqVal && reqVal.TryGetValue<int>(out var reqId))
                {
                    if (_pending.TryRemove(reqId, out var tcs))
                    {
                        tcs.TrySetResult(node);
                    }
                    continue;
                }

                var eventName = node["event"]?.GetValue<string>();
                if (eventName == "property-change")
                {
                    var propName = node["name"]?.GetValue<string>() ?? string.Empty;
                    PropertyChanged?.Invoke(propName, node["data"]);
                }
                else if (eventName == "end-file")
                {
                    var reason = node["reason"]?.GetValue<string>() ?? string.Empty;
                    EndOfFile?.Invoke(reason);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or ObjectDisposedException)
        {
            // Pipe closed cleanly.
        }
        finally
        {
            foreach (var kv in _pending)
            {
                kv.Value.TrySetResult(null);
            }
            _pending.Clear();
            Disconnected?.Invoke();
        }
    }

    public async ValueTask DisposeAsync()
    {
        _readCts?.Cancel();
        if (_readTask is not null)
        {
            try { await _readTask.WaitAsync(TimeSpan.FromMilliseconds(500)); } catch { }
        }
        _readCts?.Dispose();
        _writer?.Dispose();
        if (_pipe is not null)
        {
            await _pipe.DisposeAsync();
        }
        _writeLock.Dispose();
    }
}
