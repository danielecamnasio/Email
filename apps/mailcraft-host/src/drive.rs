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
//! - `drive.explorer` → `{account, folder}`: the account shown in File Explorer as "Drive"
//!   (null when none) and its folder; `drive.explorerLink {account}` links one (only one at a
//!   time), `drive.explorerUnlink` takes it away. The link is kept in `drive.json` and made
//!   again at every start (`explorer.rs`).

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
        let mut d = Drive { data, accounts, explorer_account, explorer: None };
        if let Some(id) = d.explorer_account.clone() {
            // Linked again as at the last start; a failure is said in the window when asked.
            match d.link_explorer(&id) {
                Ok(()) => {}
                Err(e) => eprintln!("Drive in Esplora file: {e}"),
            }
        }
        d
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

    fn explorer_json(&self) -> Value {
        json!({
            "account": self.explorer_account,
            "linked": self.explorer.is_some(),
            "folder": self.explorer.as_ref().map(|l| l.root.display().to_string()).or_else(|| explorer::folder().ok().map(|p| p.display().to_string())),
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
                    explorer::unlink(self.explorer.take())?;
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
                if self.explorer_account.as_deref().is_some_and(|a| a != id) {
                    explorer::unlink(self.explorer.take())?;
                }
                self.link_explorer(&id)?;
                self.explorer_account = Some(id);
                self.save()?;
                Ok(self.explorer_json())
            }
            "drive.explorerUnlink" => {
                explorer::unlink(self.explorer.take())?;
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
