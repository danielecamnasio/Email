//! Numbers and dates as Italian is written (`1.234,5`, `13/12/2026`), turned into what GridCraft
//! reads (`1234.5`, `2026-12-13`) as they are typed, and numbers shown with the Italian comma.
//! GridCraft keeps its regional settings apart and doesn't read them when typing yet; formulas
//! stay as GridCraft writes them (English names, commas between arguments).

/// The number format a date typed the Italian way is shown in.
pub const DATE: &str = "dd/mm/yyyy";
/// The number format an amount typed with `€` is shown in.
pub const EURO: &str = "#,##0.00 \"€\"";

/// What GridCraft reads for `input` typed in a cell, and the format to show it in when the cell
/// has none of its own (a date, an amount in euro). Text, formulas and anything that isn't an
/// Italian number or date go through as typed.
pub fn typed(input: &str) -> (String, Option<&'static str>) {
    let t = input.trim();
    if t.is_empty() || t.starts_with(['=', '\'', '+']) {
        return (input.to_string(), None);
    }
    if let Some(iso) = date(t) {
        return (iso, Some(DATE));
    }
    if let Some(n) = number(t) {
        return n;
    }
    (input.to_string(), None)
}

/// `13/12/2026`, `1/2/26`, `13-12-2026` → `2026-12-13`, for a real day.
fn date(t: &str) -> Option<String> {
    let sep = if t.contains('/') { '/' } else if t.contains('-') && !t.starts_with('-') { '-' } else { return None };
    let parts: Vec<&str> = t.split(sep).collect();
    let [d, m, y] = parts.as_slice() else { return None };
    if [d, m, y].iter().any(|p| p.is_empty() || p.len() > 4 || !p.chars().all(|c| c.is_ascii_digit())) || d.len() > 2 || m.len() > 2 {
        return None;
    }
    let (d, m, mut y): (u32, u32, u32) = (d.parse().ok()?, m.parse().ok()?, y.parse().ok()?);
    if y < 100 {
        // As Windows reads two-digit years: up to 29 is 20xx.
        y += if y <= 29 { 2000 } else { 1900 };
    }
    let leap = (y % 4 == 0 && y % 100 != 0) || y % 400 == 0;
    let days = match m {
        1 | 3 | 5 | 7 | 8 | 10 | 12 => 31,
        4 | 6 | 9 | 11 => 30,
        2 if leap => 29,
        2 => 28,
        _ => return None,
    };
    if d == 0 || d > days || !(1900..=9999).contains(&y) {
        return None;
    }
    Some(format!("{y:04}-{m:02}-{d:02}"))
}

/// `1.234,56`, `-3,5`, `12,5%`, `€ 3,50`, `3,50 €` → the same with a decimal point and no
/// grouping (an amount in euro without its sign, and the euro format). `None` when there is no
/// Italian comma, grouping point or euro sign to change, or it isn't a number.
fn number(t: &str) -> Option<(String, Option<&'static str>)> {
    let (body, euro_before, euro_after) = if let Some(rest) = t.strip_prefix('€') {
        (rest.trim(), true, false)
    } else if let Some(rest) = t.strip_suffix('€') {
        (rest.trim(), false, true)
    } else {
        (t, false, false)
    };
    let (sign, body) = match body.strip_prefix('-') {
        Some(rest) => ("-", rest),
        None => ("", body),
    };
    let (body, percent) = match body.strip_suffix('%') {
        Some(rest) => (rest.trim_end(), "%"),
        None => (body, ""),
    };
    if body.is_empty() || !body.chars().all(|c| c.is_ascii_digit() || c == '.' || c == ',') {
        return None;
    }
    let (whole, frac) = match body.split_once(',') {
        Some((w, f)) => (w, Some(f)),
        None => (body, None),
    };
    if frac.is_some_and(|f| f.is_empty() || !f.chars().all(|c| c.is_ascii_digit())) {
        return None;
    }
    // Points group thousands: `1.234.567`, never `1.23`.
    let groups: Vec<&str> = whole.split('.').collect();
    let grouped = groups.len() > 1;
    if grouped
        && (groups.first().is_none_or(|g| g.is_empty() || g.len() > 3)
            || groups.iter().skip(1).any(|g| g.len() != 3)
            || groups.iter().any(|g| !g.chars().all(|c| c.is_ascii_digit())))
    {
        return None;
    }
    let euro = euro_before || euro_after;
    if frac.is_none() && !grouped && !euro {
        // Plain digits: nothing Italian about them, they go as typed.
        return None;
    }
    if euro && !percent.is_empty() {
        return None;
    }
    let digits: String = groups.concat();
    if digits.is_empty() {
        return None;
    }
    let mut out = String::new();
    out.push_str(sign);
    out.push_str(&digits);
    if let Some(f) = frac {
        out.push('.');
        out.push_str(f);
    }
    out.push_str(percent);
    Some((out, euro.then_some(EURO)))
}

/// A number as GridCraft writes it (`1,234.5`), with the Italian marks (`1.234,5`).
pub fn shown(text: &str) -> String {
    text.chars()
        .map(|c| match c {
            ',' => '.',
            '.' => ',',
            other => other,
        })
        .collect()
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn italian_numbers_and_dates_are_read() {
        assert_eq!(typed("3,5"), ("3.5".into(), None));
        assert_eq!(typed("-1.234,56"), ("-1234.56".into(), None));
        assert_eq!(typed("1.234.567"), ("1234567".into(), None));
        assert_eq!(typed("12,5%"), ("12.5%".into(), None));
        assert_eq!(typed("3,50 €"), ("3.50".into(), Some(EURO)));
        assert_eq!(typed("€ 3,50"), ("3.50".into(), Some(EURO)));
        assert_eq!(typed("12€"), ("12".into(), Some(EURO)));
        assert_eq!(typed("13/12/2026"), ("2026-12-13".into(), Some(DATE)));
        assert_eq!(typed("1/2/26"), ("2026-02-01".into(), Some(DATE)));
        assert_eq!(typed("29/02/2024"), ("2024-02-29".into(), Some(DATE)));
    }

    #[test]
    fn everything_else_goes_through_as_typed() {
        for t in ["42", "ciao", "=SOMMA(A1:A3)", "=A1*1,5", "1.23", "1,2,3", "29/02/2025", "32/01/2026", "1.2345,6", "'3,5", "", "-", ",", "1/2", "10:30", "via Roma, 3"] {
            assert_eq!(typed(t), (t.to_string(), None), "{t}");
        }
    }

    #[test]
    fn numbers_show_italian_marks() {
        assert_eq!(shown("1,234.50"), "1.234,50");
        assert_eq!(shown("-0.5%"), "-0,5%");
        assert_eq!(shown("12"), "12");
    }
}
