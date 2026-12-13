//! What the engine says, in Italian: its notices, errors, connection states and special folders'
//! names, translated with MailCraft's own Italian catalog (`crates/ui-egui/src/i18n/it.tsv`),
//! as the egui window translates them (`crates/ui-egui/src/i18n.rs`). A sentence with values in
//! it ("{n} messages moved") is matched to its English template and written in the Italian one.

use std::collections::HashMap;
use std::sync::OnceLock;

use mailcraft_engine::model::{GOOGLE_APP_PASSWORD_NEEDED, SHARED_MAILBOX_DENIED, SHARED_MAILBOX_EMPTY, SHARED_MAILBOX_REFUSED};

const CATALOG: &str = include_str!("../../../crates/ui-egui/src/i18n/it.tsv");

/// The catalog: plain sentences, those with a context (`folder`), and the templates with
/// `{values}` in them, as (English parts, Italian).
struct Catalog {
    plain: HashMap<String, String>,
    contexted: HashMap<(String, String), String>,
    templates: Vec<(Vec<Part>, String)>,
}

#[derive(Debug, PartialEq)]
enum Part {
    Text(String),
    Value(String),
}

fn unescape(s: &str) -> Option<String> {
    let mut out = String::with_capacity(s.len());
    let mut chars = s.chars();
    while let Some(c) = chars.next() {
        if c != '\\' {
            out.push(c);
            continue;
        }
        match chars.next()? {
            'n' => out.push('\n'),
            't' => out.push('\t'),
            '\\' => out.push('\\'),
            _ => return None,
        }
    }
    Some(out)
}

/// `template`'s literal text and `{name}` values, in order; `None` where two values touch
/// (nothing tells where one ends) or there is no value at all.
fn parts(template: &str) -> Option<Vec<Part>> {
    let mut out = Vec::new();
    let mut rest = template;
    while let Some(open) = rest.find('{') {
        let close = rest.get(open..)?.find('}')? + open;
        let name = rest.get(open + 1..close)?;
        if name.is_empty() || !name.chars().all(|c| c.is_ascii_alphanumeric() || c == '_') {
            return None;
        }
        if open > 0 {
            out.push(Part::Text(rest.get(..open)?.to_string()));
        } else if matches!(out.last(), Some(Part::Value(_))) {
            return None;
        }
        out.push(Part::Value(name.to_string()));
        rest = rest.get(close + 1..)?;
    }
    if !rest.is_empty() {
        out.push(Part::Text(rest.to_string()));
    }
    out.iter().any(|p| matches!(p, Part::Value(_))).then_some(out)
}

fn catalog() -> &'static Catalog {
    static C: OnceLock<Catalog> = OnceLock::new();
    C.get_or_init(|| {
        let mut c = Catalog { plain: HashMap::new(), contexted: HashMap::new(), templates: Vec::new() };
        for line in CATALOG.lines() {
            if line.trim().is_empty() || line.starts_with('#') {
                continue;
            }
            let mut cols = line.split('\t');
            let (Some(ctx), Some(en), Some(it), None) = (cols.next(), cols.next(), cols.next(), cols.next()) else { continue };
            let (Some(en), Some(it)) = (unescape(en), unescape(it)) else { continue };
            if en.is_empty() || it.is_empty() {
                continue;
            }
            if ctx.is_empty() {
                if let Some(p) = parts(&en) {
                    c.templates.push((p, it.clone()));
                }
                c.plain.entry(en).or_insert(it);
            } else {
                c.contexted.entry((ctx.to_string(), en)).or_insert(it);
            }
        }
        // The longest first: a template that says more is the better match.
        c.templates.sort_by_key(|(p, _)| std::cmp::Reverse(p.iter().map(|x| if let Part::Text(t) = x { t.len() } else { 0 }).sum::<usize>()));
        c
    })
}

/// `text`'s values where it is said as `template` says it, by name.
fn matched(template: &[Part], text: &str) -> Option<Vec<(String, String)>> {
    let mut values = Vec::new();
    let mut at = 0;
    for (i, part) in template.iter().enumerate() {
        match part {
            Part::Text(t) => {
                if !text.get(at..)?.starts_with(t.as_str()) {
                    return None;
                }
                at += t.len();
            }
            Part::Value(name) => {
                // Up to the next literal text: at the template's end, the text's own end.
                let end = match template.get(i + 1) {
                    Some(Part::Text(next)) if i + 2 == template.len() => {
                        let e = text.len().checked_sub(next.len())?;
                        (e >= at && text.get(e..) == Some(next.as_str())).then_some(e)?
                    }
                    Some(Part::Text(next)) => at + text.get(at..)?.find(next.as_str())?,
                    _ => text.len(),
                };
                let value = text.get(at..end)?;
                if value.is_empty() {
                    return None;
                }
                values.push((name.clone(), value.to_string()));
                at = end;
            }
        }
    }
    (at == text.len()).then_some(values)
}

