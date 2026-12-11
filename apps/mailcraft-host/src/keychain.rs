//! Passwords and sign-ins in the system keychain, whatever their length: MailCraft's own
//! (`apps/mailcraft/src/platform/secrets.rs`), for the WinUI app's engine, under its own service.
//!
//! Windows' Credential Manager keeps at most 2560 bytes in an entry (CRED_MAX_CREDENTIAL_BLOB_SIZE),
//! and the keyring crate stores a password there as UTF-16, two bytes a character, so nothing
//! over 1280 characters could be kept. A Microsoft 365 sign-in (a refresh token of about 2,000
//! characters, more with more claims) failed with "password encoded as UTF-16 is longer than
//! platform limit of 2560 chars" (issue #5). On Windows a secret is kept as UTF-8 bytes, split
//! over as many entries as it needs: the first starts `MCK1:<parts>:`, the others are named after
//! it with `|part<n>`. Passwords kept by earlier versions (UTF-16, no header) still read. macOS's
//! Keychain and the Secret Service take long secrets as they are, and keep them as before.

/// What starts the first part of a secret kept in parts.
#[cfg(windows)]
const MARK: &str = "MCK1:";

/// The bytes of a secret each part holds, header included in the first (under Windows' 2560).
#[cfg(windows)]
const PART: usize = 2400;

/// The most parts a secret is kept in (77 KB).
#[cfg(windows)]
pub const MAX_PARTS: usize = 32;

/// A secret as the parts it's kept in: the first with the header.
#[cfg(windows)]
pub fn split(secret: &str) -> Result<Vec<Vec<u8>>, String> {
    let bytes = secret.as_bytes();
    let n = bytes.len().div_ceil(PART).max(1);
    if n > MAX_PARTS {
        return Err(format!("it's longer than the keychain can keep ({} bytes)", bytes.len()));
    }
    let mut parts: Vec<Vec<u8>> = bytes.chunks(PART).map(<[u8]>::to_vec).collect();
    if parts.is_empty() {
        parts.push(Vec::new());
    }
    if let Some(first) = parts.first_mut() {
        let mut head = format!("{MARK}{n}:").into_bytes();
        head.append(first);
        *first = head;
    }
    Ok(parts)
}

/// How many parts a first part says there are, and its own share of the secret; `None` for one
/// kept before parts (no header).
#[cfg(windows)]
pub fn header(first: &[u8]) -> Option<(usize, &[u8])> {
    let rest = first.strip_prefix(MARK.as_bytes())?;
    let colon = rest.iter().position(|b| *b == b':')?;
    let n: usize = std::str::from_utf8(rest.get(..colon)?).ok()?.parse().ok()?;
    (1..=MAX_PARTS).contains(&n).then_some((n, rest.get(colon + 1..)?))
}

/// A secret from its parts (the first with its header), when they're all there and whole.
#[cfg(windows)]
pub fn join(first: &[u8], rest: &[Vec<u8>]) -> Option<String> {
    let (n, mine) = header(first)?;
    if rest.len() + 1 != n {
        return None;
    }
    let mut all = mine.to_vec();
    for p in rest {
        all.extend_from_slice(p);
    }
    String::from_utf8(all).ok()
}

/// A password kept by an earlier version: UTF-16, as the keyring crate wrote it on Windows.
#[cfg(windows)]
pub fn legacy(bytes: &[u8]) -> Option<String> {
    let (pairs, odd) = bytes.as_chunks::<2>();
    if !odd.is_empty() {
        return None;
    }
    let units: Vec<u16> = pairs.iter().map(|p| u16::from_le_bytes(*p)).collect();
    String::from_utf16(&units).ok()
}

/// The entry of part `n` (2 and on) of the secret kept under `user`.
#[cfg(windows)]
fn part_name(user: &str, n: usize) -> String {
    format!("{user}|part{n}")
}

/// Keychain calls from this process, one at a time: two threads writing and deleting entries of
/// their own in Windows' Credential Manager at once lost some of them (an entry deleted came
/// back, another's parts stayed), seen in 2 of 15 runs of the tests below.
static ONE_AT_A_TIME: std::sync::Mutex<()> = std::sync::Mutex::new(());

fn one_at_a_time() -> std::sync::MutexGuard<'static, ()> {
    ONE_AT_A_TIME.lock().unwrap_or_else(std::sync::PoisonError::into_inner)
}

/// Keep `secret` under `user`.
pub fn store(service: &str, user: &str, secret: &str) -> Result<(), String> {
    let _turn = one_at_a_time();
    #[cfg(windows)]
    {
        let parts = split(secret)?;
        let had = parts_kept(service, user);
        // A write that fails leaves no parts past what the secret kept before had: nothing would
        // ever name them again, and Credential Manager fills up until it refuses any entry.
        let undo = |written: usize| {
            for n in had.max(1) + 1..=written {
                if let Ok(e) = keyring::Entry::new(service, &part_name(user, n)) {
                    let _ = e.delete_credential();
                }
            }
        };
        // The other parts first, the first last: a set half-written never reads as whole.
        for (i, p) in parts.iter().enumerate().skip(1) {
            if let Err(e) = keyring::Entry::new(service, &part_name(user, i + 1)).and_then(|e| e.set_secret(p)) {
                undo(i);
                return Err(e.to_string());
            }
        }
        let first = parts.first().ok_or("nothing to keep")?;
        if let Err(e) = keyring::Entry::new(service, user).and_then(|e| e.set_secret(first)) {
            undo(parts.len());
            return Err(e.to_string());
        }
        // A longer secret before this one left parts this one hasn't.
        for n in parts.len() + 1..=had {
            if let Ok(e) = keyring::Entry::new(service, &part_name(user, n)) {
                let _ = e.delete_credential();
            }
        }
        Ok(())
    }
    #[cfg(not(windows))]
    {
        keyring::Entry::new(service, user).and_then(|e| e.set_password(secret)).map_err(|e| e.to_string())
    }
}

