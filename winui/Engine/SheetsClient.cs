using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Email.Engine;

/// <summary>
/// The spreadsheet engine (GridCraft's), run as <c>sheets-host.exe</c> beside the app: one JSON
/// object per line each way (apps/sheets-host), answered in order. The grid comes back as the
/// cells of the part of the sheet on screen, which the window draws.
/// </summary>
public sealed class SheetsClient : IAsyncDisposable
{
    private readonly Process _process;
    private readonly ConcurrentDictionary<long, TaskCompletionSource<JsonNode?>> _waiting = new();
    private readonly SemaphoreSlim _writing = new(1, 1);
    private readonly System.Text.StringBuilder _stderr = new();
    private long _next;

    private SheetsClient(Process process)
    {
        _process = process;
    }

    /// <summary>Starts the engine, with a new empty workbook.</summary>
    public static SheetsClient Start()
    {
        var exe = Path.Combine(AppContext.BaseDirectory, "sheets-host.exe");
        if (!File.Exists(exe))
        {
            throw new FileNotFoundException("sheets-host.exe manca accanto all'app.", exe);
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
        var process = new Process { StartInfo = info, EnableRaisingEvents = true };
        var client = new SheetsClient(process);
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
            w.TrySetException(new EngineException(why.Length > 0 ? why : "Il motore dei fogli si è fermato."));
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
            throw new EngineException("Il motore dei fogli non è in funzione.");
        }
        finally
        {
            _writing.Release();
        }
        return await tcs.Task;
    }

    /// <summary>A new empty workbook; answers the state (sheets, selection, formula bar, revision).</summary>
    public Task<JsonNode?> New() => Request(new JsonObject { ["method"] = "new" });

    /// <summary>Opens a .xlsx, .xls, .ods, .csv…; answers the state.</summary>
    public Task<JsonNode?> Open(string path) => Request(new JsonObject { ["method"] = "open", ["path"] = path });

    /// <summary>Saves in the format of the file's extension (.xlsx, .csv, .pdf); answers <c>{result, state}</c>.</summary>
    public Task<JsonNode?> Save(string path) => Request(new JsonObject { ["method"] = "save", ["path"] = path });

    /// <summary>What was typed in a cell (the active one when <paramref name="cell"/> is null),
    /// read the Italian way; answers the state.</summary>
    public Task<JsonNode?> Enter(string input, string? cell = null)
    {
        var request = new JsonObject { ["method"] = "enter", ["input"] = input };
        if (cell is not null) { request["cell"] = cell; }
        return Request(request);
    }

    /// <summary>Everything around the grid: the sheets, the selection, the formula bar, the
    /// formatting at the active cell, the status bar's sums.</summary>
    public Task<JsonNode?> State() => Request(new JsonObject { ["method"] = "state" });

    /// <summary>The cells from row <paramref name="top"/> and column <paramref name="left"/> (after
    /// the frozen ones), <paramref name="rows"/> by <paramref name="cols"/>.</summary>
    public Task<JsonNode?> Grid(int top, int left, int rows, int cols) =>
        Request(new JsonObject { ["method"] = "grid", ["top"] = top, ["left"] = left, ["rows"] = rows, ["cols"] = cols });

    /// <summary>Runs one of GridCraft's commands (<c>home.bold</c>, <c>selection.move</c>…); answers
    /// <c>{result, state}</c>.</summary>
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
