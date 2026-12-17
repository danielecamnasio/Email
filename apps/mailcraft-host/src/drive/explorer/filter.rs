//! The provider's callbacks: Windows asks for a folder's contents, for a file's bytes, and says
//! what was deleted, renamed, closed or changed. Nothing here waits on more than the one
//! server request the callback is about; what changes the server goes to the worker.

use std::collections::HashSet;
use std::path::PathBuf;
use std::sync::{Arc, Mutex};

use cloud_filter::error::{CResult, CloudErrorKind};
use cloud_filter::filter::{Request, StateWatchEvent, SyncFilter, info, ticket};
use cloud_filter::utility::WriteAt;

use super::files::{self, Files};
use super::worker::{Work, Worker};

/// The piece of a file downloaded at a time (a multiple of 4 KiB, as Windows wants).
const CHUNK: u64 = 4 << 20;

pub(crate) struct Filter {
    files: Arc<Files>,
    worker: Worker,
    /// Folders Windows is deleting: deleted on the server once Windows says they're gone.
    deleting: Mutex<HashSet<i64>>,
}

impl Filter {
    pub(super) fn new(files: Arc<Files>) -> Filter {
        let worker = Worker::start(Arc::clone(&files));
        Filter { files, worker, deleting: Mutex::new(HashSet::new()) }
    }
}

fn failed(what: &str, e: impl std::fmt::Display) -> CloudErrorKind {
    eprintln!("Drive in Esplora file, {what}: {e}");
    CloudErrorKind::Unsuccessful
}

impl SyncFilter for Filter {
    fn fetch_data(&self, request: Request, ticket: ticket::FetchData, info: info::FetchData) -> CResult<()> {
        let path = request.path();
        let remote = self.files.remote(&path).ok_or(CloudErrorKind::InvalidRequest)?;
        let range = info.required_file_range();
        let total = range.end.saturating_sub(range.start);
        let mut at = range.start;
        while at < range.end {
            let end = at.saturating_add(CHUNK).min(range.end);
            let bytes = self.files.server.download_range(&remote, at, end).map_err(|e| failed("download", e))?;
            if bytes.len() as u64 != end - at {
                // The server's file isn't the one listed any more: the next listing brings it.
                return Err(CloudErrorKind::NotInSync);
            }
            ticket.write_at(&bytes, at).map_err(|e| failed("scrittura", e))?;
            at = end;
            let _ = ticket.report_progress(total, at - range.start);
        }
        Ok(())
    }

    fn fetch_placeholders(&self, request: Request, ticket: ticket::FetchPlaceholders, _info: info::FetchPlaceholders) -> CResult<()> {
        let folder = request.path();
        let remote = self.files.remote(&folder).ok_or(CloudErrorKind::InvalidRequest)?;
        let (items, _) = self.files.server.list(&remote).map_err(|e| failed("elenco", e))?;
        let mut placeholders = Vec::new();
        for item in &items {
            let Some(name) = files::windows_name(item) else { continue };
            // One already here (made here, or by an earlier listing) is left as it is.
            if std::fs::symlink_metadata(folder.join(name)).is_ok() {
                continue;
            }
            placeholders.push(files::placeholder(item, name));
        }
        ticket.pass_with_placeholders(&mut placeholders).map_err(|e| failed("segnaposto", e))?;
        for p in &placeholders {
            if let Err(e) = p.result() {
                eprintln!("Drive in Esplora file, segnaposto: {e}");
            }
        }
        Ok(())
    }

    fn dehydrate(&self, _request: Request, ticket: ticket::Dehydrate, _info: info::Dehydrate) -> CResult<()> {
        ticket.pass().map_err(|e| failed("libera spazio", e))
    }

    fn delete(&self, request: Request, ticket: ticket::Delete, info: info::Delete) -> CResult<()> {
        if self.files.relative(&request.path()).is_none_or(|r| r.is_empty()) {
            return Err(CloudErrorKind::AccessDenied);
        }
        if info.is_directory() {
            let mut deleting = self.deleting.lock().unwrap_or_else(std::sync::PoisonError::into_inner);
            if info.is_undelete() {
                deleting.remove(&request.file_id());
            } else {
                deleting.insert(request.file_id());
            }
        }
        ticket.pass().map_err(|e| failed("eliminazione", e))
    }

    fn deleted(&self, request: Request, _info: info::Deleted) {
        // Files are deleted on the server when closed (`closed`, deleted); folders here.
        let folder = self.deleting.lock().unwrap_or_else(std::sync::PoisonError::into_inner).remove(&request.file_id());
        if folder {
            self.worker.send(Work::DeleteFolder(request.path()));
        }
    }

    fn rename(&self, request: Request, ticket: ticket::Rename, info: info::Rename) -> CResult<()> {
        if self.files.relative(&request.path()).is_none_or(|r| r.is_empty()) {
            return Err(CloudErrorKind::AccessDenied);
        }
        if info.target_in_scope() && self.files.relative(&info.target_path()).is_none() {
            return Err(CloudErrorKind::InvalidRequest);
        }
        ticket.pass().map_err(|e| failed("rinomina", e))
    }

    fn renamed(&self, request: Request, info: info::Renamed) {
        let source = info.source_path();
        let target = request.path();
        match (self.files.relative(&source).is_some(), self.files.relative(&target).is_some()) {
            (true, true) => {
                self.files.add_rename(source.clone(), target.clone());
                self.worker.send(Work::Rename { source, target });
            }
            // Moved out of Drive: gone from it, as Explorer shows.
            (true, false) => self.worker.send(Work::DeleteMoved(source)),
            // Moved in: a new file, sent up like one made here.
            (false, true) => self.worker.send(Work::Sync(target)),
            (false, false) => {}
        }
    }

    fn closed(&self, request: Request, info: info::Closed) {
        self.worker.send(if info.deleted() { Work::DeleteFile(request.path()) } else { Work::Sync(request.path()) });
    }

    fn state_changed(&self, event: StateWatchEvent) {
        match event {
            StateWatchEvent::Changed(paths) => {
                let mut stack: Vec<PathBuf> = paths;
                let mut seen = HashSet::new();
                while let Some(path) = stack.pop() {
                    if !seen.insert(path.clone()) || files::scratch(&path) {
                        continue;
                    }
                    let Ok(meta) = std::fs::symlink_metadata(&path) else { continue };
                    if meta.file_type().is_symlink() {
                        continue;
                    }
                    self.worker.send(Work::Sync(path.clone()));
                    // Into folders already listed only: reading one not yet listed would list
                    // it from the server (and the whole tree with it).
                    if meta.is_dir() && super::poll::populated(&path)
                        && let Ok(entries) = std::fs::read_dir(&path)
                    {
                        stack.extend(entries.flatten().map(|e| e.path()));
                    }
                }
            }
            StateWatchEvent::Stopped(e) => eprintln!("Drive in Esplora file: l'osservatore della cartella si è fermato ({e})"),
        }
    }
}
