//! The window's state as JSON: what the front end draws, read fresh after each change.

use mailcraft_engine::Session;

use crate::italiano;
use mailcraft_engine::model::dates::list_time;
use mailcraft_engine::model::summary::Summary;
use serde_json::{Value, json};

/// The most rows sent at once: a folder of a hundred thousand messages isn't one line of JSON.
pub(crate) const ROWS_MAX: usize = 2000;

/// Accounts and folders, the list (its rows, selection and focus), the open message's key, the
/// open message being written, and the status bar's newest notice.
pub(crate) fn snapshot(s: &mut Session) -> Value {
    let mut accounts = s.run("account.list", &json!({})).unwrap_or_else(|_| json!([]));
    in_italian(&mut accounts);
    let rows: Vec<Value> = s.list.iter().take(ROWS_MAX).map(|m| row(s, m)).collect();
    let compose = s.compose.as_ref().map(|c| {
        json!({"id": c.id, "account": c.account, "from": c.from, "to": c.to, "cc": c.cc, "bcc": c.bcc, "subject": c.subject, "body": c.body,
               "attachments": c.attachments.iter().map(|a| json!({"name": a.name, "size": a.data.len()})).collect::<Vec<_>>(),
               "mode": c.mode, "sending": c.sending, "error": c.error, "showBcc": c.show_bcc, "saved": c.draft.is_some()})
    });
    json!({
        "revision": s.revision,
        "accounts": accounts,
        "view": s.view,
        "search": s.search.as_ref().map(|(q, _)| q.clone()),
        "rows": rows,
        "total": s.list.len(),
        "selection": s.selection.iter().map(|k| k.to_id()).collect::<Vec<_>>(),
        "focus": s.focus.as_ref().map(|k| k.to_id()),
        "reading": s.reading.as_ref().map(|r| {
            // Its web pictures: how many, whether they may load and how many came (the page is
            // built again when that changes).
            let remote = s.remote_pictures();
            let ready = remote.iter().filter(|u| matches!(s.pictures.get(*u), Some(mailcraft_engine::Picture::Ready(_)))).count();
            json!({"key": r.key.to_id(), "error": r.error, "pictures": {"remote": remote.len(), "ready": ready, "allowed": s.pictures_allowed()}})
        }),
        "compose": compose,
        "notice": s.notices.last().map(|n| json!({"text": italiano::notice(&n.text), "error": n.error})),
        "canUndo": !s.undo.is_empty(),
        "accountCheck": s.account_check().map(|c| {
            let mut v = json!({
                "check": c.check, "email": c.email, "incoming": c.incoming, "outgoing": c.outgoing,
                "done": c.done(), "passed": c.passed(), "mayAddAnyway": c.may_add_anyway(),
            });
            for side in ["incoming", "outgoing"] {
                translate_error(v.get_mut(side));
            }
            v
        }),
        "oauth": s.oauth_available,
        // How the list is shown, for the ribbon's View tab to tick what's chosen.
        "settings": {
            "filter": s.filter,
            "arrange": s.prefs.arrange,
            "reverse": s.prefs.reverse_sort,
            "focused": s.prefs.focused_inbox,
            "focusOther": s.focus_other,
            "classicRibbon": s.prefs.classic_ribbon,
        },
        "categories": s.prefs.categories.iter().map(|c| json!({"name": c.name, "label": italiano::category(&c.name), "color": c.color})).collect::<Vec<_>>(),
    })
}

/// One row of the message list.
fn row(s: &Session, m: &Summary) -> Value {
    let from = if m.from.name.is_empty() { m.from.email.clone() } else { m.from.name.clone() };
    json!({
        "key": m.key.to_id(),
        "from": from,
        "subject": m.subject,
        "preview": m.preview,
        "date": m.date,
        "when": italiano::date(&list_time(m.date, &s.clock)),
        "unread": !m.flags.seen,
        "flagged": m.flags.flagged,
        "answered": m.flags.answered,
        "attachments": m.has_attachments,
        "importance": m.importance,
        "pinned": m.flags.has(mailcraft_engine::model::PINNED),
        "categories": s.categories_of(m).iter().map(|c| json!({"label": italiano::category(&c.name), "color": c.color})).collect::<Vec<_>>(),
    })
}

/// A message just come, as a notification says it: who from, its subject, its first words.
pub(crate) fn notice_row(m: &Summary) -> Value {
    let from = if m.from.name.is_empty() { m.from.email.clone() } else { m.from.name.clone() };
    json!({"key": m.key.to_id(), "from": from, "subject": m.subject, "preview": m.preview})
}

/// The accounts' special folders' names and their connections' errors in Italian.
fn in_italian(accounts: &mut Value) {
    let Some(list) = accounts.as_array_mut() else { return };
    for a in list {
        translate_error(a.get_mut("status"));
        let Some(folders) = a.get_mut("folders").and_then(Value::as_array_mut) else { continue };
        for f in folders {
            let special = f.get("role").and_then(Value::as_str).is_some_and(|r| !r.is_empty() && r != "other");
            if special && let Some(name) = f.get("name").and_then(Value::as_str) {
                let it = italiano::folder(name);
                f["name"] = Value::String(it);
            }
        }
    }
}

/// An `error` field, where there is one, in Italian.
fn translate_error(v: Option<&mut Value>) {
    if let Some(v) = v
        && let Some(e) = v.get("error").and_then(Value::as_str)
    {
        let it = italiano::error(e);
        v["error"] = Value::String(it);
    }
}
