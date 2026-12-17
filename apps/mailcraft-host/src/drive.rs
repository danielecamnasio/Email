//! Drive: the files of the user's Nextcloud accounts, for the window's Drive app.
//!
//! Requests whose method starts with `drive.` come here, on a thread of their own, so a slow
//! server never holds the mail up; the answers go out on stdout like the others, by their id.
//! The accounts are listed in `drive.json` in the data folder; each one's app password is in the
//! system's keychain, never in a file.
//!
//! - `drive.accounts` → `{accounts: [{id, server, user, name}]}`
//! - `drive.add {server}`: Nextcloud's sign-in page opens in the browser (`openUrl`); answers
//!   `{account}` once the user has signed in there (up to 20 minutes).
//! - `drive.addPassword {server, user, password}`: with an app password made on Nextcloud's
//!   own page (Impostazioni personali › Sicurezza), for a server whose sign-in page can't be used.
//! - `drive.remove {account}`
//! - `drive.list {account, path}` → `{items, quota: {used, available}}`; `drive.shared {account}`
//!   and `drive.trash {account}` → `{items}`
//! - `drive.mkdir {account, path}`, `drive.delete {account, path}`, `drive.rename {account, from, to}`
//! - `drive.restore {account, trashId}`, `drive.deleteForever {account, trashId}`, `drive.emptyTrash {account}`
//! - `drive.download {account, path, to}` (a file on this computer), `drive.upload {account, from, folder}`
//! - `drive.explorer` → `{account, linked, folder, error}`: the account shown in File Explorer
//!   as "Drive" (null when none), whether it's linked now, its folder; `drive.explorerLink
//!   {account}` chooses one (only one at a time), `drive.explorerUnlink` none. Both are kept in
//!   `drive.json`; the link itself is made by another run of this program, `--drive-only`
//!   (`explorer_only`), which the app keeps running with its own icon by the clock, also
//!   without the window: it follows `drive.json` and says how it went in `drive-explorer.json`.

mod dav;
#[cfg(windows)]
mod explorer;
#[cfg(not(windows))]
#[path = "drive/explorer_off.rs"]
mod explorer;
mod login;

use std::path::{Path, PathBuf};
use std::sync::mpsc::{self, Sender};
use std::sync::{Arc, Mutex};

use serde_json::{Value, json};

use crate::protocol::Out;
use dav::Server;

/// How Deskloft names itself to Nextcloud: the name its list of connected devices shows.
pub(crate) const USER_AGENT: &str = "Deskloft";

/// The keychain entry the app passwords are kept under, one per account.
const KEYCHAIN: &str = "Deskloft Nextcloud";

/// One account, as `drive.json` keeps it.
#[derive(Clone, Debug, PartialEq)]
pub(crate) struct Account {
    pub id: String,
    pub server: String,
    pub user: String,
}

impl Account {
    fn json(&self) -> Value {
        let host = self.server.split("://").nth(1).unwrap_or(&self.server);
        json!({"id": self.id, "server": self.server, "user": self.user, "name": format!("{} · {host}", self.user)})
    }
}

/// Whether a request line is Drive's.
pub(crate) fn is_drive(line: &str) -> bool {
    // The method's value starts with `drive.`; the line is read whole by the worker.
    serde_json::from_str::<Value>(line).ok().and_then(|v| v.get("method").and_then(Value::as_str).map(|m| m.starts_with("drive."))).unwrap_or(false)
}

/// Drive's thread, taking request lines.
pub(crate) fn start(data: PathBuf) -> Sender<String> {
    let (tx, rx) = mpsc::channel::<String>();
    let state = Arc::new(Mutex::new(Drive::open(data)));
    std::thread::spawn(move || {
        for line in rx {
            let request: Value = serde_json::from_str(&line).unwrap_or(Value::Null);
            let id = request.get("id").cloned().unwrap_or(Value::Null);
            let method = request.get("method").and_then(Value::as_str).unwrap_or_default().to_string();
            let params = request.get("params").cloned().unwrap_or_else(|| json!({}));
            // Signing in waits for the user: on a thread of its own, the rest goes on.
            if method == "drive.add" {
                let state = Arc::clone(&state);
                std::thread::spawn(move || {
                    let answer = add_with_browser(&state, &params);
                    reply(id, answer);
                });
                continue;
            }
            let answer = std::panic::catch_unwind(std::panic::AssertUnwindSafe(|| match state.lock() {
                Ok(mut d) => d.handle(&method, &params),
                Err(_) => Err("Drive si è fermato.".into()),
            }))
            .unwrap_or_else(|_| Err("Drive si è fermato su questa richiesta.".into()));
            reply(id, answer);
        }
    });
    tx
}

