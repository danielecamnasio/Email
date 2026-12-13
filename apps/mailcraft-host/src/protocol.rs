//! The requests the front end sends and how each is answered.

use std::io::Write;

use mailcraft_engine::Session;
use serde_json::{Value, json};

use crate::{italiano, state, text};

/// The longest request line taken: a message with its attachments as a list of bytes fits; one
/// bigger is refused, not read into the session.
const LINE_MAX: usize = 64 * 1024 * 1024;

/// What goes out on stdout: one JSON object per line, never a broken one.
#[derive(Default)]
pub(crate) struct Out;

impl Out {
    pub(crate) fn line(&mut self, v: &Value) {
        let mut stdout = std::io::stdout().lock();
        // A closed pipe means the window is gone: the next read of stdin ends the loop.
        let _ = writeln!(stdout, "{v}");
        let _ = stdout.flush();
    }
    pub(crate) fn event(&mut self, v: Value) {
        self.line(&v);
    }
}

/// The answer to one request line.
pub(crate) fn answer(session: &mut Session, line: &str) -> Value {
    if line.len() > LINE_MAX {
        return json!({"id": Value::Null, "error": "the request is too big"});
    }
    let request: Value = match serde_json::from_str(line) {
        Ok(v) => v,
        Err(e) => return json!({"id": Value::Null, "error": format!("not JSON: {e}")}),
    };
    let id = request.get("id").cloned().unwrap_or(Value::Null);
    let empty = json!({});
    let params = |k: &str| request.get(k).filter(|v| v.is_object()).unwrap_or(&empty);
    let result: Result<Value, String> = match text(&request, "method") {
        // The window's state: accounts and folders, what the list shows, the open message.
        "state" => Ok(state::snapshot(session)),
        // The open message as a page, built from the engine's reading of it (`html.rs`).
        "html" => Ok(crate::html::open_message(session)),
        // A command by id, as the ribbon, shortcuts and the CLI run them.
        "run" => session.run(text(&request, "command"), params("params")).map_err(|e| e.to_string()).map(|mut v| {
            // Why the server can't say or take automatic replies, in Italian.
            if text(&request, "command") == "account.vacation"
                && let Some(e) = v.get("error").and_then(Value::as_str)
            {
                let it = italiano::error(e);
                v["error"] = Value::String(it);
            }
            // The task list's headings (Overdue, Today, Next week…) in Italian.
            if text(&request, "command") == "task.lines"
                && let Some(lines) = v.get_mut("lines").and_then(Value::as_array_mut)
            {
                for line in lines {
                    if let Some(h) = line.get("heading").and_then(Value::as_str) {
                        let it = italiano::t(h);
                        line["heading"] = Value::String(it);
                    }
                }
            }
            v
        }),
        // What agents read (a message's text, the calendar…), changing nothing.
        "read" => session.agent_read(text(&request, "tool"), params("args")).map(|mut v| {
            // A message's date in Italian, as the list writes it.
            if let Some(when) = v.get("when").and_then(Value::as_str) {
                let it = italiano::date(when);
                v["when"] = Value::String(it);
            }
            v
        }),
        "commands" => Ok(session.registry().describe()),
        // One contact whole, for the form that changes it.
        "contact" => crate::state::contact(session, text(&request, "uid")),
        other => Err(format!("no method `{other}`")),
    };
    match result {
        Ok(v) => json!({"id": id, "ok": v}),
        Err(e) => json!({"id": id, "error": italiano::error(&e)}),
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use mailcraft_engine::model::dates::Clock;

    fn sample() -> (Session, std::path::PathBuf) {
        let dir = std::env::temp_dir().join(format!("mailcraft-host-{}-{}", std::process::id(), rand_part()));
        let store = mailcraft_engine::store::Store::open(dir.clone()).expect("a store");
        mailcraft_engine::sample::seed_if_empty(&store, 1_700_000_000).expect("the sample");
        (Session::open(Some(store), Clock::new(1_700_000_000, 0)), dir)
    }

    fn rand_part() -> u128 {
        std::time::SystemTime::now().duration_since(std::time::UNIX_EPOCH).map(|d| d.as_nanos()).unwrap_or(0)
    }

    #[test]
    fn junk_is_answered_not_fatal() {
        let (mut s, dir) = sample();
        for line in [
            "",
            "{",
            "[]",
            "42",
            r#"{"id":1}"#,
            r#"{"id":2,"method":"run","command":"no.such"}"#,
            r#"{"id":3,"method":"run","command":"folder.open","params":7}"#,
        ] {
            let a = answer(&mut s, line);
            assert!(a.get("error").is_some(), "{line}: {a}");
        }
        let _ = std::fs::remove_dir_all(dir);
    }

    #[test]
    fn the_sample_inbox_lists_and_opens() {
        let (mut s, dir) = sample();
        let st = answer(&mut s, r#"{"id":1,"method":"state"}"#);
        assert_eq!(st["id"], 1);
        let rows = st["ok"]["rows"].as_array().cloned().unwrap_or_default();
        assert!(!rows.is_empty(), "{st}");
        assert!(st["ok"]["accounts"][0]["folders"].as_array().is_some_and(|f| !f.is_empty()));
        // The list starts with a heading ("Oggi"): headings are rows with no subject.
        assert!(rows[0]["heading"].is_string(), "{st}");
        let key = rows.iter().find(|r| r["subject"].is_string()).and_then(|r| r["key"].as_str()).unwrap_or_default().to_string();
        let opened = answer(&mut s, &json!({"id": 2, "method": "run", "command": "list.open", "params": {"key": key}}).to_string());
        assert!(opened.get("ok").is_some(), "{opened}");
        let st = answer(&mut s, r#"{"id":3,"method":"state"}"#);
        assert_eq!(st["ok"]["reading"]["key"], key.as_str());
        let read = answer(&mut s, &json!({"id": 4, "method": "read", "tool": "read_message", "args": {"key": key}}).to_string());
        assert!(read["ok"]["subject"].is_string(), "{read}");
        let _ = std::fs::remove_dir_all(dir);
    }

    #[test]
    fn an_html_message_is_a_page_with_nothing_of_the_senders_code() {
        let (mut s, dir) = sample();
        let st = answer(&mut s, r#"{"id":1,"method":"state"}"#);
        let rows = st["ok"]["rows"].as_array().cloned().unwrap_or_default();
        let mut pages = 0;
        for r in rows.iter().filter(|r| r["subject"].is_string()) {
            answer(&mut s, &json!({"id": 2, "method": "run", "command": "list.open", "params": {"key": r["key"]}}).to_string());
            let h = answer(&mut s, r#"{"id":3,"method":"html"}"#);
            let Some(page) = h["ok"]["html"].as_str() else { continue };
            pages += 1;
            assert_eq!(h["ok"]["key"], r["key"]);
            let lower = page.to_ascii_lowercase();
            // Links stay (a click opens them in the browser); nothing loads from the network.
            let body = lower.split("<body>").nth(1).unwrap_or_default();
            for banned in ["<script", "<iframe", "<form", "<object", "<embed", "<link", "<style", " onload", " onerror", "src=\"http", "url("] {
                assert!(!body.contains(banned), "{banned} in {page}");
            }
            assert!(page.contains("default-src 'none'"));
        }
        assert!(pages > 0, "the sample has an HTML message");
        let _ = std::fs::remove_dir_all(dir);
    }

    #[test]
    fn a_contact_comes_whole_for_its_form() {
        let (mut s, dir) = sample();
        let list = answer(&mut s, r#"{"id":1,"method":"run","command":"contact.list","params":{}}"#);
        let uid = list["ok"][0]["uid"].as_str().unwrap_or_default().to_string();
        assert!(!uid.is_empty(), "the sample has people");
        let c = answer(&mut s, &json!({"id": 2, "method": "contact", "uid": uid}).to_string());
        assert_eq!(c["ok"]["uid"], uid.as_str());
        assert!(c["ok"]["emails"].is_array() && c["ok"]["addresses"].is_array());
        assert!(answer(&mut s, r#"{"id":3,"method":"contact","uid":"nobody"}"#)["error"].is_string());
        let _ = std::fs::remove_dir_all(dir);
    }

    #[test]
    fn a_reply_is_written_through_the_state() {
        let (mut s, dir) = sample();
        let st = answer(&mut s, r#"{"id":1,"method":"state"}"#);
        let rows = st["ok"]["rows"].as_array().cloned().unwrap_or_default();
        let key = rows.iter().find(|r| r["subject"].is_string()).and_then(|r| r["key"].as_str()).unwrap_or_default().to_string();
        answer(&mut s, &json!({"id": 2, "method": "run", "command": "list.open", "params": {"key": key}}).to_string());
        let r = answer(&mut s, r#"{"id":3,"method":"run","command":"mail.reply"}"#);
        assert!(r.get("ok").is_some(), "{r}");
        let up = answer(&mut s, r#"{"id":4,"method":"run","command":"compose.update","params":{"body":"Grazie!"}}"#);
        assert!(up.get("ok").is_some(), "{up}");
        let st = answer(&mut s, r#"{"id":5,"method":"state"}"#);
        let c = &st["ok"]["compose"];
        assert_eq!(c["mode"], "reply", "{c}");
        assert!(c["to"].as_str().is_some_and(|t| !t.is_empty()), "{c}");
        assert!(c["body"].as_str().is_some_and(|b| b.starts_with("Grazie!")), "{c}");
        let _ = std::fs::remove_dir_all(dir);
    }
}
