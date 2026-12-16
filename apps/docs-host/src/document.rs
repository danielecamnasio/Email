//! One document open in WordCraft's engine, and the requests the window sends about it.
//!
//! The window knows pages, points and keys; everything else is WordCraft's. Coordinates are
//! the page's own, in points from its top-left corner, as WordCraft's layout gives them.

use std::path::{Path, PathBuf};

use serde_json::{Value, json};
use wordcraft_engine::Session;
use wordcraft_engine::doc::{Document, Pos, StoryRef};

/// The largest scale a page is drawn at: 4× is a 300 dpi A4 page, beyond what a screen shows.
const MAX_SCALE: f64 = 4.0;

pub(crate) struct Docs {
    session: Session,
    /// Where page pictures are written, one file per page and request.
    cache: PathBuf,
    /// Counts the pictures written, so a picture the window is still reading is never rewritten.
    drawn: u64,
}

impl Docs {
    pub(crate) fn new(cache: PathBuf) -> Self {
        Docs { session: Session::new(blank()), cache, drawn: 0 }
    }

    pub(crate) fn handle(&mut self, request: &Value) -> Result<Value, String> {
        let method = request.get("method").and_then(Value::as_str).unwrap_or_default();
        match method {
            "new" => {
                self.session = new_session(request);
                Ok(self.view())
            }
            // The user's name for comments and tracked changes, from the app's settings.
            "author" => {
                let name = text(request, "name")?;
                if !name.trim().is_empty() {
                    self.run("file.setAuthor", json!({"name": name.trim()}))?;
                }
                Ok(json!({}))
            }
            "open" => {
                let path = text(request, "path")?;
                let mut session = Session::new(Document::new());
                session.run("file.open", &json!({"path": path})).map_err(|e| e.to_string())?;
                self.session = session;
                Ok(self.view())
            }
            "save" => {
                self.save(request)?;
                Ok(self.view())
            }
            "view" => Ok(self.view()),
            "outline" => Ok(self.outline()),
            "render" => self.render(request),
            "click" => {
                let page = request.get("page").and_then(Value::as_u64).ok_or("`page` is required")?;
                let (x, y) = (number(request, "x")?, number(request, "y")?);
                let extend = request.get("extend").and_then(Value::as_bool).unwrap_or(false);
                self.run("caret.set", json!({"page": page, "x": x, "y": y, "extend": extend}))?;
                match request.get("clicks").and_then(Value::as_u64).unwrap_or(1) {
                    2 => self.run("select.word", json!({}))?,
                    n if n >= 3 => self.run("select.paragraph", json!({}))?,
                    _ => Value::Null,
                };
                Ok(self.view())
            }
            "type" => {
                let t = text(request, "text")?;
                if !t.is_empty() {
                    self.run("text.insert", json!({"text": t}))?;
                }
                Ok(self.view())
            }
            "key" => {
                let key = text(request, "key")?;
                let flag = |name: &str| request.get(name).and_then(Value::as_bool).unwrap_or(false);
                let Some((cmd, params)) = key_command(&key, flag("shift"), flag("ctrl")) else {
                    return Ok(json!({"handled": false, "view": self.view()}));
                };
                let result = self.run(cmd, params)?;
                Ok(json!({"handled": true, "result": result, "view": self.view()}))
            }
            "run" => {
                let cmd = text(request, "cmd")?;
                let params = request.get("params").cloned().unwrap_or_else(|| json!({}));
                let result = self.run(&cmd, params)?;
                Ok(json!({"result": result, "view": self.view()}))
            }
            other => Err(format!("unknown method `{other}`")),
        }
    }

    fn run(&mut self, cmd: &str, params: Value) -> Result<Value, String> {
        self.session.run(cmd, &params).map_err(|e| e.to_string())
    }

    /// Save to `path` (Save As, its format by the name's extension: .docx, .odt, .rtf, .txt,
    /// .md, .html; .pdf exports), or to the file the document came from.
    fn save(&mut self, request: &Value) -> Result<(), String> {
        match request.get("path").and_then(Value::as_str) {
            Some(p) if is_pdf(p) => self.run("file.exportPdf", json!({"path": p})).map(drop),
            Some(p) => self.run("file.saveAs", json!({"path": p})).map(drop),
            None if self.session.path.is_some() => self.run("file.save", json!({})).map(drop),
            None => Err("the document has no file yet: Save As".into()),
        }
    }