fn reply(id: Value, answer: Result<Value, String>) {
    let line = match answer {
        Ok(ok) => json!({"id": id, "ok": ok}),
        Err(e) => json!({"id": id, "error": e}),
    };
    Out.line(&line);
}

fn add_with_browser(state: &Arc<Mutex<Drive>>, params: &Value) -> Result<Value, String> {
    let server = dav::server_address(text(params, "server"))?;
    let started = login::start(&server)?;
    Out.event(json!({"event": "openUrl", "url": started.login_url}));
    let done = login::finish(&started)?;
    // The address Nextcloud gives back is its own idea of itself; the one typed is what answered.
    let server = dav::server_address(&done.server).unwrap_or(server);
    let account = state.lock().map_err(|_| "Drive si è fermato.".to_string())?.add(&server, &done.user, &done.password)?;
    Out.event(json!({"event": "driveChanged"}));
    Ok(json!({"account": account}))
}

fn text<'a>(v: &'a Value, k: &str) -> &'a str {
    v.get(k).and_then(Value::as_str).unwrap_or_default()
}

pub(crate) struct Drive {
    data: PathBuf,
    accounts: Vec<Account>,
    /// The account File Explorer shows, as `drive.json` keeps it (kept when linking fails at a
    /// start, to try again at the next).
    explorer_account: Option<String>,
    explorer: Option<explorer::Link>,
}

impl Drive {
    pub(crate) fn open(data: PathBuf) -> Drive {
        let bytes = std::fs::read(data.join("drive.json")).ok();
        let accounts = bytes.as_deref().map(read_accounts).unwrap_or_default();
        let explorer_account = bytes.as_deref().and_then(read_explorer);
        Drive { data, accounts, explorer_account, explorer: None }
    }

    /// The account's files in File Explorer (any other account's link taken away first).
    fn link_explorer(&mut self, id: &str) -> Result<(), String> {
        let server = self.server(&json!({"account": id}))?;
        if self.explorer.as_ref().is_some_and(|l| l.account == id) {
            return Ok(());
        }
        drop(self.explorer.take());
        let id = id.to_string();
        let link = std::panic::catch_unwind(move || explorer::link(&id, server)).unwrap_or_else(|_| Err("Drive non si è collegato a Esplora file.".into()))?;
        self.explorer = Some(link);
        Ok(())
    }

    /// What the `--drive-only` run said last (`drive-explorer.json`), for the account chosen now.
    fn explorer_json(&self) -> Value {
        let said: Value = std::fs::read(self.data.join(EXPLORER_STATUS)).ok().and_then(|b| serde_json::from_slice(&b).ok()).unwrap_or(Value::Null);
        let current = said.get("account").and_then(Value::as_str) == self.explorer_account.as_deref();
        json!({
            "account": self.explorer_account,
            "linked": current && said.get("linked").and_then(Value::as_bool).unwrap_or(false),
            "error": if current { said.get("error").cloned().unwrap_or(Value::Null) } else { Value::Null },
            "folder": explorer::folder().ok().map(|p| p.display().to_string()),
        })
    }

    fn save(&self) -> Result<(), String> {
        let list: Vec<Value> = self.accounts.iter().map(|a| json!({"id": a.id, "server": a.server, "user": a.user})).collect();
        let file = self.data.join("drive.json");
        let new = self.data.join("drive.json.new");
        std::fs::write(&new, json!({"accounts": list, "explorer": self.explorer_account}).to_string()).and_then(|()| std::fs::rename(&new, &file)).map_err(|e| format!("Gli account di Drive non sono stati salvati: {e}"))
    }

    fn server(&self, params: &Value) -> Result<Server, String> {
        let id = text(params, "account");
        let a = self.accounts.iter().find(|a| a.id == id).ok_or("Account di Drive sconosciuto.")?;
        let password = crate::keychain::load(KEYCHAIN, &a.id).ok_or("La password di Nextcloud non c'è più: rimuovi l'account e aggiungilo di nuovo.")?;
        Ok(Server { base: a.server.clone(), user: a.user.clone(), password })
    }

