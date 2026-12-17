//! A Nextcloud server's files over WebDAV, as Nextcloud serves them
//! (`remote.php/dav/files/<user>/`, its trash at `remote.php/dav/trashbin/<user>/`) and its
//! shares through its OCS API. Everything the server answers is hostile: sizes are capped, the
//! XML reader caps elements and depth, and nothing here panics.

use mailcraft_net::http::{self, Request, Response};
use mailcraft_net::xml;
use serde_json::{Value, json};

/// The largest listing or OCS answer read (a folder of tens of thousands of files fits).
const LIST_MAX: usize = 64 << 20;
/// The largest file moved in one piece, either way: what fits in memory comfortably.
pub(crate) const FILE_MAX: usize = 2 << 30;

/// What a 404 says: the item isn't on the server (any more).
pub(crate) const GONE: &str = "Non c'è più: forse è stato spostato o eliminato da un altro dispositivo.";

/// One Nextcloud account: its address (with any folder it's served under), the user, and the
/// app password Nextcloud gave at sign-in (never the user's own).
#[derive(Clone)]
pub(crate) struct Server {
    pub base: String,
    pub user: String,
    pub password: String,
}

/// A file or folder as the window lists it.
#[derive(Clone, Debug, PartialEq)]
pub(crate) struct Item {
    /// Its path under the user's files, `/` between folders, no leading or trailing `/`.
    pub path: String,
    pub folder: bool,
    pub size: u64,
    /// Unix seconds, 0 when not said.
    pub modified: i64,
    pub mime: String,
    /// The server's tag for this version of it (quotes taken off); empty when not said.
    pub etag: String,
}

impl Item {
    pub(crate) fn json(&self) -> Value {
        let name = self.path.rsplit('/').next().unwrap_or_default();
        json!({"name": name, "path": self.path, "folder": self.folder, "size": self.size, "modified": self.modified, "type": self.mime})
    }
}

/// The space used and what's left, in bytes; `None` where the server doesn't say (unlimited).
#[derive(Clone, Copy, Debug, Default, PartialEq)]
pub(crate) struct Quota {
    pub used: Option<u64>,
    pub available: Option<u64>,
}

/// A server address as typed: `cloud.example.com`, `https://example.com/nextcloud/`. Only https,
/// but for this computer: the app password crosses the network.
pub(crate) fn server_address(typed: &str) -> Result<String, String> {
    let t = typed.trim().trim_end_matches('/');
    if t.is_empty() {
        return Err("Scrivi l'indirizzo del server Nextcloud.".into());
    }
    let full = if t.contains("://") { t.to_string() } else { format!("https://{t}") };
    let url = http::Url::parse(&full).map_err(|_| format!("«{t}» non è un indirizzo valido."))?;
    if !url.https && !http::is_loopback(&url.host) {
        return Err("Il server deve usare https: la password viaggerebbe in chiaro.".into());
    }
    // Where the login page is (index.php/login/…) and anything after it: the address is the folder above.
    let full = full.split("/index.php").next().unwrap_or(&full).trim_end_matches('/').to_string();
    Ok(full)
}

/// A path's segments percent-encoded for a URL (RFC 3986's unreserved characters kept).
pub(crate) fn encode_path(path: &str) -> String {
    let mut out = String::new();
    for (i, seg) in path.split('/').filter(|s| !s.is_empty()).enumerate() {
        if i > 0 {
            out.push('/');
        }
        for b in seg.bytes() {
            if b.is_ascii_alphanumeric() || b"-._~".contains(&b) {
                out.push(b as char);
            } else {
                out.push_str(&format!("%{b:02X}"));
            }
        }
    }
    out
}

/// `%XX` decoded (an invalid escape kept as it is), as UTF-8.
pub(crate) fn decode(s: &str) -> String {
    let bytes = s.as_bytes();
    let mut out = Vec::with_capacity(bytes.len());
    let mut i = 0;
    while let Some(&b) = bytes.get(i) {
        let hex = |c: u8| (c as char).to_digit(16);
        if b == b'%'
            && let (Some(h), Some(l)) = (bytes.get(i + 1).copied().and_then(hex), bytes.get(i + 2).copied().and_then(hex))
        {
            out.push((h * 16 + l) as u8);
            i += 3;
        } else {
            out.push(b);
            i += 1;
        }
    }
    String::from_utf8_lossy(&out).into_owned()
}

/// A path as the window gives it, cleaned: no empty, `.` or `..` segments (a path never leaves
/// the user's files).
pub(crate) fn clean(path: &str) -> Result<String, String> {
    let mut parts = Vec::new();
    for seg in path.split(['/', '\\']) {
        match seg {
            "" | "." => {}
            ".." => return Err("percorso non valido".into()),
            s if s.chars().any(char::is_control) => return Err("percorso non valido".into()),
            s => parts.push(s),
        }
    }
    Ok(parts.join("/"))
}

