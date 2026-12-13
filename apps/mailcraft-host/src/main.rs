//! MailCraft's engine for another front end: the WinUI app (`apps/mailcraft-winui`) starts this
//! program and talks to it in JSON, one object per line, on its stdin and stdout.
//!
//! A request: `{"id": 1, "method": "state" | "run" | "read" | "commands", ...}`; its answer:
//! `{"id": 1, "ok": …}` or `{"id": 1, "error": "…"}`. Between answers the host says
//! `{"event": "changed"}` when the session changed by itself (mail came, a sync went on), and
//! `{"event": "notice", "text": …, "error": …}` for what the status bar says.
//!
//! A process of its own rather than a library the app loads: no `unsafe` across a C boundary,
//! and the window outlives anything that goes wrong in here.
#![deny(clippy::unwrap_used, clippy::expect_used, clippy::panic, clippy::unimplemented, clippy::todo, clippy::unreachable)]

mod html;
mod italiano;
mod kept;
mod keychain;
mod protocol;
mod state;

use std::io::{BufRead, Write};
use std::path::PathBuf;
use std::sync::Arc;
use std::sync::mpsc::{self, RecvTimeoutError, Sender};
use std::time::Duration;

use mailcraft_engine::Session;
use mailcraft_engine::model::dates::Clock;
use mailcraft_engine::store::Store;
use mailcraft_net::worker::{Credentials, MemoryCredentials, Pool};
use serde_json::{Value, json};

/// What wakes the main loop: a request line, the network's news, or stdin closing.
enum Wake {
    Line(String),
    Network,
    Closed,
}

/// How often the loop looks at the clock (snoozed mail, reminders) with nothing else to do.
const TICK: Duration = Duration::from_secs(1);

fn main() -> std::process::ExitCode {
    match run() {
        Ok(()) => std::process::ExitCode::SUCCESS,
        Err(e) => {
            let _ = writeln!(std::io::stderr(), "mailcraft-host: {e}");
            std::process::ExitCode::FAILURE
        }
    }
}

/// The options: `--data DIR` (where the mail is kept) and `--sample` (the sample mailbox, in
/// `DIR/sample`).
struct Options {
    data: PathBuf,
    sample: bool,
}

fn options() -> Result<Options, String> {
    let args: Vec<String> = std::env::args().skip(1).collect();
    let mut data = None;
    let mut sample = false;
    let mut i = 0;
    while let Some(a) = args.get(i) {
        match a.as_str() {
            "--data" => {
                data = Some(PathBuf::from(args.get(i + 1).ok_or("--data needs a folder")?));
                i += 1;
            }
            "--sample" => sample = true,
            "--version" => {
                println!("{}", mailcraft_engine::version_line("mailcraft-host"));
                std::process::exit(0);
            }
            other => return Err(format!("unknown option `{other}`")),
        }
        i += 1;
    }
    let data = data.ok_or("--data DIR is required")?;
    Ok(Options { data: if sample { data.join("sample") } else { data }, sample })
}

fn clock() -> Clock {
    let now = chrono::Local::now();
    let zone = iana_time_zone::get_timezone().ok().and_then(|z| mailcraft_engine::model::zone::Zone::named(&z));
    Clock::new(now.timestamp(), now.offset().local_minus_utc())
        .in_zone(zone.filter(|z| z.offset_at(now.timestamp()) == i64::from(now.offset().local_minus_utc())))
}

fn run() -> Result<(), String> {
    let o = options()?;
    let store = Store::open_alone(&o.data).map_err(|e| e.to_string())?;
    if o.sample {
        let c = clock();
        mailcraft_engine::sample::seed_if_empty_at(&store, c.now, i64::from(c.offset)).map_err(|e| e.to_string())?;
    }
    let mut session = Session::open(Some(store.clone()), clock());
    // The settings as they were left (they were lost at each start).
    let mut kept = kept::Kept::restore(&o.data, &mut session);
    // Signing in with the browser, where this build names its Google or Microsoft app.
    session.oauth_available = mailcraft_net::oauth::available();
    // Passwords in Windows' Credential Manager; the sample mailbox's, which has none, in memory.
    let credentials: Arc<dyn Credentials> = if o.sample { Arc::new(MemoryCredentials::default()) } else { Arc::new(keychain::Keychain) };
    let mut pool = Pool::new(store, credentials);

    let (tx, rx) = mpsc::channel();
    let waker = tx.clone();
    pool.set_waker(Arc::new(move || {
        let _ = waker.send(Wake::Network);
    }));
    read_stdin(tx);

    let mut out = protocol::Out;
    let mut seen = (session.revision, session.notices.len());
    out.event(json!({"event": "ready", "version": env!("CARGO_PKG_VERSION")}));
    loop {
        match rx.recv_timeout(TICK) {
            Ok(Wake::Line(line)) => {
                let answer = protocol::answer(&mut session, &line);
                out.line(&answer);
            }
            Ok(Wake::Network) | Err(RecvTimeoutError::Timeout) => {}
            Ok(Wake::Closed) | Err(RecvTimeoutError::Disconnected) => return Ok(()),
        }
        pump(&mut session, &mut pool, &mut out);
        kept.save(&session);
        seen = tell_changes(&session, seen, &mut out);
    }
}

/// Request lines, read on a thread of their own.
fn read_stdin(tx: Sender<Wake>) {
    std::thread::spawn(move || {
        for line in std::io::stdin().lock().lines() {
            let Ok(line) = line else { break };
            if !line.trim().is_empty() && tx.send(Wake::Line(line)).is_err() {
                return;
            }
        }
        let _ = tx.send(Wake::Closed);
    });
}

/// The network's events into the session, the session's jobs to the network, and the clock.
fn pump(session: &mut Session, pool: &mut Pool, out: &mut protocol::Out) {
    let c = clock();
    session.set_clock(c.now, c.offset);
    for e in pool.poll() {
        session.apply(e);
    }
    session.tick();
    // Pages to open in the browser (a sign-in with Google or Microsoft): the window opens them.
    for url in std::mem::take(&mut session.open_urls) {
        out.event(json!({"event": "openUrl", "url": url}));
    }
    // Mail that just came: the window shows it as Windows notifications (five at most).
    let news = session.take_new_mail();
    if !news.is_empty() {
        let messages: Vec<serde_json::Value> = news.iter().take(5).map(state::notice_row).collect();
        out.event(json!({"event": "newMail", "count": news.len(), "messages": messages}));
    }
    for j in session.take_jobs() {
        pool.submit(j);
    }
}

/// Says `changed` when the session's revision moved, and each notice added since `seen`.
fn tell_changes(session: &Session, seen: (u64, usize), out: &mut protocol::Out) -> (u64, usize) {
    let (revision, notices) = seen;
    // The list of notices may have been trimmed: then all of it is news.
    let start = if session.notices.len() < notices { 0 } else { notices };
    for n in session.notices.iter().skip(start) {
        out.event(json!({"event": "notice", "text": italiano::notice(&n.text), "error": n.error}));
    }
    if session.revision != revision {
        out.event(json!({"event": "changed", "revision": session.revision}));
    }
    (session.revision, session.notices.len())
}

/// The value of `v` at `k` as a string, or "".
pub(crate) fn text<'a>(v: &'a Value, k: &str) -> &'a str {
    v.get(k).and_then(Value::as_str).unwrap_or_default()
}
