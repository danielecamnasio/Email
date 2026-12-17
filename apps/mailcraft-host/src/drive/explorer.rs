//! Drive in File Explorer (Windows): one Nextcloud account's files under "Drive" in Explorer's
//! navigation pane, as OneDrive and iCloud Drive show theirs, through Windows' Cloud Files API
//! (the `cloud-filter` crate, MIT, after its SFTP example).
//!
//! The folder is `%USERPROFILE%\Deskloft Drive`, registered as a sync root named "Drive" with
//! Drive's icon. Its files are placeholders: listed without their contents (the cloud beside
//! the name), downloaded when opened (the green tick), freed again by Windows or by "Libera
//! spazio", kept by "Mantieni sempre sul dispositivo". What changes here is sent to Nextcloud,
//! in order, by one worker thread; every minute the worker also brings in what changed on the
//! server. A file changed on both sides is kept twice: this computer's version goes up as
//! "nome (conflitto PC …).ext", and the server's takes its place here.
//!
//! The files are there only while Deskloft runs (its engine is the provider), as with the other
//! services: Explorer says the provider isn't running otherwise.

mod files;
mod filter;
mod poll;
mod worker;

use std::path::{Component, Path, PathBuf, Prefix};
use std::sync::Arc;

use cloud_filter::filter::{StateWatchEvent, SyncFilter};
use cloud_filter::root::{Connection, HydrationPolicy, HydrationType, PopulationType, SecurityId, Session, SyncRootId, SyncRootIdBuilder, SyncRootInfo};

use super::dav::Server;
use files::Files;
use filter::Filter;

/// The provider's name in the sync root's id (`Deskloft!<SID>!Drive`).
const PROVIDER: &str = "Deskloft";
/// The one root: Deskloft links one account to Explorer.
const ACCOUNT_NAME: &str = "Drive";
/// The folder under the user's own folder.
const FOLDER: &str = "Deskloft Drive";

/// The account linked to Explorer, while it is: dropping it disconnects (the files stay
/// registered, for the next start).
pub(crate) struct Link {
    pub(crate) account: String,
    pub(crate) root: PathBuf,
    _connection: Connection<Filter>,
}

/// Where the files are: `%USERPROFILE%\Deskloft Drive`.
pub(crate) fn folder() -> Result<PathBuf, String> {
    let home = std::env::var_os("USERPROFILE").ok_or("La cartella dell'utente di Windows non è nota.")?;
    Ok(PathBuf::from(home).join(FOLDER))
}

fn root_id() -> Result<SyncRootId, String> {
    let sid = SecurityId::current_user().map_err(|e| format!("Windows non dice chi è l'utente: {e}"))?;
    Ok(SyncRootIdBuilder::new(PROVIDER).user_security_id(sid).account_name(ACCOUNT_NAME).build())
}

/// The account's files linked to Explorer: the folder registered (made empty first when it
/// held something else: that is moved aside, never deleted) and the provider connected.
pub(crate) fn link(account: &str, server: Server) -> Result<Link, String> {
    if !cloud_filter::root::is_supported().unwrap_or(false) {
        return Err("Questa versione di Windows non permette di mostrare Drive in Esplora file.".into());
    }
    let wanted = folder()?;
    let id = root_id()?;
    let registered = id.is_registered().unwrap_or(false);
    let same = registered && id.info().is_ok_and(|info| info.blob() == account.as_bytes() && same_path(&info.path(), &wanted));
    if registered && !same {
        // Another account's (or another folder's) registration: dropped, its files kept as files.
        id.unregister().map_err(|e| format!("Drive non si è staccato da Esplora file: {e}"))?;
    }
    if !same {
        make_empty(&wanted)?;
        id.register(root_info(&wanted, account, &server)?).map_err(|e| format!("Drive non si è aggiunto a Esplora file: {e}"))?;
    }
    let root = canonical(&wanted)?;
    dress(&root);
    let files = Arc::new(Files::new(server, root.clone()));
    let connection = Session::new().connect(&root, Filter::new(files)).map_err(|e| format!("Drive non si è collegato a Esplora file: {e}"))?;
    // What changed while Deskloft was closed, now that the watcher runs.
    connection.filter().state_changed(StateWatchEvent::Changed(vec![root.clone()]));
    Ok(Link { account: account.to_string(), root, _connection: connection })
}

/// Explorer's Drive taken away: disconnected and unregistered. Files downloaded here stay in
/// the folder as ordinary files; those only listed (not downloaded) go with the registration.
pub(crate) fn unlink(link: Option<Link>) -> Result<(), String> {
    drop(link);
    let id = root_id()?;
    if id.is_registered().unwrap_or(false) {
        id.unregister().map_err(|e| format!("Drive non si è staccato da Esplora file: {e}"))?;
    }
    Ok(())
}

