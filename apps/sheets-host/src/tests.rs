use serde_json::{Value, json};

use crate::answer;
use crate::workbook::Sheets;

fn ask(sheets: &mut Sheets, request: Value) -> Value {
    let answer = answer(sheets, &request.to_string());
    assert!(answer.get("error").is_none(), "{request} → {answer}");
    answer["ok"].clone()
}

fn run(sheets: &mut Sheets, cmd: &str, params: Value) -> Value {
    ask(sheets, json!({"id": 1, "method": "run", "cmd": cmd, "params": params}))
}

fn cell<'a>(grid: &'a Value, r: u64, c: u64) -> Option<&'a Value> {
    grid["cells"].as_array()?.iter().find(|x| x["r"] == r && x["c"] == c)
}

#[test]
fn a_new_workbook_speaks_italian_and_is_clean() {
    let mut s = Sheets::new();
    let state = ask(&mut s, json!({"id": 1, "method": "state"}));
    assert_eq!(state["title"], "Cartella1");
    assert_eq!(state["sheets"][0]["name"], "Foglio1");
    assert_eq!(state["dirty"], false);
    assert_eq!(state["selection"]["active"], "A1");
}

#[test]
fn values_and_formulas_show_through_their_formats() {
    let mut s = Sheets::new();
    run(&mut s, "cell.set", json!({"cell": "A1", "input": "10"}));
    run(&mut s, "cell.set", json!({"cell": "A2", "input": "=A1*2.5"}));
    run(&mut s, "cell.set", json!({"cell": "B1", "input": "ciao"}));
    run(&mut s, "home.numberFormat", json!({"range": "A2", "code": "0.00"}));
    run(&mut s, "home.bold", json!({"range": "B1"}));
    run(&mut s, "home.fillColor", json!({"range": "B1", "color": "#FFFF00"}));
    let grid = ask(&mut s, json!({"id": 1, "method": "grid", "top": 0, "left": 0, "rows": 5, "cols": 5}));
    let a2 = cell(&grid, 1, 0).expect("A2");
    assert_eq!(a2["t"], "25,00");
    assert_eq!(a2["k"], "n");
    let b1 = cell(&grid, 0, 1).expect("B1");
    assert_eq!(b1["t"], "ciao");
    assert_eq!(b1["b"], true);
    assert_eq!(b1["bg"], "#FFFF00");
    // Empty cells with the workbook's own look aren't sent.
    assert!(cell(&grid, 4, 4).is_none());
    assert_eq!(grid["rows"].as_array().map(Vec::len), Some(5));
    // The formula bar shows the formula, the status bar the sums.
    let state = run(&mut s, "selection.set", json!({"range": "A1:A2", "active": "A2"}))["state"].clone();
    assert_eq!(state["input"], "=A1*2.5");
    assert_eq!(state["stats"]["sum"], 35.0);
    // Undo takes the last step back.
    assert_eq!(state["canUndo"], true);
}

#[test]
fn frozen_and_hidden_lines_and_merges() {
    let mut s = Sheets::new();
    run(&mut s, "view.freezePanes", json!({"cell": "B3"}));
    run(&mut s, "home.hideRows", json!({"rows": "11:11"}));
    run(&mut s, "cell.set", json!({"cell": "D5", "input": "unito"}));
    run(&mut s, "home.mergeCenter", json!({"range": "D5:F6"}));
    let grid = ask(&mut s, json!({"id": 1, "method": "grid", "top": 3, "left": 4, "rows": 10, "cols": 4}));
    let rows: Vec<u64> = grid["rows"].as_array().into_iter().flatten().filter_map(|r| r[0].as_u64()).collect();
    assert_eq!(rows, [0, 1, 3, 4, 5, 6, 7, 8, 9, 11]);
    let cols: Vec<u64> = grid["cols"].as_array().into_iter().flatten().filter_map(|c| c[0].as_u64()).collect();
    assert_eq!(cols, [0, 4, 5, 6]);
    // The merged area comes once, from its top-left cell, though D is scrolled away.
    let merged: Vec<&Value> = grid["cells"].as_array().into_iter().flatten().filter(|c| c.get("r2").is_some()).collect();
    assert_eq!(merged.len(), 1);
    assert_eq!(merged[0]["c"], 3);
    assert_eq!(merged[0]["c2"], 5);
    assert_eq!(merged[0]["t"], "unito");
}

