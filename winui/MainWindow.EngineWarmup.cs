using System.Text.Json.Nodes;
using Email.Engine;

namespace Email;

/// <summary>
/// The engines of Documenti, Tabelle and Presentazioni started in the background a moment after
/// the window, with their first document already made, so opening the app shows it at once
/// instead of waiting for the engine to start and read the system's fonts.
/// </summary>
public sealed partial class MainWindow
{
    /// <summary>Started ahead; taken (and set to null) by the app that opens first.</summary>
    private Task<(SheetsClient Client, JsonNode? State)>? _sheetsReady;
    private Task<(SlidesClient Client, JsonNode? State)>? _slidesReady;
    private Task<(DocsClient Client, JsonNode? View)>? _docsReady;

    /// <summary>Where Presentazioni and Documenti draw their pages.</summary>
    private static string EngineCache(string app) => System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Email", app);

    /// <summary>After the mail is up: the three engines started one after the other, off the
    /// window's thread (each reads the fonts; at once they'd slow the mail's start down).</summary>
    private void WarmEngines()
    {
        if (_sheetsReady is not null || _slidesReady is not null || _docsReady is not null) { return; }
        var sheets = _sheets is null ? Task.Run(async () => { var c = SheetsClient.Start(); return (c, await c.State()); }) : null;
        var slides = _slides is null ? Task.Run(async () =>
        {
            if (sheets is not null) { try { await sheets; } catch (Exception) { } }
            var c = SlidesClient.Start(EngineCache("presentazioni"));
            return (c, await c.New());
        }) : null;
        var docs = _docs is null ? Task.Run(async () =>
        {
            if (slides is not null) { try { await slides; } catch (Exception) { } }
            var c = DocsClient.Start(EngineCache("documenti"));
            return (c, await c.New(_look.DocPaper, _look.DocFont, _look.DocFontSize));
        }) : null;
        _sheetsReady = sheets;
        _slidesReady = slides;
        _docsReady = docs;
    }

    /// <summary>The engine started ahead, when there is one and it started; null otherwise (then
    /// the app starts its own, as before).</summary>
    private static async Task<T?> TakeReady<T>(Task<T>? ready) where T : struct
    {
        if (ready is null) { return null; }
        try { return await ready; }
        catch (Exception) { return null; }
    }
}