    /// An account kept once the server has taken its sign-in.
    fn add(&mut self, server: &str, user: &str, password: &str) -> Result<Value, String> {
        if user.trim().is_empty() || password.is_empty() {
            return Err("Scrivi il nome utente e la password per le app.".into());
        }
        let s = Server { base: server.to_string(), user: user.trim().to_string(), password: password.to_string() };
        s.check()?;
        let host = server.split("://").nth(1).unwrap_or(server);
        let id = format!("nc:{}@{host}", s.user);
        crate::keychain::store(KEYCHAIN, &id, password)?;
        self.accounts.retain(|a| a.id != id);
        let account = Account { id, server: server.to_string(), user: s.user };
        let out = account.json();
        self.accounts.push(account);
        self.save()?;
        Ok(out)
    }

    pub(crate) fn handle(&mut self, method: &str, p: &Value) -> Result<Value, String> {
        let path = |k: &str| dav::clean(text(p, k));
        match method {
            "drive.accounts" => Ok(json!({"accounts": self.accounts.iter().map(Account::json).collect::<Vec<_>>()})),
            "drive.addPassword" => {
                let server = dav::server_address(text(p, "server"))?;
                let account = self.add(&server, text(p, "user"), text(p, "password"))?;
                Out.event(json!({"event": "driveChanged"}));
                Ok(json!({"account": account}))
            }
            "drive.remove" => {
                let id = text(p, "account").to_string();
                if self.explorer_account.as_deref() == Some(id.as_str()) {
                    self.explorer_account = None;
                }
                crate::keychain::remove(KEYCHAIN, &id);
                self.accounts.retain(|a| a.id != id);
                self.save()?;
                Out.event(json!({"event": "driveChanged"}));
                Ok(json!({}))
            }
            "drive.list" => {
                let (items, quota) = self.server(p)?.list(&path("path")?)?;
                Ok(json!({"items": items.iter().map(dav::Item::json).collect::<Vec<_>>(), "quota": {"used": quota.used, "available": quota.available}}))
            }
            "drive.shared" => Ok(json!({"items": self.server(p)?.shared_with_me()?})),
            "drive.trash" => Ok(json!({"items": self.server(p)?.trash()?})),
            "drive.mkdir" => self.server(p)?.mkdir(&path("path")?).map(|()| json!({})),
            "drive.delete" => self.server(p)?.delete(&path("path")?).map(|()| json!({})),
            "drive.rename" => self.server(p)?.rename(&path("from")?, &path("to")?).map(|()| json!({})),
            "drive.restore" => self.server(p)?.restore(&path("trashId")?).map(|()| json!({})),
            "drive.deleteForever" => self.server(p)?.delete_forever(&path("trashId")?).map(|()| json!({})),
            "drive.emptyTrash" => self.server(p)?.empty_trash().map(|()| json!({})),
            "drive.download" => {
                let to = text(p, "to");
                if to.is_empty() {
                    return Err("Manca dove salvare il file.".into());
                }
                let bytes = self.server(p)?.download(&path("path")?)?;
                write_file(Path::new(to), &bytes)?;
                Ok(json!({"path": to}))
            }
            "drive.upload" => {
                let from = PathBuf::from(text(p, "from"));
                let name = from.file_name().and_then(|n| n.to_str()).ok_or("File da caricare non valido.")?.to_string();
                let size = std::fs::metadata(&from).map_err(|e| format!("{}: {e}", from.display()))?.len();
                if size > dav::FILE_MAX as u64 {
                    return Err("Il file è troppo grande per caricarlo da qui (oltre 2 GB).".into());
                }
                let bytes = std::fs::read(&from).map_err(|e| format!("{}: {e}", from.display()))?;
                let folder = path("folder")?;
                let to = if folder.is_empty() { name } else { format!("{folder}/{name}") };
                self.server(p)?.upload(&to, bytes)?;
                Ok(json!({"path": to}))
            }
            "drive.explorer" => Ok(self.explorer_json()),
            "drive.explorerLink" => {
                let id = text(p, "account").to_string();
                if !self.accounts.iter().any(|a| a.id == id) {
                    return Err("Account di Drive sconosciuto.".into());
                }
                self.explorer_account = Some(id);
                self.save()?;
                Ok(self.explorer_json())
            }
            "drive.explorerUnlink" => {
                self.explorer_account = None;
                self.save()?;
                Ok(self.explorer_json())
            }
            other => Err(format!("metodo sconosciuto `{other}`")),
        }
    }
}

