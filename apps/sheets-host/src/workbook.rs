//! The open workbook: GridCraft's session with one workbook in it, and what the window shows
//! around the grid (the sheets' tabs, the selection, the formula bar, the formatting at the
//! active cell, the status bar's sums).

use std::path::Path;

use std::sync::Arc;

use gridcraft_engine::model::{Sheet, Workbook};
use gridcraft_engine::{DocState, Session, Trust};
use gridcraft_engine::model::style::{HAlign, Underline, VAlign};
use serde_json::{Value, json};

use crate::{grid, italian};

pub struct Sheets {
    session: Session,
}

impl Sheets {
    pub fn new() -> Sheets {
        Sheets { session: blank() }
    }

    pub fn handle(&mut self, request: &Value) -> Result<Value, String> {
        let method = request.get("method").and_then(Value::as_str).ok_or("no method")?;
        match method {
            "new" => {
                self.session = blank();
                Ok(self.state())
            }
            "open" => {
                let path = text(request, "path")?;
                self.open(Path::new(path))?;
                Ok(self.state())
            }
            "save" => {
                let path = text(request, "path")?;
                let result = self.session.execute_headless("file.saveAs", json!({"path": path})).map_err(|e| e.to_string())?;
                Ok(json!({"result": result, "state": self.state()}))
            }
            "enter" => {
                let input = text(request, "input")?;
                let cell = request.get("cell").and_then(Value::as_str).map(str::to_string);
                self.enter(cell, input)?;
                Ok(self.state())
            }
            "run" => {
                let id = text(request, "cmd")?;
                let params = request.get("params").cloned().unwrap_or_else(|| json!({}));
                let result = self.session.execute_headless(id, params).map_err(|e| e.to_string())?;
                Ok(json!({"result": result, "state": self.state()}))
            }
            "state" => Ok(self.state()),
            "grid" => grid::grid(&self.session, request),
            other => Err(format!("unknown method `{other}`")),
        }
    }

    /// `input` typed in `cell` (the active cell when `None`), read the Italian way
    /// ([`italian::typed`]): one step to undo, also when a date gets its format.
    fn enter(&mut self, cell: Option<String>, input: &str) -> Result<(), String> {
        let (input, format) = italian::typed(input);
        let cell = match cell {
            Some(c) => c,
            None => self.session.active().map(|d| d.selection.active.a1()).ok_or("no workbook open")?,
        };
        let general = self.session.active().and_then(|d| {
            let sh = d.wb.active()?;
            let at = gridcraft_engine::core::CellRef::parse(&cell)?;
            Some(d.wb.styles.get(sh.style_id(at)).num_fmt.as_str() == "General")
        });
        self.session
            .grouped("Enter", |s| {
                s.execute_headless("cell.set", json!({"cell": cell, "input": input}))?;
                if let (Some(code), Some(true)) = (format, general) {
                    s.execute_headless("home.numberFormat", json!({"range": cell, "code": code}))?;
                }
                Ok(())
            })
            .map_err(|e| e.to_string())
    }

    /// Opens the file at `path` in place of the workbook open now: one workbook at a time, as
    /// the window shows one.
    fn open(&mut self, path: &Path) -> Result<(), String> {
        let mut session = Session::new();
        session.execute_headless("file.open", json!({"path": path.display().to_string()})).map_err(|e| e.to_string())?;
        if session.documents().is_empty() {
            return Err(format!("{}: nothing to open", path.display()));
        }
        self.session = session;
        Ok(())
    }