/// The path under the user's files an `href` names (`/nextcloud/remote.php/dav/files/me/A/b.txt`
/// → `A/b.txt`), or `None` when it names something else.
pub(crate) fn href_path(href: &str, marker: &str) -> Option<String> {
    let decoded = decode(href);
    let at = decoded.find(marker)?;
    let rest = decoded.get(at + marker.len()..)?;
    // The user's own segment, then the path.
    let rest = rest.split_once('/').map_or("", |(_, r)| r);
    Some(rest.trim_matches('/').to_string())
}

/// The items a PROPFIND multistatus lists, the folder asked for (`asked`) left out, and the
/// quota the folder itself carries.
pub(crate) fn parse_listing(body: &str, marker: &str, asked: &str) -> (Vec<Item>, Quota) {
    let root = xml::parse(body);
    let mut responses = Vec::new();
    root.all("response", &mut responses);
    let mut items = Vec::new();
    let mut quota = Quota::default();
    for r in responses {
        let Some(path) = r.find("href").and_then(|h| href_path(&h.text, marker)) else { continue };
        // The properties the server found (status 200); a 404 propstat says what it hasn't.
        let mut props = Vec::new();
        r.all("propstat", &mut props);
        let prop = props.iter().find(|p| p.text_of("status").is_none_or(|s| s.contains(" 200"))).and_then(|p| p.child("prop"));
        let Some(prop) = prop else { continue };
        let num = |n: &str| prop.text_of(n).and_then(|t| t.trim().parse::<i64>().ok());
        let folder = prop.child("resourcetype").is_some_and(|t| t.child("collection").is_some());
        if path == asked {
            quota = Quota {
                used: num("quota-used-bytes").and_then(|v| u64::try_from(v).ok()),
                // Negative: unknown or unlimited (-2, -3).
                available: num("quota-available-bytes").and_then(|v| u64::try_from(v).ok()),
            };
            continue;
        }
        let size = num("getcontentlength").or_else(|| num("size")).and_then(|v| u64::try_from(v).ok()).unwrap_or(0);
        let modified = prop.text_of("getlastmodified").and_then(|t| chrono::DateTime::parse_from_rfc2822(t.trim()).ok()).map_or(0, |d| d.timestamp());
        let mime = prop.text_of("getcontenttype").unwrap_or_default().to_string();
        let etag = prop.text_of("getetag").unwrap_or_default().trim().trim_matches('"').to_string();
        items.push(Item { path, folder, size, modified, mime, etag });
    }
    (items, quota)
}

const LIST_BODY: &str = r#"<?xml version="1.0"?>
<d:propfind xmlns:d="DAV:" xmlns:oc="http://owncloud.org/ns" xmlns:nc="http://nextcloud.org/ns">
 <d:prop><d:getlastmodified/><d:getetag/><d:getcontentlength/><d:getcontenttype/><d:resourcetype/><oc:size/><d:quota-used-bytes/><d:quota-available-bytes/></d:prop>
</d:propfind>"#;

const TRASH_BODY: &str = r#"<?xml version="1.0"?>
<d:propfind xmlns:d="DAV:" xmlns:oc="http://owncloud.org/ns" xmlns:nc="http://nextcloud.org/ns">
 <d:prop><d:getcontentlength/><d:getcontenttype/><d:resourcetype/><oc:size/><nc:trashbin-filename/><nc:trashbin-original-location/><nc:trashbin-deletion-time/></d:prop>
</d:propfind>"#;

impl Server {
    fn files_url(&self, path: &str) -> String {
        format!("{}/remote.php/dav/files/{}/{}", self.base, encode_path(&self.user), encode_path(path))
    }

    fn trash_url(&self, path: &str) -> String {
        format!("{}/remote.php/dav/trashbin/{}/{}", self.base, encode_path(&self.user), encode_path(path))
    }

    fn auth(&self, req: Request) -> Request {
        let basic = mailcraft_engine::model::base64::encode(format!("{}:{}", self.user, self.password).as_bytes());
        req.header("Authorization", &format!("Basic {basic}")).header("User-Agent", super::USER_AGENT)
    }