/// The accounts `drive.json` lists; a damaged file lists none (and is rewritten at the next change).
pub(crate) fn read_accounts(bytes: &[u8]) -> Vec<Account> {
    let v: Value = serde_json::from_slice(bytes).unwrap_or(Value::Null);
    v.get("accounts")
        .and_then(Value::as_array)
        .map(|list| {
            list.iter()
                .filter_map(|a| {
                    Some(Account { id: a.get("id")?.as_str()?.to_string(), server: a.get("server")?.as_str()?.to_string(), user: a.get("user")?.as_str()?.to_string() })
                })
                .collect()
        })
        .unwrap_or_default()
}

/// What the `--drive-only` run writes after each change: `{account, linked, error}`.
const EXPLORER_STATUS: &str = "drive-explorer.json";

/// Drive in File Explorer alone, for the app's `--drive-only` run: the account `drive.json`
/// names linked (and linked again, or taken away, when the file changes), until the app
/// closes this program's stdin. A second run while one runs leaves at once (`drive-explorer.lock`).
pub(crate) fn explorer_only(data: &Path) -> Result<(), String> {
    let _lock = match only_one(data) {
        Some(lock) => lock,
        None => return Ok(()),
    };
    // The app closing stdin (or going away) ends this run.
    let (done_tx, done_rx) = mpsc::channel::<()>();
    std::thread::spawn(move || {
        let mut sink = Vec::new();
        let _ = std::io::Read::read_to_end(&mut std::io::stdin(), &mut sink);
        let _ = done_tx.send(());
    });
    let mut d = Drive::open(data.to_path_buf());
    let mut stamp = None;
    let mut tried = std::time::Instant::now();
    loop {
        let now = std::fs::metadata(data.join("drive.json")).and_then(|m| m.modified()).ok();
        // Not linked (offline at start, Windows said no): tried again every minute.
        let retry = d.explorer.is_none() && d.explorer_account.is_some() && tried.elapsed() >= std::time::Duration::from_secs(60);
        if now != stamp || retry {
            stamp = now;
            tried = std::time::Instant::now();
            d = Drive { explorer: d.explorer.take(), ..Drive::open(data.to_path_buf()) };
            let wanted = d.explorer_account.clone();
            let result = match &wanted {
                Some(id) if d.accounts.iter().any(|a| &a.id == id) => d.link_explorer(id),
                _ => explorer::unlink(d.explorer.take()),
            };
            let status = json!({"account": wanted, "linked": d.explorer.is_some(), "error": result.err()});
            let _ = std::fs::write(data.join(EXPLORER_STATUS), status.to_string());
            if wanted.is_none() {
                // Nothing to show: this run's work is over.
                return Ok(());
            }
        }
        match done_rx.recv_timeout(std::time::Duration::from_secs(3)) {
            Err(mpsc::RecvTimeoutError::Timeout) => {}
            _ => return Ok(()),
        }
    }
}

/// This run's claim on Drive in File Explorer: a file kept open without sharing; `None` when
/// another run holds it.
#[cfg(windows)]
fn only_one(data: &Path) -> Option<std::fs::File> {
    use std::os::windows::fs::OpenOptionsExt;
    std::fs::OpenOptions::new().write(true).create(true).truncate(false).share_mode(0).open(data.join("drive-explorer.lock")).ok()
}

#[cfg(not(windows))]
fn only_one(data: &Path) -> Option<std::fs::File> {
    std::fs::OpenOptions::new().write(true).create(true).truncate(false).open(data.join("drive-explorer.lock")).ok()
}

/// The account `drive.json` says File Explorer shows.
pub(crate) fn read_explorer(bytes: &[u8]) -> Option<String> {
    let v: Value = serde_json::from_slice(bytes).ok()?;
    v.get("explorer").and_then(Value::as_str).filter(|s| !s.is_empty()).map(str::to_string)
}

/// A downloaded file written beside its place and moved there whole.
fn write_file(to: &Path, bytes: &[u8]) -> Result<(), String> {
    let part = to.with_extension("part-deskloft");
    std::fs::write(&part, bytes).and_then(|()| std::fs::rename(&part, to)).map_err(|e| {
        let _ = std::fs::remove_file(&part);
        format!("{}: {e}", to.display())
    })
}

#[cfg(test)]
mod tests;