#[test]
fn saved_workbooks_open_again() {
    let dir = std::env::temp_dir().join(format!("sheets-host-test-{}", std::process::id()));
    std::fs::create_dir_all(&dir).expect("temp dir");
    let mut s = Sheets::new();
    run(&mut s, "cell.set", json!({"cell": "A1", "input": "3"}));
    run(&mut s, "cell.set", json!({"cell": "A2", "input": "=A1*A1"}));
    for name in ["prova.xlsx", "prova.csv"] {
        let path = dir.join(name).display().to_string();
        let saved = ask(&mut s, json!({"id": 1, "method": "save", "path": path}));
        assert_eq!(saved["state"]["dirty"], false, "{name}");
        let mut again = Sheets::new();
        let state = ask(&mut again, json!({"id": 1, "method": "open", "path": path}));
        assert_eq!(state["title"], name);
        let grid = ask(&mut again, json!({"id": 1, "method": "grid", "top": 0, "left": 0, "rows": 3, "cols": 1}));
        assert_eq!(cell(&grid, 1, 0).map(|c| c["t"].clone()), Some(json!("9")), "{name}");
    }
    let _ = std::fs::remove_dir_all(&dir);
}

#[test]
fn bad_requests_are_errors_not_crashes() {
    let mut s = Sheets::new();
    for line in [
        "not json",
        r#"{"id":1}"#,
        r#"{"id":1,"method":"fly"}"#,
        r#"{"id":1,"method":"run","cmd":"no.such"}"#,
        r#"{"id":1,"method":"run","cmd":"cell.set","params":{"cell":"ZZZZZ99999999","input":"1"}}"#,
        r#"{"id":1,"method":"open","path":"/no/such/file.xlsx"}"#,
        r#"{"id":1,"method":"grid","sheet":7}"#,
    ] {
        assert!(answer(&mut s, line).get("error").is_some(), "{line}");
    }
    // Sizes past the limits are cut down, not refused.
    let grid = ask(&mut s, json!({"id": 1, "method": "grid", "top": u64::MAX, "left": 99_999_999, "rows": 1_000_000, "cols": 0}));
    assert_eq!(grid["rows"].as_array().map(Vec::len), Some(1));
    // The workbook is still there.
    assert_eq!(ask(&mut s, json!({"id": 1, "method": "state"}))["open"], true);
}

#[test]
fn typing_reads_italian_numbers_and_dates() {
    let mut s = Sheets::new();
    ask(&mut s, json!({"id": 1, "method": "enter", "cell": "A1", "input": "1.234,5"}));
    ask(&mut s, json!({"id": 1, "method": "enter", "cell": "A2", "input": "13/12/2026"}));
    ask(&mut s, json!({"id": 1, "method": "enter", "cell": "A3", "input": "=A1*2"}));
    // The active cell (A1) takes the amount, and the formula follows it.
    let state = ask(&mut s, json!({"id": 1, "method": "enter", "input": "3,50 €"}));
    assert_eq!(state["input"], "3,5");
    let grid = ask(&mut s, json!({"id": 1, "method": "grid", "top": 0, "left": 0, "rows": 3, "cols": 1}));
    assert_eq!(cell(&grid, 0, 0).map(|c| c["t"].clone()), Some(json!("3,50 €")));
    assert_eq!(cell(&grid, 1, 0).map(|c| c["t"].clone()), Some(json!("13/12/2026")));
    assert_eq!(cell(&grid, 2, 0).map(|c| c["t"].clone()), Some(json!("7")));
    // The date and its format are one step: one undo takes both back.
    run(&mut s, "selection.set", json!({"range": "A2"}));
    let state = run(&mut s, "edit.undo", json!({}))["state"].clone();
    assert_eq!(state["format"]["numFmt"], "General");
}
