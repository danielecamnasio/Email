//! The one thread that changes the server: renames and deletions in the order they were made
//! here, then uploads, then (every minute) what changed on the server. Something that fails is
//! tried again at the next pass, up to a point.

use std::collections::{HashMap, HashSet, VecDeque};
use std::io::Read;
use std::os::windows::fs::OpenOptionsExt;
use std::path::{Path, PathBuf};
use std::sync::Arc;
use std::sync::mpsc::{self, Receiver, RecvTimeoutError, Sender};
use std::thread::JoinHandle;
use std::time::{Duration, Instant};

use cloud_filter::placeholder::{ConvertOptions, PinOptions, PinState, UpdateOptions};

use super::super::dav::{self, Item};
use super::files::{self, Files};

/// How often the queue is looked at, and how often the server is asked what changed.
const PASS: Duration = Duration::from_secs(2);
const POLL: Duration = Duration::from_secs(60);
/// Tries before a change that keeps failing is given up (and said so in the log).
const TRIES: u32 = 30;
/// `FILE_SHARE_READ`: others may read the file while it's sent, not write it.
const SHARE_READ: u32 = 1;

#[derive(Debug)]
pub(super) enum Work {
    /// Upload this file or make this folder on the server, if it changed here.
    Sync(PathBuf),
    DeleteFile(PathBuf),
    DeleteFolder(PathBuf),
    /// Moved out of Drive: deleted from it (into Nextcloud's trash).
    DeleteMoved(PathBuf),
    Rename { source: PathBuf, target: PathBuf },
}

pub(super) struct Worker {
    tx: Option<Sender<Work>>,
    thread: Option<JoinHandle<()>>,
}

impl Worker {
    pub(super) fn start(files: Arc<Files>) -> Worker {
        let (tx, rx) = mpsc::channel();
        let thread = std::thread::Builder::new().name("drive-explorer".into()).spawn(move || run(&files, &rx)).ok();
        Worker { tx: Some(tx), thread }
    }

    pub(super) fn send(&self, work: Work) {
        if let Some(tx) = &self.tx {
            let _ = tx.send(work);
        }
    }
}

impl Drop for Worker {
    fn drop(&mut self) {
        self.tx.take();
        if let Some(t) = self.thread.take() {
            let _ = t.join();
        }
    }
}

fn run(files: &Files, rx: &Receiver<Work>) {
    let mut changes: VecDeque<(Work, u32)> = VecDeque::new();
    let mut syncs: HashMap<PathBuf, u32> = HashMap::new();
    let mut conflicts = HashSet::new();
    let mut next_poll = Instant::now();
    loop {
        match rx.recv_timeout(PASS) {
            Ok(work) => take(work, &mut changes, &mut syncs),
            Err(RecvTimeoutError::Timeout) => {}
            Err(RecvTimeoutError::Disconnected) => return,
        }
        for work in rx.try_iter().take(4096) {
            take(work, &mut changes, &mut syncs);
        }
        // Names first, in order: an upload into a renamed folder waits for the rename.
        while let Some((change, tries)) = changes.front_mut() {
            match apply(files, change) {
                Ok(()) => {
                    changes.pop_front();
                }
                Err(e) => {
                    *tries += 1;
                    if *tries >= TRIES {
                        eprintln!("Drive in Esplora file: {change:?} lasciato perdere: {e}");
                        if let Work::Rename { target, .. } = change {
                            files.end_rename(target);
                        }
                        changes.pop_front();
                        continue;
                    }
                    break;
                }
            }
        }
        for (path, tries) in std::mem::take(&mut syncs) {
            if changes.iter().any(|(c, _)| touches(c, &path)) {
                syncs.insert(path, tries);
                continue;
            }
            match sync(files, &path, &mut conflicts) {
                Ok(true) => {}
                Ok(false) => {
                    syncs.insert(path, tries);
                }
                Err(e) if tries + 1 >= TRIES => eprintln!("Drive in Esplora file: {} non inviato: {e}", path.display()),
                Err(_) => {
                    syncs.insert(path, tries + 1);
                }
            }
        }
        if Instant::now() >= next_poll && changes.is_empty() {
            let found = super::poll::poll(files, &syncs);
            for path in found {
                syncs.entry(path).or_insert(0);
            }
            next_poll = Instant::now() + POLL;
        }
    }
}

