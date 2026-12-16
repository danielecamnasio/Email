//! The open presentation: DeckCraft's editing session, its slides as pictures, and what the
//! window draws over them (the selected shapes' boxes, the text caret), in slide points.

use std::path::{Path, PathBuf};
use std::sync::Arc;
use std::time::Instant;

use deckcraft_engine::render::RenderOpts;

use crate::prompts;
use deckcraft_engine::{Mods, PointerEvent, PointerKind, Session, ToolKind};
use serde_json::{Value, json};

/// The largest slide picture asked for, in pixels per point (6 is 432 dpi, a 4K screen and more).
const MAX_SCALE: f64 = 6.0;

/// Pictures kept in the cache folder per kind before names are used again.
const PICTURE_NAMES: u64 = 256;

pub struct Deck {
    session: Session,
    cache: PathBuf,
    /// Pictures written, so each file gets a name of its own and the window never reads one while
    /// it is being written over.
    drawn: u64,
    /// The masters with Italian prompts, and the masters they were made from (by address).
    italian: Option<(Vec<usize>, Vec<Arc<deckcraft_engine::model::Master>>)>,
}

impl Deck {
    pub fn new(cache: PathBuf) -> Result<Deck, String> {
        let mut session = Session::new();
        session.execute("file.new", &json!({})).map_err(|e| e.to_string())?;
        session.ui_requests.clear();
        Ok(Deck { session, cache, drawn: 0, italian: None })
    }

    pub fn handle(&mut self, request: &Value) -> Result<Value, String> {
        let method = request.get("method").and_then(Value::as_str).ok_or("no method")?;
        let result = match method {
            "new" => self.replace(|s| s.execute("file.new", &json!({}))).map(|()| self.view()),
            "open" => {
                let path = text(request, "path")?.to_string();
                self.open(&path)
            }
            "save" => {
                let path = text(request, "path")?;
                self.save(path)
            }
            "render" => self.render(request),
            "pointer" => self.pointer(request),
            "key" => {
                let key = text(request, "key")?;
                let r = self.session.key(key, mods(request)).map_err(|e| e.to_string())?;
                let handled = r.get("handled").and_then(Value::as_bool).unwrap_or(false);
                Ok(json!({"handled": handled, "view": self.view()}))
            }
            "type" => {
                let t = text(request, "text")?;
                self.session.execute("text.insert", &json!({"text": t})).map_err(|e| e.to_string())?;
                Ok(self.view())
            }
            "tool" => {
                let name = text(request, "tool")?;
                let preset = request.get("preset").and_then(Value::as_str);
                let kind = tool_kind(name, preset).ok_or_else(|| format!("unknown tool `{name}`"))?;
                self.session.set_tool(kind);
                Ok(self.view())
            }
            "notes" => {
                let t = text(request, "text")?;
                let mut params = json!({"text": t, "coalesce": true});
                if let Some(i) = request.get("slide").and_then(Value::as_u64) {
                    params["index"] = json!(i);
                }
                self.session.execute("slide.notes", &params).map_err(|e| e.to_string())?;
                Ok(self.view())
            }
            "run" => {
                let id = text(request, "cmd")?;
                let params = request.get("params").cloned().unwrap_or_else(|| json!({}));
                let result = self.session.execute(id, &params).map_err(|e| e.to_string())?;
                Ok(json!({"result": result, "view": self.view()}))
            }
            "view" => Ok(self.view()),
            other => Err(format!("unknown method `{other}`")),
        };
        // Dialogs and other window requests the engine leaves for its own app: this window asks
        // for what it needs itself, so they are dropped rather than piling up.
        self.session.ui_requests.clear();
        result
    }

    /// A new session with `start` run in it, kept only if that worked: a file that doesn't open
    /// leaves the presentation that was open.
    fn replace(&mut self, start: impl FnOnce(&mut Session) -> deckcraft_engine::Result<Value>) -> Result<(), String> {
        let mut session = Session::new();
        start(&mut session).map_err(|e| e.to_string())?;
        session.ui_requests.clear();
        self.session = session;
        Ok(())
    }

    fn open(&mut self, path: &str) -> Result<Value, String> {
        let mut opened = Value::Null;
        self.replace(|s| {
            let r = s.execute("file.open", &json!({"path": path}));
            if let Ok(v) = &r {
                opened = v.clone();
            }
            r
        })?;
        let count = |key: &str| opened.get(key).and_then(Value::as_array).map_or(0, Vec::len);
        let mut view = self.view();
        view["lostSlides"] = json!(count("lostSlides"));
        view["damagedMedia"] = json!(count("damagedMedia"));
        Ok(view)
    }