fn root_info(path: &Path, account: &str, server: &Server) -> Result<SyncRootInfo, String> {
    let icon = std::env::current_exe().ok().and_then(|exe| exe.parent().map(|dir| dir.join("Assets").join("DriveRail.ico")));
    let mut info = SyncRootInfo::default()
        .with_display_name("Drive")
        .with_hydration_type(HydrationType::Full)
        .with_hydration_policy(HydrationPolicy::AutoDehydrationAllowed)
        .with_allow_pinning(true)
        .with_population_type(PopulationType::Full)
        .with_version(env!("CARGO_PKG_VERSION"))
        .with_blob(account.as_bytes());
    if let Some(icon) = icon.filter(|i| i.exists()) {
        info = info.with_icon(format!("{},0", icon.display()));
    }
    // Explorer's "Cestino online": Nextcloud's own trash, in the browser.
    if let Ok(with_bin) = info.clone().with_recycle_bin_uri(format!("{}/index.php/apps/files/trashbin", server.base)) {
        info = with_bin;
    }
    info.with_path(path).map_err(|e| format!("La cartella di Drive non va bene per Esplora file: {e}"))
}

/// The folder's own icon in the user's folder (Deskloft's violet folder with the cloud): a
/// `desktop.ini` naming it (hidden and system, never sent to the server: `files::scratch`)
/// and the folder read-only, which is how Windows knows to read it.
fn dress(root: &Path) {
    let Some(icon) = std::env::current_exe().ok().and_then(|exe| exe.parent().map(|dir| dir.join("Assets").join("DriveFolder.ico"))) else { return };
    if !icon.exists() {
        return;
    }
    let ini = root.join("desktop.ini");
    let text = format!("[.ShellClassInfo]\r\nIconResource={},0\r\n", icon.display());
    if std::fs::read_to_string(&ini).is_ok_and(|t| t == text) {
        return;
    }
    // A desktop.ini already there is hidden and system: attrib lets it be rewritten.
    let _ = std::process::Command::new("attrib").args(["-h", "-s", "-r"]).arg(&ini).output();
    if std::fs::write(&ini, text).is_err() {
        return;
    }
    let _ = std::process::Command::new("attrib").args(["+h", "+s"]).arg(&ini).output();
    let _ = std::process::Command::new("attrib").arg("+r").arg(root).output();
}

/// The folder there and empty: a folder holding something (a registration that went away,
/// a folder of the user's own) is renamed beside it, "Deskloft Drive (copia 2)".
fn make_empty(path: &Path) -> Result<(), String> {
    if path.exists() {
        // Empty but for its icon (`dress`).
        let empty = std::fs::read_dir(path).map(|d| d.flatten().all(|e| e.file_name().eq_ignore_ascii_case("desktop.ini"))).unwrap_or(false);
        if empty {
            return Ok(());
        }
        let parent = path.parent().ok_or("La cartella di Drive non va bene.")?;
        let aside = (2..1000).map(|n| parent.join(format!("{FOLDER} (copia {n})"))).find(|p| !p.exists()).ok_or("Ci sono troppe copie della cartella di Drive.")?;
        std::fs::rename(path, &aside).map_err(|e| format!("La cartella {} non si è potuta spostare: {e}", path.display()))?;
    }
    std::fs::create_dir_all(path).map_err(|e| format!("La cartella {} non si è potuta creare: {e}", path.display()))
}

fn same_path(a: &Path, b: &Path) -> bool {
    match (canonical(a), canonical(b)) {
        (Ok(a), Ok(b)) => a.to_string_lossy().eq_ignore_ascii_case(&b.to_string_lossy()),
        _ => a.to_string_lossy().eq_ignore_ascii_case(&b.to_string_lossy()),
    }
}

/// The path as the callbacks give paths: `C:\…`, not `\\?\C:\…`.
pub(super) fn canonical(path: &Path) -> Result<PathBuf, String> {
    let full = std::fs::canonicalize(path).map_err(|e| format!("{}: {e}", path.display()))?;
    let Some(Component::Prefix(prefix)) = full.components().next() else { return Ok(full) };
    let mut out = match prefix.kind() {
        Prefix::VerbatimDisk(drive) => PathBuf::from(format!("{}:\\", char::from(drive))),
        Prefix::VerbatimUNC(server, share) => PathBuf::from(r"\\").join(server).join(share),
        _ => return Ok(full),
    };
    out.extend(full.components().skip(2));
    Ok(out)
}