fn take(work: Work, changes: &mut VecDeque<(Work, u32)>, syncs: &mut HashMap<PathBuf, u32>) {
    match work {
        Work::Sync(path) => {
            if !files::scratch(&path) {
                syncs.entry(path).or_insert(0);
            }
        }
        other => changes.push_back((other, 0)),
    }
}

fn touches(change: &Work, path: &Path) -> bool {
    match change {
        Work::Sync(_) => false,
        Work::DeleteFile(p) | Work::DeleteFolder(p) | Work::DeleteMoved(p) => path.starts_with(p),
        Work::Rename { source, target } => path.starts_with(source) || path.starts_with(target),
    }
}

fn apply(files: &Files, change: &Work) -> Result<(), String> {
    match change {
        Work::Sync(_) => Ok(()),
        Work::DeleteFile(path) | Work::DeleteFolder(path) | Work::DeleteMoved(path) => {
            if files::scratch(path) {
                return Ok(());
            }
            let remote = files.remote(path).ok_or("percorso fuori da Drive")?;
            if remote.is_empty() {
                return Err("la cartella di Drive non si elimina".into());
            }
            files.server.delete_if_there(&remote)
        }
        Work::Rename { source, target } => {
            let from = files.relative(source).ok_or("percorso fuori da Drive")?;
            let to = files.relative(target).ok_or("percorso fuori da Drive")?;
            if files::scratch(source) || files::scratch(target) {
                // Office saves by renaming its scratch file over the document: that's an upload.
                files.end_rename(target);
                return Ok(());
            }
            match files.server.rename(&from, &to) {
                Ok(()) => {}
                // Not on the server (never sent): the new name is sent as a new file.
                Err(e) if e == dav::GONE => {}
                Err(e) => return Err(e),
            }
            files.end_rename(target);
            Ok(())
        }
    }
}

/// One local path brought to the server if it changed here. `Ok(false)`: not now (in use).
fn sync(files: &Files, path: &Path, conflicts: &mut HashSet<(PathBuf, String)>) -> Result<bool, String> {
    if files.rename_pending(path) {
        return Ok(false);
    }
    let meta = match std::fs::symlink_metadata(path) {
        Ok(m) => m,
        Err(e) if e.kind() == std::io::ErrorKind::NotFound => return Ok(true),
        Err(e) => return Err(e.to_string()),
    };
    if meta.file_type().is_symlink() {
        return Ok(true);
    }
    let Some(remote) = files.relative(path) else { return Ok(true) };
    if meta.is_dir() {
        return folder(files, path, &remote).map(|()| true);
    }
    if !meta.is_file() || remote.is_empty() {
        return Ok(true);
    }
    let mut ph = files::open_placeholder(path).map_err(|e| e.to_string())?;
    let info = ph.info().map_err(|e| e.to_string())?;
    if let Some(info) = &info
        && info.is_in_sync()
        && info.modified_data_size() == 0
    {
        pin(&mut ph, path, info.pin_state(), info.on_disk_data_size(), meta.len());
        return Ok(true);
    }
    if meta.len() > dav::FILE_MAX as u64 {
        return Err("oltre 2 GB".into());
    }
    // No other writer while it's sent; one still writing is tried again later.
    let Ok(mut source) = std::fs::OpenOptions::new().read(true).share_mode(SHARE_READ).open(path) else { return Ok(false) };
    let mut bytes = Vec::new();
    source.read_to_end(&mut bytes).map_err(|e| e.to_string())?;
    let kept = info.as_ref().and_then(|i| files::kept(i.blob()));
    let current = files.server.item(&remote)?;
    let changed_there = match (&kept, &current) {
        (Some(k), Some(c)) => !k.etag.is_empty() && k.etag != c.etag,
        // New here, and one by that name came on the server meanwhile.
        (None, Some(c)) => !c.folder,
        _ => false,
    };
    if changed_there && let Some(theirs) = current {
        // Both changed: this computer's version goes up beside it; the server's comes here.
        let key = (path.to_path_buf(), theirs.etag.clone());
        if !conflicts.contains(&key) {
            files.server.upload(&files::conflict_name(&remote), bytes)?;
            conflicts.insert(key.clone());
        }
        drop(source);
        let b = files::blob(&theirs);
        let replaced = match cloud_filter::placeholder::Placeholder::options().exclusive().open(path) {
            Ok(mut p) if info.is_some() => p.update(UpdateOptions::default().metadata(files::metadata(&theirs)).blob(&b).mark_in_sync().dehydrate(), None).is_ok(),
            Ok(mut p) => p.convert_to_placeholder(ConvertOptions::default().blob(b.clone()).mark_in_sync().dehydrate(), None).is_ok(),
            Err(_) => false,
        };
        if replaced {
            conflicts.remove(&key);
        }
        return Ok(replaced);
    }
    let folder_path = remote.rsplit_once('/').map_or("", |(f, _)| f);
    make_folders(files, folder_path)?;
    files.server.upload(&remote, bytes)?;
    let now = files.server.item(&remote)?.unwrap_or(Item { path: remote.clone(), folder: false, size: meta.len(), modified: 0, mime: String::new(), etag: String::new() });
    let b = files::blob(&now);
    // Still the file that was sent (the handle kept writers out): in sync, with the new version.
    let done = if info.is_some() { ph.update(UpdateOptions::default().blob(&b).mark_in_sync(), None).map(drop) } else { ph.convert_to_placeholder(ConvertOptions::default().blob(b.clone()).mark_in_sync(), None).map(drop) };
    if let Err(e) = done {
        // The version kept stays the old one: marked in sync all the same, so it isn't sent again.
        eprintln!("Drive in Esplora file, {}: {e}", path.display());
        ph.mark_in_sync(true, None).map_err(|e| e.to_string())?;
    }
    drop(source);
    Ok(true)
}