    /// What the window shows besides the pictures: the pages' sizes, the caret, the selection,
    /// and the state of the ribbon's buttons.
    pub(crate) fn view(&mut self) -> Value {
        let layout = self.session.layout();
        let pages: Vec<Value> = layout.pages.iter().map(|p| json!({"w": p.w, "h": p.h, "number": p.number})).collect();
        let sel = self.session.sel.clone();
        let hint = self.session.page_hint;
        let caret = layout
            .caret_on(&sel.focus, hint)
            .map(|c| json!({"page": c.page, "x": c.x, "y": c.top, "h": c.height}))
            .unwrap_or(Value::Null);
        let selection: Vec<Value> = if sel.anchor == sel.focus {
            Vec::new()
        } else {
            layout
                .selection_rects(&self.session.doc, &sel.anchor, &sel.focus, hint)
                .into_iter()
                .map(|(page, r)| json!({"page": page, "x": r.x, "y": r.y, "w": r.w, "h": r.h}))
                .collect()
        };
        let format = self.session.run("format.state", &json!({})).unwrap_or(Value::Null);
        let path = self.session.path.as_ref().map(|p| p.to_string_lossy().into_owned());
        let title = self.session.path.as_deref().and_then(Path::file_stem).map(|s| s.to_string_lossy().into_owned());
        json!({
            "pages": pages,
            "caret": caret,
            "selection": selection,
            "format": format,
            "path": path,
            "title": title,
            "dirty": self.session.dirty,
            "canUndo": self.session.can_undo(),
            "canRedo": self.session.can_redo(),
            "words": self.session.word_count(),
            "rev": self.session.rev(),
            "trackChanges": self.session.doc.settings.track_changes,
            "marks": self.session.view.marks,
            // Writing in a header or a footer (or a footnote…): the body shows dimmed.
            "inBody": sel.focus.story == StoryRef::Body,
        })
    }

    /// The body's headings, in order (`Heading1`…`Heading9` and the like): `{level, text, pos}`,
    /// for the navigation pane, at most 1000.
    fn outline(&self) -> Value {
        let doc = &self.session.doc;
        let mut out = Vec::new();
        for path in doc.para_paths(StoryRef::Body) {
            let Some(p) = doc.para(StoryRef::Body, &path) else { continue };
            let level = p.props.style.as_deref().and_then(|st| st.strip_prefix("Heading")).and_then(|n| n.trim().parse::<u8>().ok()).filter(|l| (1..=9).contains(l));
            let Some(level) = level else { continue };
            let text: String = p.plain_text().chars().take(200).collect();
            if text.trim().is_empty() {
                continue;
            }
            let pos = Pos::new(StoryRef::Body, path.clone(), 0);
            out.push(json!({"level": level, "text": text.trim(), "pos": wordcraft_engine::cmd::pos_json(&pos)}));
            if out.len() >= 1000 {
                break;
            }
        }
        json!({"headings": out})
    }

    /// How the pages are drawn: as the session's view says (formatting marks, tracked changes),
    /// the body dimmed while a header or footer is being written.
    fn render_options(&self) -> wordcraft_engine::render::RenderOptions {
        let mut o = wordcraft_engine::render::RenderOptions { baseline_snap: true, ..Default::default() };
        let s = &self.session;
        o.display.marks = s.view.marks;
        o.display.always = s.prefs.marks.clone();
        o.display.placeholders = true;
        o.display.markup = s.view.show_markup;
        o.display.hide_ink = s.view.hide_ink;
        o.display.revisions = s.prefs.markup.clone();
        let body = s.sel.focus.story == StoryRef::Body;
        o.display.dim_header = body;
        o.display.dim_body = !body;
        o
    }

    /// Draw page `page` at `scale` pixels per point into a file of BGRA rows (premultiplied, as
    /// the window's bitmaps take them): `{path, width, height}`.
    fn render(&mut self, request: &Value) -> Result<Value, String> {
        let index = request.get("page").and_then(Value::as_u64).and_then(|p| usize::try_from(p).ok()).ok_or("`page` is required")?;
        let scale = request.get("scale").and_then(Value::as_f64).filter(|s| s.is_finite() && *s > 0.0).unwrap_or(1.0).min(MAX_SCALE);
        let layout = self.session.layout();
        let page = layout.pages.get(index).ok_or("no such page")?;
        let options = self.render_options();
        let picture = wordcraft_engine::render::render_page(&self.session.doc, page, scale as f32, &options);
        let expected = u64::from(picture.width).saturating_mul(u64::from(picture.height)).saturating_mul(4);
        if picture.pixels.len() as u64 != expected || expected == 0 {
            return Err("the page could not be drawn".into());
        }
        let mut bgra = picture.pixels;
        for px in bgra.chunks_exact_mut(4) {
            px.swap(0, 2);
        }
        self.drawn = self.drawn.wrapping_add(1);
        // Two names in turn per page: the window reads one while the next is written.
        let file = self.cache.join(format!("page-{index}-{}.bgra", self.drawn % 2));
        std::fs::write(&file, &bgra).map_err(|e| format!("{}: {e}", file.display()))?;
        Ok(json!({"path": file.to_string_lossy(), "width": picture.width, "height": picture.height}))
    }
}

