use serde_json::{Value, json};

use super::answer;
use super::document::{Docs, key_command};

fn docs() -> (Docs, tempdir::Dir) {
    let dir = tempdir::Dir::new();
    let cache = dir.path().join("cache");
    std::fs::create_dir_all(&cache).unwrap_or_else(|e| panic!("{e}"));
    (Docs::new(cache), dir)
}

fn call(docs: &mut Docs, request: Value) -> Value {
    let a = answer(docs, &request.to_string());
    assert!(a.get("error").is_none(), "{request} → {a}");
    a["ok"].clone()
}

#[test]
fn a_new_document_has_one_page_that_draws() {
    let (mut d, _dir) = docs();
    let view = call(&mut d, json!({"id": 1, "method": "new"}));
    assert_eq!(view["pages"].as_array().map(Vec::len), Some(1));
    assert!(view["caret"]["h"].as_f64().unwrap_or(0.0) > 0.0, "{view}");
    let r = call(&mut d, json!({"id": 2, "method": "render", "page": 0, "scale": 0.5}));
    let (w, h) = (r["width"].as_u64().unwrap_or(0), r["height"].as_u64().unwrap_or(0));
    assert!(w > 100 && h > w, "{r}");
    let bytes = std::fs::read(r["path"].as_str().unwrap_or_default()).unwrap_or_default();
    assert_eq!(bytes.len() as u64, w * h * 4);
}

#[test]
fn typing_keys_and_undo_change_the_text() {
    let (mut d, _dir) = docs();
    call(&mut d, json!({"id": 1, "method": "type", "text": "Ciao mondo"}));
    let v = call(&mut d, json!({"id": 2, "method": "view"}));
    assert_eq!(v["words"], json!(2));
    assert_eq!(v["dirty"], json!(true));
    let k = call(&mut d, json!({"id": 3, "method": "key", "key": "Left", "shift": true, "ctrl": true}));
    assert_eq!(k["handled"], json!(true));
    assert!(!k["view"]["selection"].as_array().map(Vec::is_empty).unwrap_or(true), "{k}");
    let b = call(&mut d, json!({"id": 4, "method": "key", "key": "B", "ctrl": true}));
    assert_eq!(b["view"]["format"]["bold"], json!(true), "{b}");
    call(&mut d, json!({"id": 5, "method": "key", "key": "Enter"}));
    let u = call(&mut d, json!({"id": 6, "method": "key", "key": "Z", "ctrl": true}));
    assert_eq!(u["view"]["canRedo"], json!(true));
}

#[test]
fn a_click_on_the_page_puts_the_caret_there() {
    let (mut d, _dir) = docs();
    call(&mut d, json!({"id": 1, "method": "type", "text": "Una riga di prova"}));
    let at_end = call(&mut d, json!({"id": 2, "method": "view"}))["caret"].clone();
    let x = at_end["x"].as_f64().unwrap_or(0.0);
    let y = at_end["y"].as_f64().unwrap_or(0.0) + 2.0;
    let v = call(&mut d, json!({"id": 3, "method": "click", "page": 0, "x": 0.0, "y": y}));
    assert!(v["caret"]["x"].as_f64().unwrap_or(x) < x, "{v}");
}

#[test]
fn documents_are_saved_and_opened_again() {
    let (mut d, dir) = docs();
    call(&mut d, json!({"id": 1, "method": "type", "text": "Salvato su disco"}));
    for ext in ["docx", "odt", "txt"] {
        let path = dir.path().join(format!("prova.{ext}"));
        let saved = call(&mut d, json!({"id": 2, "method": "save", "path": path}));
        assert_eq!(saved["title"], json!("prova"));
        let (mut e, _other) = docs();
        let opened = call(&mut e, json!({"id": 3, "method": "open", "path": path}));
        assert_eq!(opened["words"], json!(3), "{ext}: {opened}");
    }
    let pdf = dir.path().join("prova.pdf");
    call(&mut d, json!({"id": 4, "method": "save", "path": pdf}));
    assert!(std::fs::read(&pdf).map(|b| b.starts_with(b"%PDF")).unwrap_or(false));
}

#[test]
fn bad_requests_are_errors_not_crashes() {
    let (mut d, _dir) = docs();
    for r in [
        json!({"id": 1, "method": "render", "page": 99}),
        json!({"id": 2, "method": "open", "path": "/non/esiste.docx"}),
        json!({"id": 3, "method": "run", "cmd": "nessuno.comando"}),
        json!({"id": 4, "method": "click", "page": 7, "x": 1, "y": 1}),
        json!({"id": 5, "method": "boh"}),
        json!({"id": 6, "method": "save"}),
    ] {
        assert!(answer(&mut d, &r.to_string()).get("error").is_some(), "{r}");
    }
    assert!(answer(&mut d, "non json").get("error").is_some());
    let k = call(&mut d, json!({"id": 7, "method": "key", "key": "F13"}));
    assert_eq!(k["handled"], json!(false));
}

