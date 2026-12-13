use serde_json::{Value, json};

use super::answer;
use crate::document::Editor;

/// A folder of its own under the system's temporary folder.
fn folder(name: &str) -> std::path::PathBuf {
    let dir = std::env::temp_dir().join(format!("docs-host-test-{name}-{}", std::process::id()));
    let _ = std::fs::remove_dir_all(&dir);
    std::fs::create_dir_all(&dir).unwrap();
    dir
}

fn ask(editor: &mut Editor, request: Value) -> Value {
    let a = answer(editor, &request.to_string());
    assert!(a.get("error").is_none(), "{request} -> {a}");
    a["ok"].clone()
}

#[test]
fn typed_text_moves_the_caret_and_dirties_the_document() {
    let dir = folder("type");
    let mut e = Editor::new(dir.join("cache"));
    let before = ask(&mut e, json!({"id": 1, "method": "new"}));
    let after = ask(&mut e, json!({"id": 2, "method": "type", "text": "Buongiorno"}));
    assert_eq!(before["dirty"], false);
    assert_eq!(after["dirty"], true);
    assert!(after["caret"]["x"].as_f64().unwrap() > before["caret"]["x"].as_f64().unwrap());
    assert!(after["revision"].as_u64().unwrap() > before["revision"].as_u64().unwrap());
}

#[test]
fn a_page_is_drawn_as_bgra_rows_of_its_size() {
    let dir = folder("render");
    let mut e = Editor::new(dir.join("cache"));
    ask(&mut e, json!({"id": 1, "method": "type", "text": "Pagina"}));
    let r = ask(&mut e, json!({"id": 2, "method": "render", "page": 0, "scale": 1.0}));
    let bytes = std::fs::read(r["path"].as_str().unwrap()).unwrap();
    let (w, h) = (r["width"].as_u64().unwrap(), r["height"].as_u64().unwrap());
    assert_eq!(bytes.len() as u64, w * h * 4);
}

#[test]
fn a_selection_made_with_a_command_has_rectangles() {
    let dir = folder("select");
    let mut e = Editor::new(dir.join("cache"));
    ask(&mut e, json!({"id": 1, "method": "type", "text": "una parola"}));
    let v = ask(&mut e, json!({"id": 2, "method": "run", "cmd": "select.all"}));
    assert!(!v["view"]["selection"].as_array().unwrap().is_empty());
}

#[test]
fn odt_and_docx_keep_the_text_through_a_save() {
    let dir = folder("save");
    let mut e = Editor::new(dir.join("cache"));
    ask(&mut e, json!({"id": 1, "method": "type", "text": "Testo da tenere"}));
    for name in ["prova.odt", "prova.docx"] {
        let path = dir.join(name);
        ask(&mut e, json!({"id": 2, "method": "save", "path": path}));
        ask(&mut e, json!({"id": 3, "method": "open", "path": path}));
        let all = ask(&mut e, json!({"id": 4, "method": "run", "cmd": "select.all"}));
        assert!(!all["view"]["selection"].as_array().unwrap().is_empty(), "{name}");
        let text = wordcraft_engine::io::save_bytes("t.txt", &wordcraft_engine::io::open_bytes(name, &std::fs::read(&path).unwrap()).unwrap()).unwrap();
        assert!(String::from_utf8_lossy(&text).contains("Testo da tenere"), "{name}");
    }
}

#[test]
fn bad_requests_are_errors_not_crashes() {
    let dir = folder("bad");
    let mut e = Editor::new(dir.join("cache"));
    for line in ["", "garbage", "{}", r#"{"id":1,"method":"render","page":99,"scale":1}"#, r#"{"id":2,"method":"render","page":0,"scale":-1}"#, r#"{"id":3,"method":"click","page":0}"#, r#"{"id":4,"method":"open","path":"/no/such/file.docx"}"#] {
        assert!(answer(&mut e, line).get("error").is_some(), "{line}");
    }
}

#[test]
fn the_view_says_how_the_text_at_the_caret_is_formatted() {
    let dir = folder("format");
    let mut e = Editor::new(dir.join("cache"));
    ask(&mut e, json!({"id": 1, "method": "run", "cmd": "format.bold"}));
    ask(&mut e, json!({"id": 2, "method": "run", "cmd": "format.size", "params": {"size": 14}}));
    let v = ask(&mut e, json!({"id": 3, "method": "type", "text": "Forte"}));
    assert_eq!(v["format"]["bold"], true);
    assert_eq!(v["format"]["size"].as_f64(), Some(14.0));
    assert!(v["format"]["font"].is_string());
    assert_eq!(v["format"]["style"], "Normal");
}
