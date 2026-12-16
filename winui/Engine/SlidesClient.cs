using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Email.Engine;

/// <summary>
/// The presentations engine (DeckCraft's), run as <c>slides-host.exe</c> beside the app: one JSON
/// object per line each way (apps/slides-host), answered in order. Slides come back as files of
/// BGRA pixels in <c>cache</c>.
/// </summary>
public sealed class SlidesClient : IAsyncDisposable
{
    private readonly Process _process;
    private readonly ConcurrentDictionary<long, TaskCompletionSource<JsonNode?>> _waiting = new();
    private readonly SemaphoreSlim _writing = new(1, 1);
    private readonly System.Text.StringBuilder _stderr = new();
    private long _next;

    private SlidesClient(Process process)
    {
        _process = process;
    }

    /// <summary>Starts the engine, writing slide pictures in <paramref name="cache"/>.</summary>
    public static SlidesClient Start(string cache)
    {
        var exe = Path.Combine(AppContext.BaseDirectory, "slides-host.exe");
        if (!File.Exists(exe))
        {
            throw new FileNotFoundException("slides-host.exe is missing beside the app.", exe);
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
        var client = new SlidesClient(process);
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
            w.TrySetException(new EngineException(why.Length > 0 ? why : "The presentations engine stopped."));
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
            throw new EngineException("The presentations engine isn't running.");
        }
        finally
        {
            _writing.Release();
        }
        return await tcs.Task;
    }

    /// <summary>A new presentation with one title slide; answers the view.</summary>
    public Task<JsonNode?> New() => Request(new JsonObject { ["method"] = "new" });

    /// <summary>Opens a .pptx, .potx, .ppsx or .ppt; answers the view (with <c>lostSlides</c>,
    /// the slides that couldn't be read).</summary>
    public Task<JsonNode?> Open(string path) => Request(new JsonObject { ["method"] = "open", ["path"] = path });

    /// <summary>Saves (.pptx) or exports (.pdf) by the file's extension; answers <c>{saved, view}</c>.</summary>
    public Task<JsonNode?> Save(string path) => Request(new JsonObject { ["method"] = "save", ["path"] = path });

    /// <summary>Slide <paramref name="slide"/> drawn at <paramref name="scale"/> pixels per point
    /// (<paramref name="edit"/>: with the empty placeholders' prompts): the file of its pixels,
    /// its width and height.</summary>
    public Task<JsonNode?> Render(int slide, double scale, bool edit) =>
        Request(new JsonObject { ["method"] = "render", ["slide"] = slide, ["scale"] = scale, ["edit"] = edit });

    /// <summary>Pointer events on the current slide, in slide points
    /// (<c>{kind: down|drag|up|doubleclick|contextclick, x, y, shift?, ctrl?, alt?}</c>);
    /// <paramref name="tol"/> is how near a handle counts, in points. Answers the view.</summary>
    public Task<JsonNode?> Pointer(JsonArray events, double tol) =>
        Request(new JsonObject { ["method"] = "pointer", ["events"] = events, ["tol"] = tol });

    /// <summary>A key pressed (<c>Enter</c>, <c>ArrowLeft</c>, <c>Delete</c>…, or a letter with
    /// Ctrl); answers <c>{handled, view}</c>.</summary>
    public Task<JsonNode?> Key(string key, bool shift, bool ctrl, bool alt) =>
        Request(new JsonObject { ["method"] = "key", ["key"] = key, ["shift"] = shift, ["ctrl"] = ctrl, ["alt"] = alt });

    /// <summary>Text typed in the text being edited; answers the view.</summary>
    public Task<JsonNode?> Type(string text) => Request(new JsonObject { ["method"] = "type", ["text"] = text });

    /// <summary>The pointer's tool: <c>select</c>, <c>textBox</c>, or a shape's preset name; answers the view.</summary>
    public Task<JsonNode?> Tool(string tool) => Request(new JsonObject { ["method"] = "tool", ["tool"] = tool });

    /// <summary>The current slide's speaker notes, as plain text; answers the view.</summary>
    public Task<JsonNode?> Notes(string text) => Request(new JsonObject { ["method"] = "notes", ["text"] = text });

    /// <summary>The presentation as it is now: slides, selection, caret, formatting, notes.</summary>
    public Task<JsonNode?> View() => Request(new JsonObject { ["method"] = "view" });

    /// <summary>Runs one of DeckCraft's commands (<c>slide.new</c>, <c>format.bold</c>…); answers
    /// <c>{result, view}</c>.</summary>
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
