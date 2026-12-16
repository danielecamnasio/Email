using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Email.Engine;

/// <summary>
/// MailCraft's engine, run as <c>deskloft-host.exe</c> beside the app: one JSON object per line
/// each way (apps/mailcraft-host). Requests are answered in order; events (<c>changed</c>,
/// <c>notice</c>) come between answers and are raised on the thread that reads them.
/// </summary>
public sealed class HostClient : IAsyncDisposable
{
    private readonly Process _process;
    private readonly ConcurrentDictionary<long, TaskCompletionSource<JsonNode?>> _waiting = new();
    private readonly SemaphoreSlim _writing = new(1, 1);
    private long _next;

    /// <summary>The engine's session changed by itself (mail came, a sync went on).</summary>
    public event Action? Changed;
    /// <summary>What the status bar says: its text, and whether it's an error.</summary>
    public event Action<string, bool>? Notice;
    /// <summary>Mail that just came: how many, and the first few (key, from, subject, preview).</summary>
    public event Action<int, JsonArray>? NewMail;
    /// <summary>A page to open in the browser (signing in with Google or Microsoft).</summary>
    public event Action<string>? OpenUrl;

    /// <summary>Drive's Nextcloud accounts changed (one added or removed).</summary>
    public event Action? DriveChanged;
    /// <summary>The engine stopped: why, as it said on stderr.</summary>
    public event Action<string>? Exited;

    private readonly System.Text.StringBuilder _stderr = new();

    private HostClient(Process process)
    {
        _process = process;
    }

    /// <summary>Starts the engine on the data folder <paramref name="data"/>.</summary>
    public static HostClient Start(string data, bool sample, IReadOnlyDictionary<string, string>? environment = null)
    {
        var exe = Path.Combine(AppContext.BaseDirectory, "deskloft-host.exe");
        if (!File.Exists(exe))
        {
            throw new FileNotFoundException("deskloft-host.exe manca accanto all'app.", exe);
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
        // The app's registrations with Google and Microsoft, for signing in with them (the
        // engine reads them from these variables).
        foreach (var (name, value) in environment ?? new Dictionary<string, string>())
        {
            if (value.Trim().Length > 0) { info.Environment[name] = value.Trim(); }
        }
        info.ArgumentList.Add("--data");
        info.ArgumentList.Add(data);
        if (sample)
        {
            info.ArgumentList.Add("--sample");
        }
        var process = new Process { StartInfo = info, EnableRaisingEvents = true };
        var client = new HostClient(process);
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
            w.TrySetException(new InvalidOperationException(why.Length > 0 ? why : "The mail engine stopped."));
        }
        _waiting.Clear();
        Exited?.Invoke(why);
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

            if (o["event"]?.GetValue<string>() is { } ev)
            {
                switch (ev)
                {
                    case "changed": Changed?.Invoke(); break;
                    case "newMail":
                        NewMail?.Invoke(o["count"]?.GetValue<int>() ?? 0, o["messages"]?.AsArray() is { } list ? (JsonArray)list.DeepClone() : new JsonArray());
                        break;
                    case "driveChanged": DriveChanged?.Invoke(); break;
                    case "openUrl":
                        if (o["url"]?.GetValue<string>() is { } url) { OpenUrl?.Invoke(url); }
                        break;
                    case "notice":
                        Notice?.Invoke(o["text"]?.GetValue<string>() ?? "", o["error"]?.GetValue<bool>() ?? false);
                        break;
                }
                continue;
            }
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
            throw new EngineException("The mail engine isn't running.");
        }
        finally
        {
            _writing.Release();
        }
        return await tcs.Task;
    }

    /// <summary>The window's state: accounts and folders, the list, the open message.</summary>
    public Task<JsonNode?> State() => Request(new JsonObject { ["method"] = "state" });

    /// <summary>Runs the command <paramref name="command"/> (<c>mail.reply</c>, <c>folder.open</c>…).</summary>
    public Task<JsonNode?> Run(string command, JsonObject? parameters = null) =>
        Request(new JsonObject { ["method"] = "run", ["command"] = command, ["params"] = parameters ?? new JsonObject() });

    /// <summary>One of Drive's requests to Nextcloud (<c>drive.list</c>, <c>drive.upload</c>…; the
    /// host's <c>drive.rs</c> lists them), answered on its own thread so mail never waits for it.</summary>
    public Task<JsonNode?> Drive(string method, JsonObject? parameters = null) =>
        Request(new JsonObject { ["method"] = method, ["params"] = parameters?.DeepClone() ?? new JsonObject() });

    /// <summary>The open message as a page (<c>html.rs</c>): null for one shown as text.</summary>
    public Task<JsonNode?> Html() => Request(new JsonObject { ["method"] = "html" });

    /// <summary>One contact whole (its name's parts, each address and number with its kind…), for its form.</summary>
    public Task<JsonNode?> Contact(string uid) => Request(new JsonObject { ["method"] = "contact", ["uid"] = uid });

    /// <summary>Reads with one of the agents' tools (<c>read_message</c>, <c>list_events</c>…), changing nothing.</summary>
    public Task<JsonNode?> Read(string tool, JsonObject? args = null) =>
        Request(new JsonObject { ["method"] = "read", ["tool"] = tool, ["args"] = args ?? new JsonObject() });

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

/// <summary>An error the engine answered with (a command that couldn't run, bad parameters).</summary>
public sealed class EngineException(string message) : Exception(message);