/// The secret kept under `user`. One the keychain wouldn't give (not one that isn't there) is
/// logged: a portable copy that remembered a password and asked for it again said nothing of why
/// (issue #260).
pub fn load(service: &str, user: &str) -> Option<String> {
    let _turn = one_at_a_time();
    #[cfg(windows)]
    {
        let first = read(service, user)?;
        let Some((n, _)) = header(&first) else { return legacy(&first) };
        let rest: Option<Vec<Vec<u8>>> = (2..=n).map(|i| read(service, &part_name(user, i))).collect();
        join(&first, &rest?)
    }
    #[cfg(not(windows))]
    {
        logged(service, keyring::Entry::new(service, user).and_then(|e| e.get_password()))
    }
}

/// One entry's bytes.
#[cfg(windows)]
fn read(service: &str, user: &str) -> Option<Vec<u8>> {
    logged(service, keyring::Entry::new(service, user).and_then(|e| e.get_secret()))
}

/// What the keychain gave, its refusal logged (by the service alone: the entry names the
/// account's address).
fn logged<T>(service: &str, got: keyring::Result<T>) -> Option<T> {
    match got {
        Ok(v) => Some(v),
        Err(keyring::Error::NoEntry) => None,
        Err(e) => {
            eprintln!("keychain ({service}): a password couldn't be read: {e}");
            None
        }
    }
}

/// Forget the secret kept under `user`, every part of it, and any part a write that failed in
/// an earlier version left behind (no first part names those).
pub fn remove(service: &str, user: &str) {
    let _turn = one_at_a_time();
    #[cfg(windows)]
    for n in 2..=MAX_PARTS {
        if let Ok(e) = keyring::Entry::new(service, &part_name(user, n)) {
            let _ = e.delete_credential();
        }
    }
    if let Ok(e) = keyring::Entry::new(service, user) {
        let _ = e.delete_credential();
    }
}

/// How many parts the secret under `user` is kept in now (1 for none or one without parts).
#[cfg(windows)]
fn parts_kept(service: &str, user: &str) -> usize {
    keyring::Entry::new(service, user).ok().and_then(|e| e.get_secret().ok()).and_then(|b| header(&b).map(|(n, _)| n)).unwrap_or(1)
}

use mailcraft_engine::model::AccountConfig;
use mailcraft_net::worker::Credentials;

/// Passwords in the system keychain (Windows Credential Manager, macOS Keychain, Secret Service),
/// under the service `Email`: apart from MailCraft's own, whose accounts are numbered the same way.
pub struct Keychain;

const SERVICE: &str = "Email";

/// The keychain entry an account's password or sign-in is kept under.
fn entry(a: &AccountConfig) -> String {
    format!("{}|{}|{}", a.id, a.username, a.imap.host)
}

/// The outgoing server's own password, for an account whose SMTP sign-in is its own.
fn smtp_entry(a: &AccountConfig) -> String {
    format!("{}|smtp", a.id)
}

// Kept whatever their length (`secrets.rs`): a Microsoft 365 sign-in is longer than one Windows
// Credential Manager entry holds (issue #5).
impl Credentials for Keychain {
    fn get(&self, account: &AccountConfig) -> Option<String> {
        load(SERVICE, &entry(account))
    }
    fn set(&self, account: &AccountConfig, password: &str) -> Result<(), String> {
        store(SERVICE, &entry(account), password)
    }
    fn delete(&self, account: &AccountConfig) {
        remove(SERVICE, &entry(account));
    }
    fn get_smtp(&self, account: &AccountConfig) -> Option<String> {
        load(SERVICE, &smtp_entry(account))
    }
    fn set_smtp(&self, account: &AccountConfig, password: &str) -> Result<(), String> {
        store(SERVICE, &smtp_entry(account), password)
    }
    fn delete_smtp(&self, account: &AccountConfig) {
        remove(SERVICE, &smtp_entry(account));
    }
    fn get_secret(&self, account: &AccountConfig, what: &str) -> Option<String> {
        load(SERVICE, &format!("{}|{what}", account.id))
    }
    fn set_secret(&self, account: &AccountConfig, what: &str, secret: &str) -> Result<(), String> {
        store(SERVICE, &format!("{}|{what}", account.id), secret)
    }
    fn delete_secret(&self, account: &AccountConfig, what: &str) {
        remove(SERVICE, &format!("{}|{what}", account.id));
    }
}
