//! The window's state as JSON: what the front end draws, read fresh after each change.

use mailcraft_engine::Row;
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
    // The certificates each account trusts besides the usual authorities, to stop trusting one.
    if let Some(list) = accounts.as_array_mut() {
        for a in list.iter_mut() {
            let id = a.get("account").and_then(Value::as_str).unwrap_or_default().to_string();
            let certs: Vec<Value> = s
                .trusted_certificates(&id)
                .into_iter()
                .map(|c| json!({"fingerprint": c.fingerprint, "name": c.name.as_ref().map(|n| n.0.clone()), "issuer": c.name.map(|n| n.1)}))
                .collect();
            if let Some(o) = a.as_object_mut() {
                o.insert("certificates".into(), json!(certs));
            }
        }
    }
    let rows = rows(s);
    let compose = s.compose.as_ref().map(|c| {
        json!({"id": c.id, "account": c.account, "from": c.from, "to": c.to, "cc": c.cc, "bcc": c.bcc, "subject": c.subject, "body": c.body,
               "attachments": c.attachments.iter().map(|a| json!({"name": a.name, "size": a.data.len()})).collect::<Vec<_>>(),
               "mode": c.mode, "sending": c.sending, "error": c.error, "showBcc": c.show_bcc, "saved": c.draft.is_some()})
    });
    json!({
        "revision": s.revision,
        "accounts": accounts,
        // Favorites at the top of the folder pane: All Inboxes, All Sent and the folders chosen.
        "favorites": {
            "show": s.prefs.show_favorites,
            "allInboxes": s.prefs.all_inboxes,
            "allSent": s.prefs.all_sent,
            "folders": s.favorites().iter().map(|f| json!({"account": f.account, "folder": f.folder})).collect::<Vec<_>>(),
        },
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
            // With conversations on: the other messages of its conversation, oldest first.
            let thread: Vec<Value> = r
                .thread
                .iter()
                .filter(|k| **k != r.key)
                .filter_map(|k| s.list.iter().find(|m| &m.key == k))
                .map(|m| row(s, m))
                .collect();
            json!({"key": r.key.to_id(), "error": r.error, "pictures": {"remote": remote.len(), "ready": ready, "allowed": s.pictures_allowed()}, "thread": thread})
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
        "settings": settings(s),
        "calendars": calendars(s),
        "categories": s.prefs.categories.iter().map(|c| json!({"name": c.name, "label": italiano::category(&c.name), "color": c.color})).collect::<Vec<_>>(),
    })
}

/// The list's rows as the engine lays them out: headings (a date's, a sender's…) and messages,
/// each conversation one row (its newest message, with how many it holds) when they're grouped.
/// Rows under a heading folded away aren't sent.
fn rows(s: &Session) -> Vec<Value> {
    let mut out = Vec::new();
    let laid = s.rows();
    if laid.is_empty() {
        return s.list.iter().take(ROWS_MAX).map(|m| row(s, m)).collect();
    }
    for (n, r) in laid.iter().enumerate() {
        if out.len() >= ROWS_MAX {
            break;
        }
        match r {
            Row::Header(h) => out.push(json!({"key": format!("heading:{n}"), "heading": capital(&italiano::t(h))})),
            Row::Group(name) => {
                out.push(json!({"key": format!("heading:{n}"), "heading": if name.is_empty() { "(nessuno)".to_string() } else { name.clone() }}))
            }
            Row::Message { index, count, unread } => {
                if let Some(m) = s.list.get(*index) {
                    let mut v = row(s, m);
                    v["count"] = json!(count);
                    v["unreadCount"] = json!(unread);
                    out.push(v);
                }
            }
            Row::Folded { .. } => {}
        }
    }
    out
}