#[test]
fn headings_are_listed_and_the_caret_goes_to_one() {
    let (mut d, _dir) = docs();
    call(&mut d, json!({"id": 1, "method": "type", "text": "Introduzione"}));
    call(&mut d, json!({"id": 2, "method": "run", "cmd": "para.heading1"}));
    call(&mut d, json!({"id": 3, "method": "key", "key": "End"}));
    call(&mut d, json!({"id": 4, "method": "key", "key": "Enter"}));
    call(&mut d, json!({"id": 5, "method": "type", "text": "Testo"}));
    let o = call(&mut d, json!({"id": 6, "method": "outline"}));
    let heads = o["headings"].as_array().cloned().unwrap_or_default();
    assert_eq!(heads.len(), 1, "{o}");
    assert_eq!(heads[0]["text"], json!("Introduzione"));
    let before = call(&mut d, json!({"id": 7, "method": "view"}))["caret"]["y"].as_f64().unwrap_or(0.0);
    let after = call(&mut d, json!({"id": 8, "method": "run", "cmd": "caret.set", "params": {"pos": heads[0]["pos"]}}));
    assert!(after["view"]["caret"]["y"].as_f64().unwrap_or(before) < before, "{after}");
}

#[test]
fn a_header_is_written_with_the_body_dimmed_and_closed_again() {
    let (mut d, _dir) = docs();
    let v = call(&mut d, json!({"id": 1, "method": "run", "cmd": "insert.editHeader", "params": {"page": 0}}));
    assert_eq!(v["view"]["inBody"], json!(false), "{v}");
    call(&mut d, json!({"id": 2, "method": "type", "text": "Intestazione"}));
    call(&mut d, json!({"id": 3, "method": "render", "page": 0, "scale": 0.3}));
    let v = call(&mut d, json!({"id": 4, "method": "run", "cmd": "insert.closeHeader"}));
    assert_eq!(v["view"]["inBody"], json!(true), "{v}");
}

#[test]
fn track_changes_is_said_in_the_view() {
    let (mut d, _dir) = docs();
    let v = call(&mut d, json!({"id": 1, "method": "run", "cmd": "review.trackChanges"}));
    assert_eq!(v["view"]["trackChanges"], json!(true));
}

#[test]
fn a_new_document_takes_the_settings_paper_and_font_unchanged() {
    let (mut d, _dir) = docs();
    let v = call(&mut d, json!({"id": 1, "method": "new", "paper": "Letter", "font": "Georgia", "size": 13}));
    assert!((v["pages"][0]["w"].as_f64().unwrap_or(0.0) - 612.0).abs() < 1.0, "{v}");
    assert_eq!(v["format"]["font"], json!("Georgia"));
    assert_eq!(v["dirty"], json!(false));
    assert_eq!(v["canUndo"], json!(false));
}

#[test]
fn keys_map_to_the_commands_word_uses() {
    assert_eq!(key_command("Left", true, false).map(|c| c.0), Some("caret.left"));
    assert_eq!(key_command("Home", false, true).map(|c| c.0), Some("caret.docStart"));
    assert_eq!(key_command("Enter", true, false).map(|c| c.0), Some("text.lineBreak"));
    assert_eq!(key_command("Z", true, true).map(|c| c.0), Some("edit.redo"));
    assert!(key_command("Q", false, false).is_none());
}

mod tempdir {
    use std::path::{Path, PathBuf};
    use std::sync::atomic::{AtomicU64, Ordering};

    static NEXT: AtomicU64 = AtomicU64::new(0);

    pub struct Dir(PathBuf);

    impl Dir {
        pub fn new() -> Dir {
            let n = NEXT.fetch_add(1, Ordering::Relaxed);
            let p = std::env::temp_dir().join(format!("docs-host-test-{}-{n}", std::process::id()));
            let _ = std::fs::remove_dir_all(&p);
            std::fs::create_dir_all(&p).unwrap_or_else(|e| panic!("{e}"));
            Dir(p)
        }
        pub fn path(&self) -> &Path {
            &self.0
        }
    }

    impl Drop for Dir {
        fn drop(&mut self) {
            let _ = std::fs::remove_dir_all(&self.0);
        }
    }
}
