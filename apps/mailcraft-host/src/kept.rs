//! The settings kept between runs, in `prefs.json` beside the mail: read at the start, as the
//! desktop app reads its own, and written whenever they change (a damaged or unreadable file
//! leaves the settings as they start for everyone; one setting another version wrote does).

use std::path::{Path, PathBuf};

use mailcraft_engine::{Prefs, Session};
use serde_json::Value;

const FILE: &str = "prefs.json";

/// Where they're kept, and what was written last (so an unchanged setting isn't written again).
pub(crate) struct Kept {
    path: PathBuf,
    last: Value,
}

impl Kept {
    /// The settings in `data`, put into `session` with what follows from them before any account
    /// connects: the view the start opens, how much mail is kept, working offline.
    pub(crate) fn restore(data: &Path, session: &mut Session) -> Kept {
        let path = data.join(FILE);
        let saved = std::fs::read(&path).ok().and_then(|b| serde_json::from_slice::<Value>(&b).ok());
        if let Some((p, _)) = saved.as_ref().and_then(Prefs::from_saved) {
            let offline = p.work_offline;
            let keep = (p.keep_messages, p.keep_offline);
            session.prefs = p;
            let start = session.start_view();
            session.open_view(start);
            let d = Prefs::default();
            if keep != (d.keep_messages, d.keep_offline) {
                session.apply_sync_prefs();
            }
            if offline {
                session.set_work_offline(true);
            }
        }
        let last = serde_json::to_value(&session.prefs).unwrap_or(Value::Null);
        Kept { path, last }
    }

    /// The settings written when they changed since the last time (to a file beside, then put
    /// in its place, so a write cut short leaves the last one whole).
    pub(crate) fn save(&mut self, session: &Session) {
        let Ok(now) = serde_json::to_value(&session.prefs) else { return };
        if now == self.last {
            return;
        }
        let Ok(bytes) = serde_json::to_vec_pretty(&now) else { return };
        let beside = self.path.with_extension("json.new");
        if std::fs::write(&beside, bytes).and_then(|()| std::fs::rename(&beside, &self.path)).is_ok() {
            self.last = now;
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use mailcraft_engine::model::dates::Clock;

    #[test]
    fn a_setting_changed_is_there_at_the_next_start() {
        let dir = std::env::temp_dir().join(format!("mailcraft-host-kept-{}", std::process::id()));
        let _ = std::fs::create_dir_all(&dir);
        let mut s = Session::open(None, Clock::new(1_700_000_000, 0));
        let mut kept = Kept::restore(&dir, &mut s);
        assert!(s.prefs.show_favorites, "Favorites show at first");
        s.run("view.favorites", &serde_json::json!({"on": false})).unwrap();
        kept.save(&s);
        let mut again = Session::open(None, Clock::new(1_700_000_000, 0));
        Kept::restore(&dir, &mut again);
        assert!(!again.prefs.show_favorites, "hidden, they stay hidden");
        // A damaged file: the settings start as they do for everyone.
        std::fs::write(dir.join(FILE), b"{not json").unwrap();
        let mut third = Session::open(None, Clock::new(1_700_000_000, 0));
        Kept::restore(&dir, &mut third);
        assert!(third.prefs.show_favorites);
        let _ = std::fs::remove_dir_all(dir);
    }
}
