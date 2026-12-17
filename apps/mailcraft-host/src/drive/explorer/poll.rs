//! What changed on the server, brought here: every folder already listed here is listed again
//! on the server. A new item there becomes a placeholder; a file changed there (its version
//! isn't the one kept) is updated, contents let go, if it's unchanged here; an item gone there
//! goes here too, if nothing in it changed here. Folders never opened here aren't asked about:
//! Windows asks for them when they're opened.

use std::collections::HashMap;
use std::path::{Path, PathBuf};

use cloud_filter::placeholder::{Placeholder, UpdateOptions};

use super::super::dav::Item;
use super::files::{self, Files};

/// Folders looked at in one pass, at most (a very large tree is caught up over several).
const FOLDERS_MAX: usize = 2000;

/// Whether a folder here has its contents (it was opened, or made here): not one still to list.
pub(super) fn populated(dir: &Path) -> bool {
    match files::open_placeholder(dir).map(|p| p.state()) {
        Ok(Ok(Some(state))) => !state.partial(),
        // An ordinary folder (made here, not yet sent): its contents are all here.
        Ok(Ok(None)) => true,
        _ => false,
    }
}

/// One pass over the folders here. Returns the local paths that changed here meanwhile and
/// weren't sent (the worker sends them).
pub(super) fn poll(files: &Files, pending: &HashMap<PathBuf, u32>) -> Vec<PathBuf> {
    let mut found = Vec::new();
    let mut folders = vec![files.root.clone()];
    let mut looked = 0;
    while let Some(dir) = folders.pop() {
        looked += 1;
        if looked > FOLDERS_MAX {
            break;
        }
        if !populated(&dir) || files.rename_pending(&dir) {
            continue;
        }
        let Some(remote) = files.relative(&dir) else { continue };
        let items = match files.server.list(&remote) {
            Ok((items, _)) => items,
            Err(e) => {
                eprintln!("Drive in Esplora file, elenco di «{remote}»: {e}");
                // Offline or refused: the rest waits for the next pass.
                return found;
            }
        };
        let theirs: HashMap<String, &Item> = items.iter().filter_map(|i| files::windows_name(i).map(|n| (n.to_lowercase(), i))).collect();
        let mut here = HashMap::new();
        if let Ok(entries) = std::fs::read_dir(&dir) {
            for e in entries.flatten() {
                here.insert(e.file_name().to_string_lossy().to_lowercase(), e.path());
            }
        }
        // New on the server.
        for item in &items {
            let Some(name) = files::windows_name(item) else { continue };
            if !here.contains_key(&name.to_lowercase())
                && let Err(e) = files::placeholder(item, name).create(&dir)
            {
                eprintln!("Drive in Esplora file, {name}: {e}");
            }
        }
        for (name, path) in &here {
            if files::scratch(path) || pending.contains_key(path) || files.rename_pending(path) {
                continue;
            }
            let Ok(meta) = std::fs::symlink_metadata(path) else { continue };
            let Ok(ph) = files::open_placeholder(path) else { continue };
            let info = ph.info().ok().flatten();
            match (theirs.get(name), info) {
                // Made here and not sent yet.
                (_, None) => found.push(path.clone()),
                (Some(item), Some(info)) => {
                    if item.folder != meta.is_dir() {
                        continue;
                    }
                    if meta.is_dir() {
                        folders.push(path.clone());
                        continue;
                    }
                    let kept = files::kept(info.blob()).unwrap_or_default();
                    if kept.etag == item.etag || item.etag.is_empty() {
                        if !(info.is_in_sync() && info.modified_data_size() == 0) {
                            found.push(path.clone());
                        }
                        continue;
                    }
                    if info.is_in_sync() && info.modified_data_size() == 0 {
                        refresh(path, item, info.on_disk_data_size() > 0);
                    } else {
                        // Changed on both sides: the worker keeps both.
                        found.push(path.clone());
                    }
                }
                (None, Some(info)) => {
                    // Gone from the server. Only what came from it (a version kept) and has
                    // nothing new here goes; the rest is sent up again.
                    if files::kept(info.blob()).is_none() || !info.is_in_sync() || !untouched(path, &meta) {
                        found.push(path.clone());
                        continue;
                    }
                    let gone = if meta.is_dir() { std::fs::remove_dir_all(path) } else { std::fs::remove_file(path) };
                    if let Err(e) = gone {
                        eprintln!("Drive in Esplora file, {}: non tolto ({e})", path.display());
                    }
                }
            }
        }
    }
    found
}

/// The placeholder brought to the server's version: its size, dates and version kept; its
/// old contents let go (opened again, the new ones come). A file open elsewhere waits.
fn refresh(path: &Path, item: &Item, has_contents: bool) {
    let b = files::blob(item);
    let options = UpdateOptions::default().metadata(files::metadata(item)).blob(&b).mark_in_sync();
    let result = if has_contents {
        Placeholder::options().exclusive().open(path).and_then(|mut p| p.update(options.dehydrate(), None).map(drop)).map_err(|e| e.to_string())
    } else {
        files::open_placeholder(path).map_err(|e| e.to_string()).and_then(|mut p| p.update(options, None).map(drop).map_err(|e| e.to_string()))
    };
    if let Err(e) = result {
        eprintln!("Drive in Esplora file, {}: non aggiornato ({e})", path.display());
    }
}

/// Nothing inside a folder (or the file itself) changed here since it came.
fn untouched(path: &Path, meta: &std::fs::Metadata) -> bool {
    if !meta.is_dir() {
        return true;
    }
    if !populated(path) {
        return true;
    }
    let Ok(entries) = std::fs::read_dir(path) else { return false };
    entries.flatten().all(|e| {
        let p = e.path();
        let Ok(m) = std::fs::symlink_metadata(&p) else { return false };
        let in_sync = files::open_placeholder(&p).ok().and_then(|ph| ph.info().ok().flatten()).is_some_and(|i| i.is_in_sync() && i.modified_data_size() == 0);
        in_sync && untouched(&p, &m)
    })
}
