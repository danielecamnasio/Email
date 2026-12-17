//! Drive in File Explorer is Windows' (its Cloud Files API): elsewhere there is nothing to link.

use std::path::PathBuf;

use super::dav::Server;

#[allow(dead_code)] // never made here: link() fails
pub(crate) struct Link {
    pub(crate) account: String,
    pub(crate) root: PathBuf,
}

const ONLY_WINDOWS: &str = "Drive in Esplora file c'è solo su Windows.";

pub(crate) fn folder() -> Result<PathBuf, String> {
    Err(ONLY_WINDOWS.into())
}

pub(crate) fn link(_account: &str, _server: Server) -> Result<Link, String> {
    Err(ONLY_WINDOWS.into())
}

pub(crate) fn unlink(_link: Option<Link>) -> Result<(), String> {
    Ok(())
}
