//! WordCraft's word processor engine for the WinUI app (Documenti): the app starts this program
//! and talks to it in JSON, one object per line, on its stdin and stdout, as `slides-host` does
//! for presentations.
//!
//! A request: `{"id": 1, "method": "new" | "open" | "save" | "view" | "render" | "click" |
//! "type" | "key" | "run", ...}`; its answer: `{"id": 1, "ok": …}` or `{"id": 1, "error": "…"}`.
//!
//! The pages are laid out and drawn here (`render` writes one as a picture); the window shows
//! them, with the caret and the selection the view gives, and sends the clicks and the keys back.
//! Every edit goes through WordCraft's commands.
//!
//! A process of its own rather than a library the app loads: no `unsafe` across a C boundary,
//! and the window outlives anything that goes wrong in here.
#![deny(clippy::unwrap_used, clippy::expect_used, clippy::panic, clippy::unimplemented, clippy::todo, clippy::unreachable)]

mod document;

use std::io::{BufRead, Write};
use std::path::PathBuf;

use serde_json::{Value, json};

use document::Docs;

fn main() -> std::process::ExitCode {
    match run() {
        Ok(()) => std::process::ExitCode::SUCCESS,
        Err(e) => {
            let _ = writeln!(std::io::stderr(), "docs-host: {e}");
            std::process::ExitCode::FAILURE
        }
    }
}

/// `--cache DIR`: where page pictures are written.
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

fn run() -> Result<(), String> {
    let mut docs = Docs::new(cache_dir()?);
    let stdin = std::io::stdin();
    let mut out = std::io::stdout().lock();
    for line in stdin.lock().lines() {
        let line = line.map_err(|e| e.to_string())?;
        if line.trim().is_empty() {
            continue;
        }
        let answer = answer(&mut docs, &line);
        writeln!(out, "{answer}").and_then(|()| out.flush()).map_err(|e| e.to_string())?;
    }
    Ok(())
}

/// The answer to one request line. A panic in the engine is turned into an error for that
/// request: the document stays open and the window keeps going.
fn answer(docs: &mut Docs, line: &str) -> Value {
    let request: Value = match serde_json::from_str(line) {
        Ok(v) => v,
        Err(e) => return json!({"error": format!("not JSON: {e}")}),
    };
    let id = request.get("id").cloned().unwrap_or(Value::Null);
    let outcome = std::panic::catch_unwind(std::panic::AssertUnwindSafe(|| docs.handle(&request)));
    match outcome {
        Ok(Ok(ok)) => json!({"id": id, "ok": ok}),
        Ok(Err(e)) => json!({"id": id, "error": e}),
        Err(_) => json!({"id": id, "error": "the documents engine stopped on this request"}),
    }
}

#[cfg(test)]
mod tests;
