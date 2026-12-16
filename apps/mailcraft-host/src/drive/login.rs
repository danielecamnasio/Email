//! Signing in to Nextcloud from the browser (Nextcloud's "Login Flow v2"): Nextcloud's own page
//! asks for the password and makes an app password for Deskloft, which this side picks up by
//! polling. The user's own password never passes through Deskloft.

use std::time::{Duration, Instant};

use mailcraft_net::http::{self, Request};
use serde_json::Value;

/// How long the sign-in page waits for the user: Nextcloud's token lasts 20 minutes.
const WAIT: Duration = Duration::from_secs(20 * 60);
const POLL_EVERY: Duration = Duration::from_secs(2);

/// What a started sign-in gives: the page to open and where to ask for the result.
#[derive(Debug, PartialEq)]
pub(crate) struct Started {
    pub login_url: String,
    pub endpoint: String,
    pub token: String,
}

/// What a finished sign-in gives: the server's address, the user and the app password.
#[derive(Debug, PartialEq)]
pub(crate) struct Done {
    pub server: String,
    pub user: String,
    pub password: String,
}

pub(crate) fn parse_started(body: &[u8]) -> Option<Started> {
    let v: Value = serde_json::from_slice(body).ok()?;
    Some(Started {
        login_url: v.get("login")?.as_str()?.to_string(),
        endpoint: v.pointer("/poll/endpoint")?.as_str()?.to_string(),
        token: v.pointer("/poll/token")?.as_str()?.to_string(),
    })
}

pub(crate) fn parse_done(body: &[u8]) -> Option<Done> {
    let v: Value = serde_json::from_slice(body).ok()?;
    Some(Done {
        server: v.get("server")?.as_str()?.trim_end_matches('/').to_string(),
        user: v.get("loginName")?.as_str()?.to_string(),
        password: v.get("appPassword")?.as_str()?.to_string(),
    })
}

/// The sign-in started at `server` (already checked by `dav::server_address`).
pub(crate) fn start(server: &str) -> Result<Started, String> {
    let req = Request::post(&format!("{server}/index.php/login/v2"), "application/x-www-form-urlencoded", Vec::new(), 1 << 16)
        .header("User-Agent", super::USER_AGENT);
    let resp = http::send(&req).map_err(|e| format!("Il server non risponde: {e}"))?;
    if !resp.ok() {
        return Err(format!("Non sembra un server Nextcloud (ha risposto {}).", resp.status));
    }
    parse_started(&resp.body).ok_or_else(|| "Non sembra un server Nextcloud.".to_string())
}

/// Waits for the user to finish on Nextcloud's page; the app password, or why not.
pub(crate) fn finish(s: &Started) -> Result<Done, String> {
    // The poll address must be the same server's: a hostile answer can't send the token elsewhere.
    let (from, to) = (http::Url::parse(&s.login_url), http::Url::parse(&s.endpoint));
    if !matches!((&from, &to), (Ok(a), Ok(b)) if a.host == b.host) {
        return Err("Il server ha risposto in un modo inatteso.".into());
    }
    let body = http::form(&[("token", s.token.as_str())]);
    let deadline = Instant::now() + WAIT;
    while Instant::now() < deadline {
        std::thread::sleep(POLL_EVERY);
        let req = Request::post(&s.endpoint, "application/x-www-form-urlencoded", body.clone(), 1 << 16).header("User-Agent", super::USER_AGENT);
        match http::send(&req) {
            Ok(resp) if resp.status == 200 => return parse_done(&resp.body).ok_or_else(|| "Il server ha risposto in un modo inatteso.".to_string()),
            // 404: not signed in yet.
            Ok(_) | Err(_) => continue,
        }
    }
    Err("L'accesso a Nextcloud non è stato completato in tempo.".into())
}
