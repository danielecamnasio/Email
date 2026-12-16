//! The part of a sheet the window shows: which rows and columns, how big, and each cell's text
//! (through its number format) and look, for the window to draw with its own controls.

use gridcraft_engine::Session;
use gridcraft_engine::cf::CfCache;
use gridcraft_engine::core::{CellRef, RangeRef, Value};
use gridcraft_engine::model::Sheet;
use gridcraft_engine::model::style::{BorderLine, BorderStyle, Color, PatternType, Style, Theme, Underline};
use serde_json::{Map, Value as Json, json};

use crate::workbook::{halign, hex, valign};

/// The most rows and columns one answer holds: a window at 10% zoom on a large screen.
const MAX_ROWS: usize = 400;
const MAX_COLS: usize = 200;
/// The last row and column of a sheet (Excel's size).
const LAST_ROW: u32 = 1_048_575;
const LAST_COL: u32 = 16_383;

/// `{top, left, rows, cols, sheet?}`: frozen rows and columns first, then the rows from `top`
/// and the columns from `left` (hidden ones skipped), as many as asked for.
pub fn grid(session: &Session, request: &Json) -> Result<Json, String> {
    let d = session.active().ok_or("no workbook open")?;
    let wb = &d.wb;
    let sheet = match request.get("sheet").and_then(Json::as_u64) {
        Some(i) => usize::try_from(i).map_err(|_| "no such sheet")?,
        None => wb.active_sheet(),
    };
    let sh = wb.sheet(sheet).ok_or("no such sheet")?;
    let top = number(request, "top").min(LAST_ROW);
    let left = number(request, "left").min(LAST_COL);
    let want_rows = (number(request, "rows") as usize).clamp(1, MAX_ROWS);
    let want_cols = (number(request, "cols") as usize).clamp(1, MAX_COLS);
    let (frozen_rows, frozen_cols) = sh.freeze.unwrap_or((0, 0));

    let rows = lines(frozen_rows, top, want_rows, LAST_ROW, |r| sh.row_height(r));
    let cols = lines(frozen_cols, left, want_cols, LAST_COL, |c| sh.col_width(c));

    let mut cf = CfCache::new();
    let mut cells = Vec::new();
    let mut anchors_seen = std::collections::HashSet::new();
    for &(r, _) in &rows {
        for &(c, _) in &cols {
            let at = CellRef::new(r, c);
            // A merged area is drawn once, from its top-left cell, also when that cell is out of
            // the window (the window clips it).
            let (anchor, merge) = match sh.merge_at(at) {
                Some(m) => (m.start, Some(m)),
                None => (at, None),
            };
            if merge.is_some() && !anchors_seen.insert(anchor) {
                continue;
            }
            if let Some(cell) = describe(wb, sheet, sh, anchor, merge, &mut cf) {
                cells.push(cell);
            }
        }
    }

    let used = sh.used_range().map(|u| u.end).unwrap_or_default();
    Ok(json!({
        "sheet": sheet,
        "rows": rows.iter().map(|(i, h)| json!([i, h])).collect::<Vec<_>>(),
        "cols": cols.iter().map(|(i, w)| json!([i, w])).collect::<Vec<_>>(),
        "frozenRows": frozen_rows,
        "frozenCols": frozen_cols,
        "cells": cells,
        "lastRow": used.row,
        "lastCol": used.col,
        "gridlines": sh.show_gridlines,
        "defaultWidth": sh.default_col_width,
        "defaultHeight": sh.default_row_height,
    }))
}

/// Frozen lines `0..frozen`, then up to `want` lines from `from` (at least `frozen`), with their
/// sizes; hidden lines (size 0) are left out.
fn lines(frozen: u32, from: u32, want: usize, last: u32, size: impl Fn(u32) -> f32) -> Vec<(u32, f32)> {
    let mut out = Vec::new();
    let mut i = 0;
    while i < frozen.min(last.saturating_add(1)) && out.len() < want {
        let s = size(i);
        if s > 0.0 {
            out.push((i, s));
        }
        i += 1;
    }
    let mut i = from.max(frozen);
    // A sheet of hidden rows asks for no more than this many tries.
    let mut tries = 0u32;
    while i <= last && out.len() < want && tries < 100_000 {
        let s = size(i);
        if s > 0.0 {
            out.push((i, s));
        }
        i += 1;
        tries += 1;
    }
    out
}

