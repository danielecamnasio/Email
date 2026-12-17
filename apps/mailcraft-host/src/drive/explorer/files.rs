//! What the provider's callbacks and its worker share: the server, the folder, the renames
//! not yet made on the server, and how a server item becomes a placeholder (its blob keeps the
//! version it came as, to know later whether the server's has changed).

use std::collections::HashMap;
use std::os::windows::fs::OpenOptionsExt;
use std::path::{Component, Path, PathBuf};
use std::sync::Mutex;

use cloud_filter::metadata::Metadata;
use cloud_filter::placeholder::Placeholder;
use cloud_filter::placeholder_create_info::PlaceholderCreateInfo;
use cloud_filter::utility::FileTime;

use super::super::dav::{Item, Server};

/// `FILE_FLAG_BACKUP_SEMANTICS`: a handle on a folder as on a file.
const BACKUP_SEMANTICS: u32 = 0x0200_0000;

pub(super) struct Files {
    pub(super) server: Server,
    pub(super) root: PathBuf,
    /// Local renames the server hasn't had yet: new local path → old local path. A download
    /// meanwhile still reads the old name.
    renames: Mutex<HashMap<PathBuf, PathBuf>>,
}

impl Files {
    pub(super) fn new(server: Server, root: PathBuf) -> Files {
        Files { server, root, renames: Mutex::new(HashMap::new()) }
    }

    /// The path under the root, `/` between its parts ("" for the root); `None` outside it or
    /// for a name the server can't take.
    pub(super) fn relative(&self, local: &Path) -> Option<String> {
        let rest = strip_root(local, &self.root)?;
        let mut parts = Vec::new();
        for c in rest.components() {
            match c {
                Component::Normal(name) => parts.push(name.to_str()?.to_string()),
                _ => return None,
            }
        }
        Some(parts.join("/"))
    }

    /// The server path for a local path, through any rename the server hasn't had yet.
    pub(super) fn remote(&self, local: &Path) -> Option<String> {
        let renames = self.renames.lock().unwrap_or_else(std::sync::PoisonError::into_inner);
        let source = local
            .ancestors()
            .find_map(|target| {
                let old = renames.get(target)?;
                local.strip_prefix(target).ok().map(|rest| old.join(rest))
            })
            .unwrap_or_else(|| local.to_path_buf());
        drop(renames);
        self.relative(&source)
    }

    pub(super) fn local(&self, remote: &str) -> PathBuf {
        let mut p = self.root.clone();
        for seg in remote.split('/').filter(|s| !s.is_empty()) {
            p.push(seg);
        }
        p
    }

    pub(super) fn add_rename(&self, source: PathBuf, target: PathBuf) {
        self.renames.lock().unwrap_or_else(std::sync::PoisonError::into_inner).insert(target, source);
    }

    pub(super) fn end_rename(&self, target: &Path) {
        self.renames.lock().unwrap_or_else(std::sync::PoisonError::into_inner).remove(target);
    }

    /// Whether a rename not yet on the server touches this path (inside or above it).
    pub(super) fn rename_pending(&self, path: &Path) -> bool {
        self.renames
            .lock()
            .unwrap_or_else(std::sync::PoisonError::into_inner)
            .iter()
            .any(|(target, source)| [source, target].into_iter().any(|e| path.starts_with(e) || e.starts_with(path)))
    }
}

/// `local` under `root`, compared without regard to letter case (Windows' own way).
fn strip_root<'a>(local: &'a Path, root: &Path) -> Option<&'a Path> {
    if let Ok(rest) = local.strip_prefix(root) {
        return Some(rest);
    }
    let mut l = local.components();
    for r in root.components() {
        let c = l.next()?;
        if !c.as_os_str().to_string_lossy().eq_ignore_ascii_case(&r.as_os_str().to_string_lossy()) {
            return None;
        }
    }
    Some(l.as_path())
}

/// The version a placeholder came as, kept in its blob: `deskloft1`, path, etag, modified, size.
#[derive(Debug, Default, PartialEq)]
pub(super) struct Kept {
    pub(super) path: String,
    pub(super) etag: String,
}

pub(super) fn blob(item: &Item) -> Vec<u8> {
    format!("deskloft1\n{}\n{}\n{}\n{}", item.path, item.etag, item.modified, item.size).into_bytes()
}

pub(super) fn kept(blob: &[u8]) -> Option<Kept> {
    let text = std::str::from_utf8(blob).ok()?;
    let mut lines = text.split('\n');
    if lines.next()? != "deskloft1" {
        return None;
    }
    Some(Kept { path: lines.next()?.to_string(), etag: lines.next()?.to_string() })
}

pub(super) fn metadata(item: &Item) -> Metadata {
    let when = FileTime::from_unix_time(item.modified, 0).unwrap_or_default();
    let m = if item.folder { Metadata::directory() } else { Metadata::file().size(item.size) };
    m.written(when).changed(when).created(when).accessed(when)
}

/// A server item as a placeholder named `name`, in sync, with its version kept.
pub(super) fn placeholder(item: &Item, name: &str) -> PlaceholderCreateInfo {
    PlaceholderCreateInfo::new(name).metadata(metadata(item)).mark_in_sync().blob(blob(item))
}

/// The item's name, if Windows can have a file by that name.
pub(super) fn windows_name(item: &Item) -> Option<&str> {
    let name = item.path.rsplit('/').next()?;
    let bad = name.is_empty()
        || name.ends_with('.')
        || name.ends_with(' ')
        || name.chars().any(|c| c.is_control() || "<>:\"/\\|?*".contains(c))
        || {
            let stem = name.split('.').next().unwrap_or_default().to_ascii_uppercase();
            matches!(stem.as_str(), "CON" | "PRN" | "AUX" | "NUL" | "COM1" | "COM2" | "COM3" | "COM4" | "COM5" | "COM6" | "COM7" | "COM8" | "COM9" | "LPT1" | "LPT2" | "LPT3" | "LPT4" | "LPT5" | "LPT6" | "LPT7" | "LPT8" | "LPT9")
        };
    (!bad).then_some(name)
}

/// Files that programs keep beside the one open (Office's `~$…`, LibreOffice's `.~lock…`,
/// `.tmp`): never sent to the server.
pub(super) fn scratch(path: &Path) -> bool {
    let name = path.file_name().map(|n| n.to_string_lossy().to_lowercase()).unwrap_or_default();
    name.starts_with("~$") || name.starts_with(".~lock.") || name.ends_with(".tmp") || name == "desktop.ini" || name == "thumbs.db"
}

/// A handle on the placeholder that asks for no access (it doesn't download it).
pub(super) fn open_placeholder(path: &Path) -> std::io::Result<Placeholder> {
    std::fs::OpenOptions::new().access_mode(0).custom_flags(BACKUP_SEMANTICS).open(path).map(Placeholder::from)
}

/// "nome (conflitto PC 2026-12-17 15.30).ext", beside the original on the server.
pub(super) fn conflict_name(remote: &str) -> String {
    let (folder, name) = remote.rsplit_once('/').map_or(("", remote), |(f, n)| (f, n));
    let (stem, ext) = match name.rsplit_once('.') {
        Some((s, e)) if !s.is_empty() => (s, format!(".{e}")),
        _ => (name, String::new()),
    };
    let when = chrono::Local::now().format("%Y-%m-%d %H.%M");
    let renamed = format!("{stem} (conflitto PC {when}){ext}");
    if folder.is_empty() { renamed } else { format!("{folder}/{renamed}") }
}
