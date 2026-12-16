use serde_json::{Value, json};

use super::answer;
use super::deck::Deck;

fn deck() -> (Deck, tempdir::Dir) {
    let dir = tempdir::Dir::new();
    let deck = Deck::new(dir.path().join("cache")).unwrap_or_else(|e| panic!("{e}"));
    (deck, dir)
}

fn call(deck: &mut Deck, request: Value) -> Value {
    let a = answer(deck, &request.to_string());
    assert!(a.get("error").is_none(), "{request} → {a}");
    a["ok"].clone()
}

#[test]
fn a_new_presentation_has_one_slide_that_draws() {
    let (mut d, _dir) = deck();
    let view = call(&mut d, json!({"id": 1, "method": "view"}));
    assert_eq!(view["slides"].as_array().map(Vec::len), Some(1));
    assert_eq!(view["width"], json!(960.0));
    let r = call(&mut d, json!({"id": 2, "method": "render", "slide": 0, "scale": 0.5, "edit": true}));
    let (w, h) = (r["width"].as_u64().unwrap_or(0), r["height"].as_u64().unwrap_or(0));
    assert_eq!((w, h), (480, 270));
    let bytes = std::fs::read(r["path"].as_str().unwrap_or_default()).unwrap_or_default();
    assert_eq!(bytes.len() as u64, w * h * 4);
}

#[test]
fn slides_are_added_and_their_keys_change_when_edited() {
    let (mut d, _dir) = deck();
    let v = call(&mut d, json!({"id": 1, "method": "run", "cmd": "slide.new", "params": {"layout": "titleAndContent", "title": "Due"}}));
    let view = &v["view"];
    assert_eq!(view["slides"].as_array().map(Vec::len), Some(2));
    assert_eq!(view["current"], json!(1));
    let before = view["slides"][1]["key"].clone();
    let first = view["slides"][0]["key"].clone();
    let v = call(&mut d, json!({"id": 2, "method": "run", "cmd": "shape.insert", "params": {"preset": "rect", "rect": [100, 100, 200, 100]}}));
    assert_ne!(v["view"]["slides"][1]["key"], before, "the edited slide's picture is drawn again");
    assert_eq!(v["view"]["slides"][0]["key"], first, "the other slide's isn't");
    assert_eq!(v["view"]["shapes"].as_array().map(Vec::len), Some(1), "the new shape is selected");
}

#[test]
fn a_click_selects_a_shape_and_typing_edits_its_text() {
    let (mut d, _dir) = deck();
    call(&mut d, json!({"id": 1, "method": "run", "cmd": "shape.insert", "params": {"preset": "rect", "rect": [100, 100, 200, 100]}}));
    call(&mut d, json!({"id": 2, "method": "run", "cmd": "edit.deselect"}));
    let v = call(&mut d, json!({"id": 3, "method": "pointer", "events": [{"kind": "down", "x": 150, "y": 150}, {"kind": "up", "x": 150, "y": 150}]}));
    assert_eq!(v["shapes"].as_array().map(Vec::len), Some(1));
    let v = call(&mut d, json!({"id": 4, "method": "key", "key": "Enter"}));
    assert_eq!(v["view"]["editing"], json!(true));
    let v = call(&mut d, json!({"id": 5, "method": "type", "text": "Ciao"}));
    assert!(v["caret"].is_object(), "{v}");
    let v = call(&mut d, json!({"id": 6, "method": "run", "cmd": "format.bold", "params": {}}));
    assert!(v["view"]["canUndo"].as_bool().unwrap_or(false));
}

#[test]
fn a_text_box_is_drawn_with_its_tool() {
    let (mut d, _dir) = deck();
    call(&mut d, json!({"id": 1, "method": "run", "cmd": "slide.new", "params": {"layout": "blank"}}));
    let v = call(&mut d, json!({"id": 2, "method": "tool", "tool": "textBox"}));
    assert_eq!(v["tool"], json!("textBox"));
    call(
        &mut d,
        json!({"id": 3, "method": "pointer", "events": [{"kind": "down", "x": 100, "y": 100}, {"kind": "drag", "x": 300, "y": 160}, {"kind": "up", "x": 300, "y": 160}]}),
    );
    let v = call(&mut d, json!({"id": 4, "method": "type", "text": "Nota"}));
    assert_eq!(v["shapes"].as_array().map(Vec::len), Some(1), "{v}");
}

#[test]
fn notes_are_kept_per_slide() {
    let (mut d, _dir) = deck();
    let v = call(&mut d, json!({"id": 1, "method": "notes", "text": "Da dire"}));
    assert_eq!(v["notes"], json!("Da dire"));
    let v = call(&mut d, json!({"id": 2, "method": "run", "cmd": "slide.new"}));
    assert_eq!(v["view"]["notes"], json!(""));
}