    fn save(&mut self, path: &str) -> Result<Value, String> {
        let lower = path.to_ascii_lowercase();
        let mut params = json!({"path": path});
        if lower.ends_with(".pptx") || lower.ends_with(".potx") || lower.ends_with(".ppsx") {
            params["format"] = json!("pptx");
        }
        if lower.ends_with(".pdf") || lower.ends_with(".png") || lower.ends_with(".jpg") {
            self.session.execute("file.export", &params).map_err(|e| e.to_string())?;
        } else {
            self.session.execute("file.saveAs", &params).map_err(|e| e.to_string())?;
        }
        Ok(json!({"saved": path, "view": self.view()}))
    }

    /// Pointer events on the current slide, in slide points: the active tool's mouse path, so a
    /// click selects, a drag moves or resizes, a double click edits text, and with a shape or text
    /// box tool a drag draws one.
    fn pointer(&mut self, request: &Value) -> Result<Value, String> {
        let events = request.get("events").and_then(Value::as_array).ok_or("`events` is missing")?;
        let tol = request.get("tol").and_then(Value::as_f64).filter(|t| t.is_finite() && *t > 0.0).unwrap_or(3.0);
        for e in events {
            let kind = pointer_kind(text(e, "kind")?).ok_or("unknown pointer kind")?;
            let x = number(e, "x")?;
            let y = number(e, "y")?;
            let ev = PointerEvent { kind, x, y, mods: mods(e), tol, pressure: None };
            self.session.pointer(ev).map_err(|e| e.to_string())?;
        }
        Ok(self.view())
    }

    /// The presentation as the window shows it: its slides (each with a key that changes when
    /// the slide's picture may have), the current one, its size, the selected shapes' boxes, the
    /// caret while text is edited, the formatting there and the current slide's notes.
    pub fn view(&mut self) -> Value {
        let format = self.session.execute("format.state", &json!({})).ok();
        let undo = deckcraft_engine::cmd::can_undo(&self.session).is_ok();
        let redo = deckcraft_engine::cmd::can_redo(&self.session).is_ok();
        let tool = tool_name(&self.session.tool.kind);
        let Some(st) = self.session.active() else {
            return json!({"slides": [], "current": 0, "revision": 0});
        };
        let doc = &st.doc;
        let sel = &st.selection;
        // What every slide draws from besides itself: its masters and layouts (a theme change).
        let masters: usize = doc.masters.iter().map(|m| Arc::as_ptr(m) as usize).fold(0, |a, p| a.rotate_left(5) ^ p);
        let slides: Vec<Value> = doc
            .slides
            .iter()
            .map(|s| json!({"key": format!("{:x}-{:x}-{}", Arc::as_ptr(s) as usize, masters, s.hidden), "hidden": s.hidden}))
            .collect();
        let size = doc.slide_size;
        let shapes: Vec<Value> = sel
            .shapes
            .iter()
            .filter_map(|id| st.shape(*id))
            .map(|sh| {
                let x = deckcraft_engine::cmd::xfrm_of(doc, sel, sh);
                json!({"id": sh.id, "x": x.x, "y": x.y, "w": x.w, "h": x.h, "rot": x.rot})
            })
            .collect();
        let caret = sel
            .text
            .as_ref()
            .and_then(|t| deckcraft_engine::cmd::text::caret_line(st, t))
            .map(|(a, b)| json!({"x1": a.x, "y1": a.y, "x2": b.x, "y2": b.y}));
        let notes = st.current_slide().map(|s| s.notes.text()).unwrap_or_default();
        json!({
            "title": st.title(),
            "path": st.path,
            "slides": slides,
            "current": sel.slide,
            "width": size.width,
            "height": size.height,
            "shapes": shapes,
            "editing": sel.text.is_some(),
            "caret": caret,
            "format": format,
            "notes": notes,
            "tool": tool,
            "revision": st.revision,
            "dirty": st.is_dirty(),
            "canUndo": undo,
            "canRedo": redo,
        })
    }

