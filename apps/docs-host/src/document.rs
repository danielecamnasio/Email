//! The open document: WordCraft's editing session, its pages as pictures, its caret and
//! selection in page points for the window to draw over them.

use std::path::{Path, PathBuf};
use std::time::Instant;

use serde_json::{Value, json};
use wordcraft_engine::Session;
use wordcraft_engine::doc::{Document, Pos, StoryRef};

/// The largest page picture asked for, in pixels per point (8 is 576 dpi).
const MAX_SCALE: f32 = 8.0;

pub struct Editor {
    session: Session,
    cache: PathBuf,
    /// Page pictures written, so each file gets a name of its own and the window never reads
    /// one while it is being written over.
    drawn: u64,
}

impl Editor {
    pub fn new(cache: PathBuf) -> Editor {
        Editor { session: session(Document::new()), cache, drawn: 0 }
    }

    pub fn handle(&mut self, request: &Value) -> Result<Value, String> {
        let method = request.get("method").and_then(Value::as_str).ok_or("no method")?;
        match method {
            "new" => {
                self.session = session(Document::new());
                Ok(self.view())
            }
            "open" => {
                let path = PathBuf::from(text(request, "path")?);
                self.open(&path)?;
                Ok(self.view())
            }
            "save" => {
                let path = PathBuf::from(text(request, "path")?);
                wordcraft_engine::io::save_path(&path, &self.session.doc)?;
                Ok(json!({"saved": path.display().to_string()}))
            }
            "render" => self.render(request),
            "click" => {
                self.click(request)?;
                Ok(self.view())
            }
            "type" => {
                let t = text(request, "text")?;
                self.session.run("text.insert", &json!({"text": t})).map_err(|e| e.to_string())?;
                Ok(self.view())
            }
            "run" => {
                let id = text(request, "cmd")?;
                let params = request.get("params").cloned().unwrap_or_else(|| json!({}));
                let result = self.session.run(id, &params).map_err(|e| e.to_string())?;
                Ok(json!({"result": result, "view": self.view()}))
            }
            "view" => Ok(self.view()),
            other => Err(format!("unknown method `{other}`")),
        }
    }

    fn open(&mut self, path: &Path) -> Result<(), String> {
        let bytes = std::fs::read(path).map_err(|e| format!("{}: {e}", path.display()))?;
        let name = path.file_name().and_then(|n| n.to_str()).unwrap_or("document.docx");
        let doc = wordcraft_engine::io::open_bytes(name, &bytes)?;
        self.session = session(doc);
        Ok(())
    }

    /// The pages' sizes, the caret and the selection, in page points, the formatting at the
    /// caret, and the document's revision: the window draws again the pages it shows when the
    /// revision moves on.
    fn view(&mut self) -> Value {
        let layout = self.session.layout();
        let pages: Vec<Value> = layout.pages.iter().map(|p| json!({"w": p.w, "h": p.h})).collect();
        let sel = self.session.sel_ends().clone();
        let caret = layout.caret(&sel.focus).map(|c| json!({"page": c.page, "x": c.x, "top": c.top, "height": c.height}));
        let selection: Vec<Value> = if sel.anchor == sel.focus {
            Vec::new()
        } else {
            let (a, b) = if sel.anchor <= sel.focus { (&sel.anchor, &sel.focus) } else { (&sel.focus, &sel.anchor) };
            layout
                .selection_rects(&self.session.doc, a, b, 0)
                .into_iter()
                .map(|(page, r)| json!({"page": page, "x": r.x, "y": r.y, "w": r.w, "h": r.h}))
                .collect()
        };
        // What the ribbon shows as on at the caret: the font, its size, bold… and the style.
        let format = self.session.run("format.state", &json!({})).ok().map(|state| {
            let pick = |k: &str| state.get(k).cloned().unwrap_or(Value::Null);
            json!({
                "font": pick("font"),
                "size": pick("size"),
                "bold": pick("bold"),
                "italic": pick("italic"),
                "underline": pick("underline"),
                "strike": pick("strike"),
                "style": pick("style"),
                "styleName": pick("styleName"),
            })
        });
        json!({
            "format": format,
            "pages": pages,
            "caret": caret,
            "selection": selection,
            "revision": self.session.rev(),
            "dirty": self.session.dirty,
        })
    }

    /// A click on a page, at `x`, `y` in its points: the caret goes there (`extend`: the selection
    /// grows to there, as with Shift).
    fn click(&mut self, request: &Value) -> Result<(), String> {
        let page = index(request, "page")?;
        let (x, y) = (number(request, "x")?, number(request, "y")?);
        let extend = request.get("extend").and_then(Value::as_bool).unwrap_or(false);
        let layout = self.session.layout();
        let pos: Pos = layout.hit(page, x, y, StoryRef::Body).ok_or("nothing there")?;
        let pj = serde_json::to_value(&pos).map_err(|e| e.to_string())?;
        self.session.run("caret.set", &json!({"pos": pj, "extend": extend})).map_err(|e| e.to_string())?;
        self.session.set_page_hint(page);
        Ok(())
    }

    /// Page `page` drawn at `scale` pixels per point, written as premultiplied BGRA rows.
    fn render(&mut self, request: &Value) -> Result<Value, String> {
        let page = index(request, "page")?;
        let scale = number(request, "scale")?;
        if !scale.is_finite() || scale <= 0.0 {
            return Err("scale must be a positive number".into());
        }
        let started = Instant::now();
        let layout = self.session.layout();
        let p = layout.pages.get(page).ok_or_else(|| format!("no page {}", page + 1))?;
        let img = wordcraft_engine::render::render_page(&self.session.doc, p, scale.min(MAX_SCALE), &Default::default());
        let mut pixels = img.pixels;
        for px in pixels.chunks_exact_mut(4) {
            px.swap(0, 2);
        }
        self.drawn = self.drawn.wrapping_add(1);
        // Made again if it went away while the app runs (a cleaner emptied the temporary folder).
        std::fs::create_dir_all(&self.cache).map_err(|e| format!("{}: {e}", self.cache.display()))?;
        let path = self.cache.join(format!("page-{}-{}.bgra", page, self.drawn % 64));
        std::fs::write(&path, &pixels).map_err(|e| format!("{}: {e}", path.display()))?;
        Ok(json!({
            "path": path.display().to_string(),
            "width": img.width,
            "height": img.height,
            "ms": started.elapsed().as_millis() as u64,
        }))
    }
}

/// A session for `doc`. Spelling squiggles are off for now: the Italian dictionary isn't
/// bundled (WordCraft reads the system's Hunspell one), and without it every word is marked.
fn session(doc: Document) -> Session {
    let mut s = Session::new(doc);
    s.view.proofing = false;
    s
}

fn text<'a>(request: &'a Value, key: &str) -> Result<&'a str, String> {
    request.get(key).and_then(Value::as_str).ok_or_else(|| format!("`{key}` is missing"))
}

fn number(request: &Value, key: &str) -> Result<f32, String> {
    request.get(key).and_then(Value::as_f64).map(|v| v as f32).ok_or_else(|| format!("`{key}` is missing"))
}

fn index(request: &Value, key: &str) -> Result<usize, String> {
    request.get(key).and_then(Value::as_u64).and_then(|v| usize::try_from(v).ok()).ok_or_else(|| format!("`{key}` is missing"))
}