fn fill(template: &str, values: &[(String, String)]) -> String {
    let mut out = template.to_string();
    for (name, value) in values {
        out = out.replace(&format!("{{{name}}}"), value);
    }
    out
}

/// The app's name, where the engine's words name the engine (MailCraft) to the user.
pub(crate) const APP: &str = "Deskloft";

/// `s` in Italian: as the catalog has it, or matched to one of its templates; as it is otherwise
/// (in each, the engine's name is the app's).
pub(crate) fn t(s: &str) -> String {
    italian(s).replace("MailCraft", APP)
}

fn italian(s: &str) -> String {
    let c = catalog();
    if let Some(it) = c.plain.get(s) {
        return it.clone();
    }
    for (template, it) in &c.templates {
        if let Some(values) = matched(template, s) {
            return fill(it, &values);
        }
    }
    s.to_string()
}

/// MailCraft's own words for a refusal inside an error (Google asking for an app password…),
/// in Italian; `None` for a server's own words, which aren't translated.
fn fixed_reason(error: &str) -> Option<String> {
    [GOOGLE_APP_PASSWORD_NEEDED, SHARED_MAILBOX_DENIED, SHARED_MAILBOX_EMPTY, SHARED_MAILBOX_REFUSED].into_iter().find(|r| error.contains(r)).map(t)
}

/// An error as shown: its fixed reason alone where it holds one, else translated where the
/// catalog has it.
pub(crate) fn error(e: &str) -> String {
    if let Some(why) = e.strip_prefix("not available: ") {
        return capital(&reason(why));
    }
    if let Some(what) = e.strip_prefix("bad parameters: ") {
        return format!("Parametri non validi: {what}");
    }
    if e.starts_with("unknown command") {
        return "Comando sconosciuto".into();
    }
    fixed_reason(e).unwrap_or_else(|| t(e))
}

/// Why a command can't be done now, in Italian: the ones met most, else the catalog's, else as it is.
fn reason(why: &str) -> String {
    let it = match why {
        "open a message first" => "apri prima un messaggio",
        "select a message first" | "no message selected" => "seleziona prima un messaggio",
        "the message is still downloading" => "il messaggio si sta ancora scaricando",
        "the message is still being read" => "il messaggio si sta ancora leggendo",
        "the message is being sent" => "il messaggio è in invio",
        "the message isn't on this computer" => "il messaggio non è su questo computer",
        "open a folder first" => "apri prima una cartella",
        "add an account first" => "aggiungi prima un account",
        "no message is being written" => "nessun messaggio in scrittura",
        "open the invitation first" => "apri prima l'invito",
        "this message has no invitation" | "this message isn't an invitation" => "questo messaggio non è un invito",
        "the event isn't in your calendar" | "the meeting isn't in your calendar" => "l'evento non è nel tuo calendario",
        "the draft is still downloading" => "la bozza si sta ancora scaricando",
        "nothing is being imported" => "non c'è nessuna importazione in corso",
        "this account has no mail server" => "questo account non ha un server di posta",
        other => return t(other),
    };
    it.to_string()
}

/// `s` with its first letter a capital.
fn capital(s: &str) -> String {
    let mut c = s.chars();
    c.next().map(|f| f.to_uppercase().chain(c).collect()).unwrap_or_default()
}

/// A notice as shown, as the egui window shows it (`i18n::notice`).
pub(crate) fn notice(text: &str) -> String {
    if let Some(shown) = account_notice(text) {
        return shown;
    }
    match (fixed_reason(text), text.starts_with("Not sent: ")) {
        (Some(r), true) => t("Not sent: {error}").replace("{error}", &r),
        (Some(r), false) => r,
        (None, _) => t(text),
    }
}

/// "{email} needs its password" and "{email} needs you to sign in again", with ": " and the
/// server's reason after it when there is one.
fn account_notice(text: &str) -> Option<String> {
    const PASSWORD: &str = " needs its password";
    const SIGN_IN: &str = " needs you to sign in again";
    let (at, len, template) = [(PASSWORD, "{email} needs its password"), (SIGN_IN, "{email} needs you to sign in again")]
        .into_iter()
        .find_map(|(what, template)| text.find(what).map(|at| (at, what.len(), template)))?;
    let who = text.get(..at)?;
    if who.is_empty() || who.contains(char::is_whitespace) {
        return None;
    }
    let shown = t(template).replace("{email}", who);
    match text.get(at + len..)? {
        "" => Some(shown),
        rest => Some(format!("{shown}: {}", error(rest.strip_prefix(": ")?))),
    }
}