    fn send(&self, method: &str, url: String, body: Vec<u8>, extra: &[(&str, String)], max: usize) -> Result<Response, String> {
        let mut req = self.auth(Request { method: method.into(), url, headers: Vec::new(), body, max });
        for (k, v) in extra {
            req = req.header(k, v);
        }
        let resp = http::send(&req).map_err(|e| format!("Il server non risponde: {e}"))?;
        match resp.status {
            401 => Err("Nextcloud non accetta più l'accesso: rimuovi l'account e aggiungilo di nuovo.".into()),
            403 => Err("Nextcloud non lo permette.".into()),
            404 => Err(GONE.into()),
            507 => Err("Lo spazio su Nextcloud è finito.".into()),
            s if (200..300).contains(&s) => Ok(resp),
            s => Err(format!("Nextcloud ha risposto con l'errore {s}.")),
        }
    }

    /// A folder's files and folders, and the space used and left.
    pub(crate) fn list(&self, path: &str) -> Result<(Vec<Item>, Quota), String> {
        let resp = self.send(
            "PROPFIND",
            self.files_url(path),
            LIST_BODY.as_bytes().to_vec(),
            &[("Depth", "1".into()), ("Content-Type", "application/xml; charset=utf-8".into())],
            LIST_MAX,
        )?;
        Ok(parse_listing(&String::from_utf8_lossy(&resp.body), "/remote.php/dav/files/", path))
    }

    /// The trash: each item's name in the trash (to restore or delete it), where it was, when.
    pub(crate) fn trash(&self) -> Result<Vec<Value>, String> {
        let resp = self.send(
            "PROPFIND",
            self.trash_url("trash"),
            TRASH_BODY.as_bytes().to_vec(),
            &[("Depth", "1".into()), ("Content-Type", "application/xml; charset=utf-8".into())],
            LIST_MAX,
        )?;
        let root = xml::parse(&String::from_utf8_lossy(&resp.body));
        let mut responses = Vec::new();
        root.all("response", &mut responses);
        let mut out = Vec::new();
        for r in responses {
            let Some(path) = r.find("href").and_then(|h| href_path(&h.text, "/remote.php/dav/trashbin/")) else { continue };
            // `trash/<name>.d<time>`: the folder itself is `trash`.
            let Some(id) = path.strip_prefix("trash/").filter(|s| !s.is_empty()) else { continue };
            let Some(prop) = r.find("prop") else { continue };
            let name = prop.text_of("trashbin-filename").unwrap_or(id).to_string();
            let original = prop.text_of("trashbin-original-location").unwrap_or(&name).to_string();
            let deleted = prop.text_of("trashbin-deletion-time").and_then(|t| t.trim().parse::<i64>().ok()).unwrap_or(0);
            let folder = prop.child("resourcetype").is_some_and(|t| t.child("collection").is_some());
            let size = prop.text_of("getcontentlength").or_else(|| prop.text_of("size")).and_then(|t| t.trim().parse::<u64>().ok()).unwrap_or(0);
            out.push(json!({"name": name, "path": original, "trashId": id, "folder": folder, "size": size, "modified": deleted, "type": prop.text_of("getcontenttype").unwrap_or_default()}));
        }
        Ok(out)
    }

    /// What others share with this user, through Nextcloud's OCS API.
    pub(crate) fn shared_with_me(&self) -> Result<Vec<Value>, String> {
        let url = format!("{}/ocs/v2.php/apps/files_sharing/api/v1/shares?shared_with_me=true&format=json", self.base);
        let resp = self.send("GET", url, Vec::new(), &[("OCS-APIRequest", "true".into()), ("Accept", "application/json".into())], LIST_MAX)?;
        let v: Value = serde_json::from_slice(&resp.body).map_err(|_| "Nextcloud ha risposto in un modo inatteso.".to_string())?;
        let shares = v.pointer("/ocs/data").and_then(Value::as_array).cloned().unwrap_or_default();
        Ok(shares
            .iter()
            .map(|s| {
                let path = s.get("path").and_then(Value::as_str).unwrap_or_default().trim_matches('/').to_string();
                let folder = s.get("item_type").and_then(Value::as_str) == Some("folder");
                let owner = s.get("displayname_owner").and_then(Value::as_str).unwrap_or_default();
                let modified = s.get("stime").and_then(Value::as_i64).unwrap_or(0);
                let name = path.rsplit('/').next().unwrap_or_default();
                json!({"name": name, "path": path, "folder": folder, "size": 0, "modified": modified, "type": s.get("mimetype").and_then(Value::as_str).unwrap_or_default(), "owner": owner})
            })
            .collect())
    }

    pub(crate) fn mkdir(&self, path: &str) -> Result<(), String> {
        self.send("MKCOL", self.files_url(path), Vec::new(), &[], 1 << 16).map(drop)
    }

    /// Into the trash (Nextcloud keeps what's deleted there).
    pub(crate) fn delete(&self, path: &str) -> Result<(), String> {
        if path.is_empty() {
            return Err("percorso non valido".into());
        }
        self.send("DELETE", self.files_url(path), Vec::new(), &[], 1 << 16).map(drop)
    }