    /// Everything around the grid, and the revision: the window asks for the grid again when the
    /// revision moves on.
    pub fn state(&self) -> Value {
        let Some(d) = self.session.active() else { return json!({"open": false}) };
        let wb = &d.wb;
        let active = wb.active_sheet();
        let sheets: Vec<Value> = wb
            .sheets
            .iter()
            .map(|s| {
                let color = s.tab_color.as_ref().and_then(|c| c.resolve(&wb.theme)).map(hex);
                json!({"name": s.name, "hidden": !matches!(s.visibility, gridcraft_engine::model::Visibility::Visible), "color": color})
            })
            .collect();
        let sel = &d.selection;
        let ranges: Vec<String> = sel.ranges.iter().map(|r| r.a1()).collect();
        let (input, format, stats, freeze, gridlines, zoom) = match wb.sheet(active) {
            Some(sh) => {
                let style = wb.styles.get(sh.style_id(sel.active));
                let format = json!({
                    "font": style.font.name,
                    "size": style.font.size,
                    "bold": style.font.bold,
                    "italic": style.font.italic,
                    "underline": style.font.underline != Underline::None,
                    "strike": style.font.strike,
                    "align": halign(style.align.h),
                    "valign": valign(style.align.v),
                    "wrap": style.align.wrap,
                    "numFmt": style.num_fmt.as_str(),
                    "merged": sh.merge_at(sel.active).is_some(),
                });
                let st = gridcraft_engine::display::stats(sh, &sel.ranges);
                let stats = json!({"count": st.count, "numeric": st.numeric, "sum": st.sum, "average": st.average,
                    "min": if st.numeric > 0 { Some(st.min) } else { None }, "max": if st.numeric > 0 { Some(st.max) } else { None }});
                let mut input = gridcraft_engine::display::edit_text(wb, sh, sel.active);
                // A number typed in shows with the Italian comma, as it's typed back.
                let constant_number = sh.cell(sel.active).is_some_and(|c| c.formula.is_none() && matches!(c.value, gridcraft_engine::core::Value::Number(_)));
                if constant_number && input.chars().all(|c| c.is_ascii_digit() || matches!(c, '.' | '-' | 'E' | 'e' | '+' | '%')) {
                    input = italian::shown(&input);
                }
                (input, format, stats, sh.freeze, sh.show_gridlines, sh.zoom)
            }
            None => (String::new(), Value::Null, Value::Null, None, true, 100),
        };
        json!({
            "open": true,
            "title": d.display_title(),
            "path": d.path,
            "dirty": d.is_dirty(),
            "revision": d.revision,
            "canUndo": !d.undo.is_empty(),
            "canRedo": !d.redo.is_empty(),
            "sheets": sheets,
            "activeSheet": active,
            "selection": {"active": sel.active.a1(), "row": sel.active.row, "col": sel.active.col, "ranges": ranges},
            "input": input,
            "format": format,
            "stats": stats,
            "freeze": freeze.map(|(r, c)| json!({"rows": r, "cols": c})),
            "gridlines": gridlines,
            "zoom": zoom,
        })
    }
}

/// A session with a new, empty workbook, its first sheet named in Italian as the window speaks.
fn blank() -> Session {
    let mut session = Session::new();
    let mut wb = Workbook::new();
    wb.sheets = vec![Arc::new(Sheet::new(FIRST_SHEET.to_string()))];
    session.add_document(DocState::new(wb, None, NEW_TITLE.to_string(), Trust::Local));
    session
}

/// What a new workbook and its first sheet are called (the window names further sheets).
const NEW_TITLE: &str = "Cartella1";
const FIRST_SHEET: &str = "Foglio1";

pub fn hex(rgb: [u8; 3]) -> String {
    format!("#{:02X}{:02X}{:02X}", rgb[0], rgb[1], rgb[2])
}

pub fn halign(h: HAlign) -> &'static str {
    match h {
        HAlign::Left => "left",
        HAlign::Center | HAlign::CenterAcross => "center",
        HAlign::Right => "right",
        HAlign::Justify | HAlign::Distributed => "justify",
        HAlign::Fill => "fill",
        HAlign::General => "general",
    }
}

pub fn valign(v: VAlign) -> &'static str {
    match v {
        VAlign::Top => "top",
        VAlign::Center | VAlign::Justify | VAlign::Distributed => "center",
        VAlign::Bottom => "bottom",
    }
}

pub fn text<'a>(request: &'a Value, key: &str) -> Result<&'a str, String> {
    request.get(key).and_then(Value::as_str).ok_or_else(|| format!("`{key}` is missing"))
}