    /// Slide `slide` drawn at `scale` pixels per point, written as premultiplied BGRA rows.
    /// `edit`: with the prompts of empty placeholders ("Click to add title"), as when editing;
    /// left out for thumbnails and the slide show.
    fn render(&mut self, request: &Value) -> Result<Value, String> {
        let slide = index(request, "slide")?;
        let scale = number(request, "scale")?;
        if !scale.is_finite() || scale <= 0.0 {
            return Err("scale must be a positive number".into());
        }
        let edit = request.get("edit").and_then(Value::as_bool).unwrap_or(false);
        let started = Instant::now();
        let st = self.session.active().ok_or("no presentation open")?;
        if slide >= st.doc.slides.len() {
            return Err(format!("no slide {}", slide + 1));
        }
        let opts = RenderOpts { scale: scale.min(MAX_SCALE), edit, ..Default::default() };
        let img = if edit {
            // Empty placeholders prompt in Italian (prompts.rs).
            let from: Vec<usize> = st.doc.masters.iter().map(|m| Arc::as_ptr(m) as usize).collect();
            let masters = match &self.italian {
                Some((made_from, masters)) if *made_from == from => masters.clone(),
                _ => {
                    let masters = prompts::italian_masters(&st.doc.masters);
                    self.italian = Some((from, masters.clone()));
                    masters
                }
            };
            deckcraft_engine::render::render_slide(&prompts::with_masters(&st.doc, &masters), slide, &opts)
        } else {
            deckcraft_engine::render::render_slide(&st.doc, slide, &opts)
        };
        let mut pixels = img.pixels;
        for px in pixels.chunks_exact_mut(4) {
            px.swap(0, 2);
        }
        self.drawn = self.drawn.wrapping_add(1);
        // Made again if it went away while the app runs (a cleaner emptied the temporary folder).
        std::fs::create_dir_all(&self.cache).map_err(|e| format!("{}: {e}", self.cache.display()))?;
        let path = self.cache.join(format!("slide-{}-{}.bgra", slide, self.drawn % PICTURE_NAMES));
        write(&path, &pixels)?;
        Ok(json!({
            "path": path.display().to_string(),
            "width": img.width,
            "height": img.height,
            "ms": started.elapsed().as_millis() as u64,
        }))
    }
}

fn write(path: &Path, bytes: &[u8]) -> Result<(), String> {
    std::fs::write(path, bytes).map_err(|e| format!("{}: {e}", path.display()))
}

/// A tool name (`select`, `textBox`, `shape` with a preset, or a preset's own name) to the
/// engine's tool, as DeckCraft's agents name them.
fn tool_kind(name: &str, preset: Option<&str>) -> Option<ToolKind> {
    Some(match name {
        "select" => ToolKind::Select,
        "textBox" => ToolKind::TextBox,
        "shape" => ToolKind::Shape { preset: preset.unwrap_or("rect").to_string() },
        other if deckcraft_engine::geom::preset::info(other).is_some() => ToolKind::Shape { preset: other.to_string() },
        _ => return None,
    })
}

fn tool_name(kind: &ToolKind) -> Value {
    match kind {
        ToolKind::Select => json!("select"),
        ToolKind::TextBox => json!("textBox"),
        ToolKind::Shape { preset } => json!(preset),
        ToolKind::Ink { mode, .. } => json!(mode),
    }
}

fn pointer_kind(kind: &str) -> Option<PointerKind> {
    Some(match kind {
        "down" => PointerKind::Down,
        "drag" => PointerKind::Drag,
        "up" => PointerKind::Up,
        "move" => PointerKind::Move,
        "doubleclick" => PointerKind::DoubleClick,
        "tripleclick" => PointerKind::TripleClick,
        "contextclick" => PointerKind::ContextClick,
        _ => return None,
    })
}

fn mods(v: &Value) -> Mods {
    let b = |n: &str| v.get(n).and_then(Value::as_bool).unwrap_or(false);
    Mods { shift: b("shift"), alt: b("alt"), cmd: b("ctrl") || b("cmd") }
}

fn text<'a>(request: &'a Value, key: &str) -> Result<&'a str, String> {
    request.get(key).and_then(Value::as_str).ok_or_else(|| format!("`{key}` is missing"))
}

fn number(request: &Value, key: &str) -> Result<f64, String> {
    request.get(key).and_then(Value::as_f64).ok_or_else(|| format!("`{key}` is missing"))
}

fn index(request: &Value, key: &str) -> Result<usize, String> {
    request.get(key).and_then(Value::as_u64).and_then(|v| usize::try_from(v).ok()).ok_or_else(|| format!("`{key}` is missing"))
}