    /// Moved or renamed; never over something already there.
    pub(crate) fn rename(&self, from: &str, to: &str) -> Result<(), String> {
        if from.is_empty() || to.is_empty() {
            return Err("percorso non valido".into());
        }
        let dest = self.files_url(to);
        let resp = self.send("MOVE", self.files_url(from), Vec::new(), &[("Destination", dest), ("Overwrite", "F".into())], 1 << 16);
        resp.map(drop).map_err(|e| if e.contains("412") { "C'è già un elemento con questo nome.".into() } else { e })
    }

    pub(crate) fn restore(&self, trash_id: &str) -> Result<(), String> {
        let name = trash_id.rsplit('/').next().unwrap_or(trash_id);
        let dest = self.trash_url(&format!("restore/{name}"));
        self.send("MOVE", self.trash_url(&format!("trash/{trash_id}")), Vec::new(), &[("Destination", dest)], 1 << 16).map(drop)
    }

    pub(crate) fn delete_forever(&self, trash_id: &str) -> Result<(), String> {
        if trash_id.is_empty() {
            return Err("percorso non valido".into());
        }
        self.send("DELETE", self.trash_url(&format!("trash/{trash_id}")), Vec::new(), &[], 1 << 16).map(drop)
    }

    pub(crate) fn empty_trash(&self) -> Result<(), String> {
        self.send("DELETE", self.trash_url("trash"), Vec::new(), &[], 1 << 16).map(drop)
    }

    /// A file's bytes.
    pub(crate) fn download(&self, path: &str) -> Result<Vec<u8>, String> {
        Ok(self.send("GET", self.files_url(path), Vec::new(), &[], FILE_MAX)?.body)
    }

    /// A file written at `path` (replacing one there).
    pub(crate) fn upload(&self, path: &str, bytes: Vec<u8>) -> Result<(), String> {
        if path.is_empty() {
            return Err("percorso non valido".into());
        }
        self.send("PUT", self.files_url(path), bytes, &[("Content-Type", "application/octet-stream".into())], 1 << 16).map(drop)
    }

    /// Bytes `start..end` of a file (File Explorer asks for a file in pieces). A server that
    /// ignores the range sends it whole: the piece is cut from it.
    #[cfg_attr(not(windows), allow(dead_code))] // Drive in File Explorer's, Windows only
    pub(crate) fn download_range(&self, path: &str, start: u64, end: u64) -> Result<Vec<u8>, String> {
        if end <= start {
            return Ok(Vec::new());
        }
        let resp = self.send("GET", self.files_url(path), Vec::new(), &[("Range", format!("bytes={start}-{}", end - 1))], FILE_MAX)?;
        if resp.status == 206 {
            return Ok(resp.body);
        }
        let from = usize::try_from(start).unwrap_or(usize::MAX);
        let to = usize::try_from(end).unwrap_or(usize::MAX).min(resp.body.len());
        Ok(resp.body.get(from..to).map(<[u8]>::to_vec).unwrap_or_default())
    }

    /// The file or folder at `path`, as its folder lists it; `None` when it isn't there.
    #[cfg_attr(not(windows), allow(dead_code))] // Drive in File Explorer's, Windows only
    pub(crate) fn item(&self, path: &str) -> Result<Option<Item>, String> {
        let parent = path.rsplit_once('/').map_or("", |(p, _)| p);
        match self.list(parent) {
            Ok((items, _)) => Ok(items.into_iter().find(|i| i.path == path)),
            Err(e) if e == GONE => Ok(None),
            Err(e) => Err(e),
        }
    }

    /// Deleted, or already gone (another device, an earlier try): either way it isn't there.
    #[cfg_attr(not(windows), allow(dead_code))] // Drive in File Explorer's, Windows only
    pub(crate) fn delete_if_there(&self, path: &str) -> Result<(), String> {
        match self.delete(path) {
            Err(e) if e == GONE => Ok(()),
            other => other,
        }
    }

    /// A folder made, or already there (405: MKCOL on something that exists).
    #[cfg_attr(not(windows), allow(dead_code))] // Drive in File Explorer's, Windows only
    pub(crate) fn mkdir_if_missing(&self, path: &str) -> Result<(), String> {
        match self.mkdir(path) {
            Err(e) if e.contains(" 405") => Ok(()),
            other => other,
        }
    }

    /// Whether the server takes the sign-in: its root folder listed.
    pub(crate) fn check(&self) -> Result<Quota, String> {
        self.list("").map(|(_, q)| q)
    }
}