/// `s` with its first letter a capital (a weekday's heading: `martedì` → `Martedì`).
fn capital(s: &str) -> String {
    let mut c = s.chars();
    c.next().map(|f| f.to_uppercase().chain(c).collect()).unwrap_or_default()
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
        "size": m.size,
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

/// The options the window shows and changes, in two parts (one json! of them all runs past
/// the macro's recursion limit).
fn settings(s: &Session) -> Value {
    let mut first = json!({
            "filter": s.filter,
            "arrange": s.prefs.arrange,
            "reverse": s.prefs.reverse_sort,
            "focused": s.prefs.focused_inbox,
            "focusOther": s.focus_other,
            "classicRibbon": s.prefs.classic_ribbon,
            "conversations": s.prefs.conversations,
            "groups": s.prefs.groups,
            "compact": s.prefs.compact,
            "preview": s.prefs.show_preview,
            // What the list's rows show (the single-line list's columns, which they follow).
            "listColumns": mailcraft_engine::ListColumn::ALL.iter().filter(|c| s.prefs.list_columns.shown(**c)).map(|c| c.code()).collect::<Vec<_>>(),
            "notify": s.prefs.notify,
            "notifyOther": s.prefs.notify_other,
            "notifySound": s.prefs.notify_sound,
            "closeToTray": s.prefs.close_to_tray,
            "startInTray": s.prefs.start_in_tray,
            "trayUnread": s.prefs.tray_unread,
    });
    let second = json!({
            "composeHtml": s.prefs.compose_html,
            "composeFont": s.prefs.compose_font,
            "composeSize": s.prefs.compose_size,
            "attachmentReminder": s.prefs.attachment_reminder,
            "ctrlEnter": s.prefs.ctrl_enter,
            "undoSend": s.prefs.undo_send_secs,
            "saveDrafts": s.prefs.save_drafts_minutes,
            "startIn": s.prefs.start_in,
            "workOffline": s.prefs.work_offline,
            "firstDay": s.prefs.first_day,
            "workTime": s.prefs.work_time,
            "weekNumbers": s.prefs.calendar_week_numbers,
            "sideBySide": s.prefs.calendars_side_by_side,
            "folderDensity": s.prefs.folder_density,
            "striped": s.prefs.striped_list,
            "textSize": s.prefs.text_size,
    });
    if let (Value::Object(a), Value::Object(b)) = (&mut first, second) {
        a.extend(b);
    }
    first
}

/// Every account's calendars: their name, the colour chosen for one (0 to 7, red, orange,
/// green, blue, purple, yellow, teal, pink) and whether it's shown.
fn calendars(s: &Session) -> Vec<Value> {
    let mut out = Vec::new();
    let mut accounts: Vec<&String> = s.pim.keys().collect();
    accounts.sort();
    for account in accounts {
        let Some(p) = s.pim.get(account) else { continue };
        for c in &p.calendars {
            out.push(json!({
                "account": account,
                "id": c.id,
                "name": c.name,
                "color": p.chosen_colors.get(&c.id),
                "readOnly": c.read_only,
                "shown": !s.prefs.hidden_calendars.contains(&format!("{account}/{}", c.id)),
            }));
        }
    }
    out
}

/// A contact as the form shows it: its name's parts, each address, number, page and chat with
/// its kind, where they live, the dates, the work, the notes, and whether it has a picture
/// (as a data address).
pub(crate) fn contact(s: &Session, uid: &str) -> Result<Value, String> {
    let p = s.find_person(uid).ok_or_else(|| format!("no contact `{uid}`"))?;
    let c = p.card;
    let typed = |l: &[mailcraft_engine::model::pim::vcard::Typed]| l.iter().map(|t| json!({"value": t.value, "kind": t.kind})).collect::<Vec<_>>();
    let photo = s.contact_photo(uid).map(|b| {
        let kind = if b.starts_with(&[0xFF, 0xD8]) { "jpeg" } else { "png" };
        format!("data:image/{kind};base64,{}", base64(&b))
    });
    Ok(json!({
        "uid": c.uid, "account": p.account, "book": p.book, "readOnly": s.person_read_only(uid),
        "name": c.display(), "given": c.given, "middle": c.middle(), "family": c.family, "prefix": c.prefix(), "suffix": c.suffix(),
        "nickname": c.nickname(),
        "emails": typed(&c.emails), "phones": typed(&c.phones), "webPages": typed(&c.urls()), "ims": typed(&c.ims()),
        "addresses": c.addresses.iter().map(|a| json!({"kind": a.kind, "street": a.street, "city": a.city, "region": a.region, "postcode": a.postcode, "country": a.country})).collect::<Vec<_>>(),
        "birthday": c.birthday, "anniversary": c.anniversary(),
        "org": c.org, "department": c.department, "title": c.title, "profession": c.role(),
        "categories": c.categories(), "note": c.note, "photo": photo,
    }))
}

/// Standard base64 with padding (RFC 4648), for a picture's data address.
fn base64(data: &[u8]) -> String {
    const ABC: &[u8; 64] = b"ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
    let mut out = String::with_capacity(data.len().div_ceil(3) * 4);
    for chunk in data.chunks(3) {
        let b = [chunk.first().copied().unwrap_or(0), chunk.get(1).copied().unwrap_or(0), chunk.get(2).copied().unwrap_or(0)];
        let n = (u32::from(b[0]) << 16) | (u32::from(b[1]) << 8) | u32::from(b[2]);
        for i in 0..4 {
            if i <= chunk.len() {
                out.push(char::from(ABC.get(((n >> (18 - 6 * i)) & 63) as usize).copied().unwrap_or(b'A')));
            } else {
                out.push('=');
            }
        }
    }
    out
}

#[cfg(test)]
mod tests {
    #[test]
    fn base64_is_the_rfcs() {
        assert_eq!(super::base64(b""), "");
        assert_eq!(super::base64(b"f"), "Zg==");
        assert_eq!(super::base64(b"fo"), "Zm8=");
        assert_eq!(super::base64(b"foobar"), "Zm9vYmFy");
    }
}
