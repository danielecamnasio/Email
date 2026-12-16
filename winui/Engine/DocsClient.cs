using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Email.Engine;

/// <summary>
/// The word processor (WordCraft's engine), run as <c>docs-host.exe</c> beside the app: one JSON
/// object per line each way (apps/docs-host), answered in order. Pages come back as files of
/// BGRA pixels in <c>cache</c>; coordinates are the page's, in points from its top-left corner.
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

    /// <summary>A new, blank document on <paramref name="paper"/> (A4, A5, A3, Letter), its text in
    /// <paramref name="font"/> at <paramref name="size"/> points when given; answers the view.</summary>
    public Task<JsonNode?> New(string paper = "A4", string? font = null, double? size = null)
    {
        var r = new JsonObject { ["method"] = "new", ["paper"] = paper };
        if (!string.IsNullOrWhiteSpace(font)) { r["font"] = font; }
        if (size is double s) { r["size"] = s; }
        return Request(r);
    }

    /// <summary>Whose name comments and tracked changes carry.</summary>
    public Task<JsonNode?> Author(string name) => Request(new JsonObject { ["method"] = "author", ["name"] = name });

    /// <summary>Opens a .docx, .doc, .odt, .rtf, .txt, .md or .html; answers the view.</summary>
    public Task<JsonNode?> Open(string path) => Request(new JsonObject { ["method"] = "open", ["path"] = path });

    /// <summary>Saves by the file's extension (.pdf exports), or, with no path, to the file it
    /// came from; answers the view.</summary>
    public Task<JsonNode?> Save(string? path)
    {
        var r = new JsonObject { ["method"] = "save" };
        if (path is not null) { r["path"] = path; }
        return Request(r);
    }

    /// <summary>Page <paramref name="page"/> drawn at <paramref name="scale"/> pixels per point:
    /// <c>{path, width, height}</c>.</summary>
    public Task<JsonNode?> Render(int page, double scale) =>
        Request(new JsonObject { ["method"] = "render", ["page"] = page, ["scale"] = scale });

    /// <summary>A click at (<paramref name="x"/>, <paramref name="y"/>) on page
    /// <paramref name="page"/>; <paramref name="extend"/> grows the selection there, two clicks pick
    /// the word, three the paragraph. Answers the view.</summary>
    public Task<JsonNode?> Click(int page, double x, double y, bool extend, int clicks = 1) =>
        Request(new JsonObject { ["method"] = "click", ["page"] = page, ["x"] = x, ["y"] = y, ["extend"] = extend, ["clicks"] = clicks });

    /// <summary>A key (<c>Left</c>, <c>Enter</c>, <c>Back</c>, or a letter with Ctrl): answers
    /// <c>{handled, result, view}</c>.</summary>
    public Task<JsonNode?> Key(string key, bool shift, bool ctrl) =>
        Request(new JsonObject { ["method"] = "key", ["key"] = key, ["shift"] = shift, ["ctrl"] = ctrl });

    /// <summary>Text typed at the caret; answers the view.</summary>
    public Task<JsonNode?> Type(string text) => Request(new JsonObject { ["method"] = "type", ["text"] = text });

    /// <summary>The body's headings: <c>{headings: [{level, text, pos}]}</c>.</summary>
    public Task<JsonNode?> Outline() => Request(new JsonObject { ["method"] = "outline" });

    /// <summary>The document as it is now: pages, caret, selection, formatting.</summary>
    public Task<JsonNode?> View() => Request(new JsonObject { ["method"] = "view" });

    /// <summary>Runs one of WordCraft's commands (<c>format.bold</c>, <c>para.heading1</c>…);
    /// answers <c>{result, view}</c>.</summary>
    public Task<JsonNode?> Run(string command, JsonObject? parameters = null) =>
        Request(new JsonObject { ["method"] = "run", ["cmd"] = command, ["params"] = parameters?.DeepClone() ?? new JsonObject() });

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
