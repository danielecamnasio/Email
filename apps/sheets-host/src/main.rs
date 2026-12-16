//! GridCraft's spreadsheet engine for the WinUI app: the app starts this program and talks to it
//! in JSON, one object per line, on its stdin and stdout, as `mailcraft-host` does for mail.
//!
//! A request: `{"id": 1, "method": "new" | "open" | "save" | "enter" | "run" | "state" | "grid",
//! ...}`;
//! its answer: `{"id": 1, "ok": …}` or `{"id": 1, "error": "…"}`.
//!
//! The grid isn't drawn here: `grid` hands over the cells of the part of the sheet the window
//! shows (their text as formatted, their look, the sizes of the rows and columns), and the window
//! draws them with its own controls. Every edit goes through GridCraft's commands (`run`).
//!
//! A process of its own rather than a library the app loads: no `unsafe` across a C boundary,
//! and the window outlives anything that goes wrong in here.
#![deny(clippy::unwrap_used, clippy::expect_used, clippy::panic, clippy::unimplemented, clippy::todo, clippy::unreachable)]

mod grid;
mod italian;
mod workbook;

use std::io::{BufRead, Write};

use serde_json::{Value, json};

use workbook::Sheets;

fn main() -> std::process::ExitCode {
    match run() {
        Ok(()) => std::process::ExitCode::SUCCESS,
        Err(e) => {
            let _ = writeln!(std::io::stderr(), "sheets-host: {e}");
            std::process::ExitCode::FAILURE
        }
    }
}

fn run() -> Result<(), String> {
    if let Some(other) = std::env::args().nth(1) {
        return Err(format!("unknown option `{other}`"));
    }
    let mut sheets = Sheets::new();
    let stdin = std::io::stdin();
    let mut out = std::io::stdout().lock();
    for line in stdin.lock().lines() {
        let line = line.map_err(|e| e.to_string())?;
        if line.trim().is_empty() {
            continue;
        }
        let answer = answer(&mut sheets, &line);
        writeln!(out, "{answer}").and_then(|()| out.flush()).map_err(|e| e.to_string())?;
    }
    Ok(())
}

/// The answer to one request line. A panic in the engine is turned into an error for that
/// request: the workbook stays open and the window keeps going.
fn answer(sheets: &mut Sheets, line: &str) -> Value {
    let request: Value = match serde_json::from_str(line) {
        Ok(v) => v,
        Err(e) => return json!({"error": format!("not JSON: {e}")}),
    };
    let id = request.get("id").cloned().unwrap_or(Value::Null);
    let outcome = std::panic::catch_unwind(std::panic::AssertUnwindSafe(|| sheets.handle(&request)));
    match outcome {
        Ok(Ok(ok)) => json!({"id": id, "ok": ok}),
        Ok(Err(e)) => json!({"id": id, "error": e}),
        Err(_) => json!({"id": id, "error": "the spreadsheet engine stopped on this request"}),
    }
}

#[cfg(test)]
mod tests;