#[test]
fn a_presentation_is_saved_as_pptx_and_opens_again() {
    let (mut d, dir) = deck();
    call(&mut d, json!({"id": 1, "method": "run", "cmd": "slide.new", "params": {"title": "Seconda"}}));
    let path = dir.path().join("prova.pptx");
    let p = path.display().to_string();
    call(&mut d, json!({"id": 2, "method": "save", "path": p}));
    let v = call(&mut d, json!({"id": 3, "method": "new"}));
    assert_eq!(v["slides"].as_array().map(Vec::len), Some(1));
    let v = call(&mut d, json!({"id": 4, "method": "open", "path": p}));
    assert_eq!(v["slides"].as_array().map(Vec::len), Some(2));
    assert_eq!(v["lostSlides"], json!(0));
}

#[test]
fn a_file_that_does_not_open_keeps_the_presentation() {
    let (mut d, dir) = deck();
    call(&mut d, json!({"id": 1, "method": "run", "cmd": "slide.new"}));
    let bad = dir.path().join("rotto.pptx");
    std::fs::write(&bad, b"not a zip").unwrap_or_else(|e| panic!("{e}"));
    let a = answer(&mut d, &json!({"id": 2, "method": "open", "path": bad.display().to_string()}).to_string());
    assert!(a["error"].is_string());
    let v = call(&mut d, json!({"id": 3, "method": "view"}));
    assert_eq!(v["slides"].as_array().map(Vec::len), Some(2));
}

#[test]
fn junk_requests_get_errors_not_a_crash() {
    let (mut d, _dir) = deck();
    for line in [
        "nope",
        "{}",
        r#"{"id":1,"method":"render","slide":99,"scale":1}"#,
        r#"{"id":1,"method":"render","slide":0,"scale":-1}"#,
        r#"{"id":1,"method":"pointer","events":[{"kind":"fly","x":0,"y":0}]}"#,
        r#"{"id":1,"method":"run","cmd":"no.such"}"#,
        r#"{"id":1,"method":"tool","tool":"laser"}"#,
        r#"{"id":1,"method":"open","path":"/no/such/file.pptx"}"#,
    ] {
        let a = answer(&mut d, line);
        assert!(a["error"].is_string(), "{line} → {a}");
    }
}

#[test]
fn empty_placeholders_prompt_in_italian_while_editing_only() {
    let (mut d, _dir) = deck();
    let edit = call(&mut d, json!({"id": 1, "method": "render", "slide": 0, "scale": 1, "edit": true}));
    let plain = call(&mut d, json!({"id": 2, "method": "render", "slide": 0, "scale": 1, "edit": false}));
    let read = |r: &Value| std::fs::read(r["path"].as_str().unwrap_or_default()).unwrap_or_default();
    let (edit, plain) = (read(&edit), read(&plain));
    assert_ne!(edit, plain, "the prompts show while editing");
    assert!(plain.iter().all(|b| *b == 255), "an empty slide shows nothing in the show");
    // What the window shows is the slide as it is: the presentation keeps no prompt text.
    let v = call(&mut d, json!({"id": 3, "method": "run", "cmd": "slide.inspect", "params": {}}));
    let text = v["result"].to_string();
    assert!(!text.contains("Fai clic"), "{text}");
    assert!(!text.contains("Click to add"), "{text}");
}

#[test]
fn the_italian_prompt_replaces_the_english_one() {
    use deckcraft_engine::model::PhType;
    let mut s = deckcraft_engine::Session::with_new();
    let doc = match s.doc_mut() {
        Ok(st) => st.doc.clone(),
        Err(e) => panic!("{e}"),
    };
    let masters = crate::prompts::italian_masters(&doc.masters);
    let title = masters
        .iter()
        .flat_map(|m| m.layouts.iter())
        .flat_map(|l| l.shapes.iter())
        .find(|sh| sh.ph.as_ref().is_some_and(|p| p.kind == PhType::CtrTitle || p.kind == PhType::Title));
    let text = title.and_then(|t| t.text.as_ref()).map(|t| t.text()).unwrap_or_default();
    assert_eq!(text, "Fai clic per aggiungere un titolo");
    assert!(title.and_then(|t| t.ph.as_ref()).is_some_and(|p| p.has_custom_prompt));
}

/// A folder of its own for one test, removed after it.
mod tempdir {
    use std::path::{Path, PathBuf};
    use std::sync::atomic::{AtomicU64, Ordering};

    static NEXT: AtomicU64 = AtomicU64::new(0);

    pub struct Dir(PathBuf);

    impl Dir {
        pub fn new() -> Dir {
            let n = NEXT.fetch_add(1, Ordering::Relaxed);
            let p = std::env::temp_dir().join(format!("slides-host-test-{}-{n}", std::process::id()));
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
