//! DeckCraft's presentation engine for the WinUI app: the app starts this program and talks to it
//! in JSON, one object per line, on its stdin and stdout, as `docs-host` does for documents.
//!
//! A request: `{"id": 1, "method": "new" | "open" | "save" | "render" | "pointer" | "key" |
//! "type" | "tool" | "run" | "view", ...}`; its answer: `{"id": 1, "ok": …}` or
//! `{"id": 1, "error": "…"}`.
//!
//! Slides are drawn here (DeckCraft's renderer) and handed over as files of premultiplied BGRA
//! pixels in the cache folder the app names, which the window copies into its bitmaps: a slide
//! is megabytes, too much for a line of JSON.
//!
//! A process of its own rather than a library the app loads: no `unsafe` across a C boundary,
//! and the window outlives anything that goes wrong in here.
#![deny(clippy::unwrap_used, clippy::expect_used, clippy::panic, clippy::unimplemented, clippy::todo, clippy::unreachable)]
#![forbid(unsafe_code)]

mod deck;
mod prompts;

use std::io::{BufRead, Write};
use std::path::PathBuf;

use serde_json::{Value, json};

use deck::Deck;

fn main() -> std::process::ExitCode {
    match run() {
        Ok(()) => std::process::ExitCode::SUCCESS,
        Err(e) => {
            let _ = writeln!(std::io::stderr(), "slides-host: {e}");
            std::process::ExitCode::FAILURE
        }
    }
}

/// `--cache DIR`: where slide pictures are written.
fn cache_dir() -> Result<PathBuf, String> {
    let args: Vec<String> = std::env::args().skip(1).collect();
    let mut cache = None;
    let mut i = 0;
    while let Some(a) = args.get(i) {
        match a.as_str() {
            "--cache" => {
                cache = Some(PathBuf::from(args.get(i + 1).ok_or("--cache needs a folder")?));
                i += 1;
            }
            other => return Err(format!("unknown option `{other}`")),
        }
        i += 1;
    }
    let cache = cache.ok_or("--cache DIR is required")?;
    std::fs::create_dir_all(&cache).map_err(|e| format!("{}: {e}", cache.display()))?;
    Ok(cache)
}

/// The system's fonts, where DeckCraft's own app finds them (the Office font folders too).
fn configure_fonts() {
    use craft::font_catalog::{FontEnv, app, office_font_dirs};
    app::configure(app::AppFonts { dirs: office_font_dirs(&FontEnv::from_process()), ..Default::default() });
}

fn run() -> Result<(), String> {
    configure_fonts();
    let mut deck = Deck::new(cache_dir()?)?;
    let stdin = std::io::stdin();
    let mut out = std::io::stdout().lock();
    for line in stdin.lock().lines() {
        let line = line.map_err(|e| e.to_string())?;
        if line.trim().is_empty() {
            continue;
        }
        let answer = answer(&mut deck, &line);
        writeln!(out, "{answer}").and_then(|()| out.flush()).map_err(|e| e.to_string())?;
    }
    Ok(())
}

/// The answer to one request line. A panic in the engine is turned into an error for that
/// request: the presentation stays open and the window keeps going.
fn answer(deck: &mut Deck, line: &str) -> Value {
    let request: Value = match serde_json::from_str(line) {
        Ok(v) => v,
        Err(e) => return json!({"error": format!("not JSON: {e}")}),
    };
    let id = request.get("id").cloned().unwrap_or(Value::Null);
    let outcome = std::panic::catch_unwind(std::panic::AssertUnwindSafe(|| deck.handle(&request)));
    match outcome {
        Ok(Ok(ok)) => json!({"id": id, "ok": ok}),
        Ok(Err(e)) => json!({"id": id, "error": e}),
        Err(_) => json!({"id": id, "error": "the presentation engine stopped on this request"}),
    }
}

#[cfg(test)]
mod tests;