/// A folder made here: made on the server, and a placeholder in sync.
fn folder(files: &Files, path: &Path, remote: &str) -> Result<(), String> {
    if remote.is_empty() {
        return Ok(());
    }
    let mut ph = files::open_placeholder(path).map_err(|e| e.to_string())?;
    let info = ph.info().map_err(|e| e.to_string())?;
    if info.as_ref().is_some_and(cloud_filter::placeholder::PlaceholderInfo::is_in_sync) {
        return Ok(());
    }
    make_folders(files, remote)?;
    if info.is_none() {
        let item = files.server.item(remote)?.unwrap_or(Item { path: remote.to_string(), folder: true, size: 0, modified: 0, mime: String::new(), etag: String::new() });
        ph.convert_to_placeholder(ConvertOptions::default().blob(files::blob(&item)), None).map_err(|e| e.to_string())?;
    }
    ph.mark_in_sync(true, None).map_err(|e| e.to_string())?;
    Ok(())
}

/// Every folder of `path` there on the server.
fn make_folders(files: &Files, path: &str) -> Result<(), String> {
    let mut at = String::new();
    for seg in path.split('/').filter(|s| !s.is_empty()) {
        if !at.is_empty() {
            at.push('/');
        }
        at.push_str(seg);
        files.server.mkdir_if_missing(&at)?;
    }
    Ok(())
}

/// "Mantieni sempre sul dispositivo": downloaded; "Libera spazio": let go.
fn pin(ph: &mut cloud_filter::placeholder::Placeholder, path: &Path, state: PinState, on_disk: i64, size: u64) {
    match state {
        PinState::Pinned if u64::try_from(on_disk).unwrap_or(0) < size => {
            if let Err(e) = ph.hydrate(..) {
                eprintln!("Drive in Esplora file, {}: non scaricato ({e})", path.display());
            }
        }
        PinState::Unpinned if on_disk > 0 => {
            if let Ok(mut p) = cloud_filter::placeholder::Placeholder::options().exclusive().open(path) {
                let _ = p.update(UpdateOptions::default().dehydrate(), None);
                let _ = p.mark_pin(PinState::Unspecified, PinOptions::default());
            }
        }
        _ => {}
    }
}