/// A special folder's name in Italian, where it is MailCraft's English one (a name the server
/// gives, such as Libero's own Italian ones, stays as it is).
pub(crate) fn folder(name: &str) -> String {
    let c = catalog();
    c.contexted.get(&("folder".to_string(), name.to_string())).or_else(|| c.plain.get(name)).cloned().unwrap_or_else(|| name.to_string())
}

/// A category's name in Italian: the ones every account starts with; the user's own as they are.
pub(crate) fn category(name: &str) -> String {
    match name {
        "Important" => "Importante".into(),
        "Work" => "Lavoro".into(),
        "Personal" => "Personale".into(),
        "To do" => "Da fare".into(),
        "Later" => "Più tardi".into(),
        other => t(other),
    }
}

/// A date as the engine writes it (`Thu 20:06`, `Fri Nov 27`, `Wed 2026-10-14 14:05`), its
/// weekdays and months in Italian.
pub(crate) fn date(s: &str) -> String {
    const NAMES: [(&str, &str); 19] = [
        ("Mon", "lun"),
        ("Tue", "mar"),
        ("Wed", "mer"),
        ("Thu", "gio"),
        ("Fri", "ven"),
        ("Sat", "sab"),
        ("Sun", "dom"),
        ("Jan", "gen"),
        ("Feb", "feb"),
        ("Apr", "apr"),
        ("May", "mag"),
        ("Jun", "giu"),
        ("Jul", "lug"),
        ("Aug", "ago"),
        ("Sep", "set"),
        ("Oct", "ott"),
        ("Nov", "nov"),
        ("Dec", "dic"),
        ("Mar", "mar"),
    ];
    s.split(' ')
        .map(|w| {
            let bare = w.trim_end_matches(',');
            match NAMES.iter().find(|(en, _)| *en == bare) {
                Some((_, it)) => format!("{it}{}", &w[bare.len()..]),
                None => t(w),
            }
        })
        .collect::<Vec<_>>()
        .join(" ")
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn notices_and_folders_are_italian() {
        assert_eq!(
            notice("Saved in the Outbox: it will be sent when you're back online"),
            "Salvato in Posta in uscita: verrà inviato quando sarai di nuovo online"
        );
        assert_eq!(folder("Inbox"), "Posta in arrivo");
        // A name the server gives stays.
        assert_eq!(folder("Posta inviata"), "Posta inviata");
        // Not in the catalog: as it is.
        assert_eq!(t("a server's own words"), "a server's own words");
    }

    #[test]
    fn templates_carry_their_values() {
        let c = catalog();
        // Every template of the catalog, its values given, comes back with them in Italian.
        let mut checked = 0;
        for (template, it) in c.templates.iter().take(400) {
            let sample: String = template
                .iter()
                .map(|p| match p {
                    Part::Text(t) => t.clone(),
                    Part::Value(n) => format!("«{n}»"),
                })
                .collect();
            let shown = t(&sample);
            for p in template {
                if let Part::Value(n) = p
                    && it.contains(&format!("{{{n}}}"))
                {
                    assert!(shown.contains(&format!("«{n}»")), "{sample:?} → {shown:?}");
                }
            }
            checked += 1;
        }
        assert!(checked > 50, "only {checked} templates");
    }

    #[test]
    fn commands_not_available_say_why_in_italian() {
        assert_eq!(error("not available: open a message first"), "Apri prima un messaggio");
        assert_eq!(error("not available: no message selected"), "Seleziona prima un messaggio");
        assert!(error("bad parameters: `key` is required").starts_with("Parametri non validi"));
    }

    #[test]
    fn dates_are_italian() {
        assert_eq!(date("Thu 20:06"), "gio 20:06");
        assert_eq!(date("Fri Nov 27"), "ven nov 27");
        assert_eq!(date("Wed 2026-10-14 14:05"), "mer 2026-10-14 14:05");
        assert_eq!(date("20:06"), "20:06");
    }

    #[test]
    fn a_password_notice_keeps_its_address() {
        let shown = notice("mario@libero.it needs its password");
        assert!(shown.starts_with("mario@libero.it"), "{shown}");
        assert_ne!(shown, "mario@libero.it needs its password");
    }
}

#[cfg(test)]
mod named {
    #[test]
    fn the_engine_is_named_as_the_app() {
        assert_eq!(super::t("MailCraft couldn't open the file"), "Deskloft couldn't open the file");
        assert!(!super::error("signing in with Microsoft isn't set up in this copy of MailCraft").contains("MailCraft"));
    }
}
