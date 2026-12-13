using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Email.Engine;

/// <summary>
/// The documents engine (WordCraft's), run as <c>docs-host.exe</c> beside the app: one JSON object
/// per line each way (apps/docs-host), answered in order. Pages come back as files of BGRA pixels
/// in <c>cache</c>.
/// </summary>
public sealed class DocsClient : IAsyncDisposable
{
    private readonly Process _process;
    private readonly ConcurrentDictionary<long, TaskCompletionSource<JsonNode?>> _waiting = new();
    private readonly SemaphoreSlim _writing = new(1, 1);
    private readonly System.Text.StringBuilder _stderr = new();
    private long _next;

    private DocsClient(Process process)
    {
        _process = process;
    }

    /// <summary>Starts the engine, writing page pictures in <paramref name="cache"/>.</summary>
    public static DocsClient Start(string cache)
    {
        var exe = Path.Combine(AppContext.BaseDirectory, "docs-host.exe");
        if (!File.Exists(exe))
        {
            throw new FileNotFoundException("docs-host.exe is missing beside the app.", exe);
        }
        var info = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new System.Text.UTF8Encoding(false),
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            StandardErrorEncoding = System.Text.Encoding.UTF8,
        };
        info.ArgumentList.Add("--cache");
        info.ArgumentList.Add(cache);
        var process = new Process { StartInfo = info, EnableRaisingEvents = true };
        var client = new DocsClient(process);
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                lock (client._stderr) { client._stderr.AppendLine(e.Data); }
            }
        };
        process.Exited += (_, _) => client.OnExited();
        process.Start();
        process.BeginErrorReadLine();
        _ = Task.Run(client.ReadLoop);
        return client;
    }

    private void OnExited()
    {
        string why;
        lock (_stderr) { why = _stderr.ToString().Trim(); }
        foreach (var w in _waiting.Values)
        {
            w.TrySetException(new EngineException(why.Length > 0 ? why : "The documents engine stopped."));
        }
        _waiting.Clear();
    }

    private async Task ReadLoop()
    {
        var reader = _process.StandardOutput;
        while (await reader.ReadLineAsync() is { } line)
        {
            JsonNode? node;
            try { node = JsonNode.Parse(line); }
            catch (JsonException) { continue; }
            if (node is not JsonObject o) { continue; }
            if (o["id"] is JsonValue idv && idv.TryGetValue<long>(out var id) && _waiting.TryRemove(id, out var tcs))
            {
                if (o["error"] is { } err)
                {
                    tcs.TrySetException(new EngineException(err.GetValue<string>()));
                }
                else
                {
                    tcs.TrySetResult(o["ok"]?.DeepClone());
                }
            }
        }
    }

    private async Task<JsonNode?> Request(JsonObject request)
    {
        var id = Interlocked.Increment(ref _next);
        request["id"] = id;
        var tcs = new TaskCompletionSource<JsonNode?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _waiting[id] = tcs;
        await _writing.WaitAsync();
        try
        {
            await _process.StandardInput.WriteLineAsync(request.ToJsonString());
            await _process.StandardInput.FlushAsync();
        }
        catch (Exception e) when (e is IOException or InvalidOperationException)
        {
            _waiting.TryRemove(id, out _);
            throw new EngineException("The documents engine isn't running.");
        }
        finally
        {
            _writing.Release();
        }
        return await tcs.Task;
    }

    /// <summary>A new empty document; answers the view (pages, caret, selection, revision).</summary>
    public Task<JsonNode?> New() => Request(new JsonObject { ["method"] = "new" });

    /// <summary>Opens a .docx, .odt, .rtf, .doc…; answers the view.</summary>
    public Task<JsonNode?> Open(string path) => Request(new JsonObject { ["method"] = "open", ["path"] = path });

    /// <summary>Saves in the format of the file's extension.</summary>
    public Task<JsonNode?> Save(string path) => Request(new JsonObject { ["method"] = "save", ["path"] = path });

    /// <summary>Page <paramref name="page"/> drawn at <paramref name="scale"/> pixels per point:
    /// the file of its pixels, its width and height.</summary>
    public Task<JsonNode?> Render(int page, double scale) =>
        Request(new JsonObject { ["method"] = "render", ["page"] = page, ["scale"] = scale });

    /// <summary>A click at <paramref name="x"/>, <paramref name="y"/> points on a page; answers the view.</summary>
    public Task<JsonNode?> Click(int page, double x, double y, bool extend) =>
        Request(new JsonObject { ["method"] = "click", ["page"] = page, ["x"] = x, ["y"] = y, ["extend"] = extend });

    /// <summary>Text typed at the caret; answers the view.</summary>
    public Task<JsonNode?> Type(string text) => Request(new JsonObject { ["method"] = "type", ["text"] = text });

    /// <summary>Runs one of WordCraft's commands (<c>format.bold</c>, <c>caret.left</c>…); answers
    /// <c>{result, view}</c>.</summary>
    public Task<JsonNode?> Run(string command, JsonObject? parameters = null) =>
        Request(new JsonObject { ["method"] = "run", ["cmd"] = command, ["params"] = parameters ?? new JsonObject() });

    public async ValueTask DisposeAsync()
    {
        try
        {
            _process.StandardInput.Close();
            await _process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch (Exception)
        {
            try { _process.Kill(); } catch (Exception) { }
        }
        _process.Dispose();
    }
}