/// One cell as the window draws it, or `None` for a cell with nothing to draw.
fn describe(
    wb: &gridcraft_engine::model::Workbook,
    sheet: usize,
    sh: &Sheet,
    at: CellRef,
    merge: Option<RangeRef>,
    cf: &mut CfCache,
) -> Option<Json> {
    let value = sh.value(at);
    let style: &Style = wb.styles.get(sh.style_id(at));
    let look = cf.look(wb, sheet, at);
    let mut o = Map::new();
    let text = if look.as_ref().is_some_and(|l| l.hide_value) { String::new() } else { gridcraft_engine::display::cell_text(wb, sh, at) };
    if !text.is_empty() {
        let text = if matches!(value, Value::Number(_)) && !sh.show_formulas { crate::italian::shown(&text) } else { text };
        o.insert("t".into(), json!(text));
        // General alignment: numbers to the right, true/false and errors in the middle.
        let kind = match value {
            Value::Number(_) => "n",
            Value::Bool(_) | Value::Error(_) => "b",
            _ => "s",
        };
        o.insert("k".into(), json!(kind));
    }
    let theme = &wb.theme;
    let font = &style.font;
    let (mut bold, mut italic, mut fc, mut bg) = (font.bold, font.italic, color(&font.color, theme), fill(&style.fill.pattern, &style.fill.fg, theme));
    if let Some(l) = &look {
        if let Some(s) = &l.style {
            bold |= s.font.bold;
            italic |= s.font.italic;
            if let Some(c) = color(&s.font.color, theme) {
                fc = Some(c);
            }
            if let Some(c) = fill(&s.fill.pattern, &s.fill.fg, theme).or_else(|| fill(&s.fill.pattern, &s.fill.bg, theme)) {
                bg = Some(c);
            }
        }
        if let Some(rgb) = l.scale_fill {
            bg = Some(hex(rgb));
        }
        if let Some((part, rgb, _)) = l.bar {
            o.insert("bar".into(), json!([part.clamp(0.0, 1.0), hex(rgb)]));
        }
    }
    if bold {
        o.insert("b".into(), json!(true));
    }
    if italic {
        o.insert("i".into(), json!(true));
    }
    if font.underline != Underline::None {
        o.insert("u".into(), json!(true));
    }
    if font.strike {
        o.insert("s".into(), json!(true));
    }
    if let Some(c) = fc {
        o.insert("fc".into(), json!(c));
    }
    if let Some(c) = bg {
        o.insert("bg".into(), json!(c));
    }
    if (font.size - 11.0).abs() > 0.01 && font.size > 0.0 {
        o.insert("fs".into(), json!(font.size));
    }
    // The workbook's own font (its Normal style's) is the window's; others are named.
    if !font.name.is_empty() && font.name != wb.styles.get(Default::default()).font.name {
        o.insert("fn".into(), json!(font.name));
    }
    let h = halign(style.align.h);
    if h != "general" {
        o.insert("h".into(), json!(h));
    }
    let v = valign(style.align.v);
    if v != "bottom" {
        o.insert("v".into(), json!(v));
    }
    if style.align.wrap {
        o.insert("w".into(), json!(true));
    }
    if style.align.indent > 0 {
        o.insert("in".into(), json!(style.align.indent));
    }
    let b = &style.borders;
    for (key, line) in [("bl", &b.left), ("br", &b.right), ("bt", &b.top), ("bb", &b.bottom)] {
        if let Some(edge) = border(line, theme) {
            o.insert(key.into(), edge);
        }
    }
    if let Some(m) = merge {
        o.insert("r2".into(), json!(m.end.row));
        o.insert("c2".into(), json!(m.end.col));
    } else if o.is_empty() {
        return None;
    }
    o.insert("r".into(), json!(at.row));
    o.insert("c".into(), json!(at.col));
    Some(Json::Object(o))
}

fn color(c: &Color, theme: &Theme) -> Option<String> {
    c.resolve(theme).map(hex)
}

fn fill(pattern: &PatternType, fg: &Color, theme: &Theme) -> Option<String> {
    if *pattern == PatternType::None { None } else { color(fg, theme) }
}

/// A border edge: `[width in pixels, "#RRGGBB", dashed]`.
fn border(line: &BorderLine, theme: &Theme) -> Option<Json> {
    let width = match line.style {
        BorderStyle::None => return None,
        BorderStyle::Medium | BorderStyle::MediumDashed => 2,
        BorderStyle::Thick | BorderStyle::Double => 3,
        _ => 1,
    };
    let dashed = !matches!(line.style, BorderStyle::Thin | BorderStyle::Medium | BorderStyle::Thick | BorderStyle::Double);
    Some(json!([width, color(&line.color, theme).unwrap_or_else(|| "#000000".into()), dashed]))
}

fn number(request: &Json, key: &str) -> u32 {
    request.get(key).and_then(Json::as_u64).map_or(0, |v| u32::try_from(v).unwrap_or(u32::MAX))
}