/// A new document as the app's settings want it (`paper`: A4, A5, A3 or Letter; `font` and
/// `size`: the text's), unchanged and with nothing to undo.
fn new_session(request: &Value) -> Session {
    let paper = request.get("paper").and_then(Value::as_str).unwrap_or("A4");
    let mut session = Session::new(blank_on(paper));
    let mut props = serde_json::Map::new();
    if let Some(font) = request.get("font").and_then(Value::as_str).map(str::trim).filter(|f| !f.is_empty() && f.len() <= 128) {
        props.insert("font".into(), json!(font));
    }
    if let Some(size) = request.get("size").and_then(Value::as_f64).filter(|s| (1.0..=1638.0).contains(s)) {
        props.insert("size".into(), json!(size));
    }
    if !props.is_empty() && session.run("format.setDefault", &json!({"props": props, "scope": "document"})).is_ok() {
        session.reset_history();
        session.dirty = false;
    }
    session
}

/// A new document: A4, as paper is here (WordCraft's own starts on US Letter), with its
/// margins of 2 cm all round.
pub(crate) fn blank() -> Document {
    blank_on("A4")
}

/// A blank document on `paper` (A4, A5, A3, Letter), margins of 2 cm all round.
pub(crate) fn blank_on(paper: &str) -> Document {
    let (w, h) = match paper {
        "A5" => (419.5, 595.3),
        "A3" => (841.9, 1190.6),
        "Letter" => (612.0, 792.0),
        _ => (595.3, 841.9),
    };
    let mut doc = Document::new();
    let s = &mut doc.last_section;
    s.page_w = w;
    s.page_h = h;
    for m in [&mut s.margin_top, &mut s.margin_bottom, &mut s.margin_left, &mut s.margin_right] {
        *m = 56.7;
    }
    doc
}

/// The command a key runs in the text, as Word's keys do; `None` for a key the window keeps.
pub(crate) fn key_command(key: &str, shift: bool, ctrl: bool) -> Option<(&'static str, Value)> {
    let extend = json!({"extend": shift});
    let cmd = match (key, ctrl) {
        ("Left", false) => "caret.left",
        ("Right", false) => "caret.right",
        ("Left", true) => "caret.wordLeft",
        ("Right", true) => "caret.wordRight",
        ("Up", false) => "caret.up",
        ("Down", false) => "caret.down",
        ("Up", true) => "caret.paraUp",
        ("Down", true) => "caret.paraDown",
        ("Home", false) => "caret.home",
        ("End", false) => "caret.end",
        ("Home", true) => "caret.docStart",
        ("End", true) => "caret.docEnd",
        ("PageUp", _) => "caret.pageUp",
        ("PageDown", _) => "caret.pageDown",
        _ => "",
    };
    if !cmd.is_empty() {
        return Some((cmd, extend));
    }
    let plain = |c: &'static str| Some((c, json!({})));
    match (key, ctrl, shift) {
        ("Back", false, _) => plain("text.backspace"),
        ("Back", true, _) => plain("text.deleteWordBack"),
        ("Delete", false, _) => plain("text.delete"),
        ("Delete", true, _) => plain("text.deleteWordForward"),
        ("Enter", false, false) => plain("text.newParagraph"),
        ("Enter", false, true) => plain("text.lineBreak"),
        ("Enter", true, _) => plain("text.pageBreak"),
        ("Tab", false, false) => plain("text.tab"),
        ("Tab", false, true) => plain("text.backTab"),
        ("A", true, _) => plain("select.all"),
        ("C", true, _) => plain("edit.copy"),
        ("X", true, _) => plain("edit.cut"),
        ("Z", true, false) => plain("edit.undo"),
        ("Y", true, _) | ("Z", true, true) => plain("edit.redo"),
        ("B", true, _) => plain("format.bold"),
        ("I", true, _) => plain("format.italic"),
        ("U", true, _) => plain("format.underline"),
        ("E", true, _) => plain("para.alignCenter"),
        ("L", true, false) => plain("para.alignLeft"),
        ("R", true, _) => plain("para.alignRight"),
        ("J", true, _) => plain("para.justify"),
        _ => None,
    }
}

fn is_pdf(path: &str) -> bool {
    Path::new(path).extension().and_then(|e| e.to_str()).is_some_and(|e| e.eq_ignore_ascii_case("pdf"))
}

fn text(request: &Value, name: &str) -> Result<String, String> {
    request.get(name).and_then(Value::as_str).map(str::to_owned).ok_or_else(|| format!("`{name}` is required"))
}

fn number(request: &Value, name: &str) -> Result<f64, String> {
    request.get(name).and_then(Value::as_f64).filter(|v| v.is_finite()).ok_or_else(|| format!("`{name}` is required"))
}
