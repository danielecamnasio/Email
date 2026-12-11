//! The open message as a page for the window's web view: built here, from the engine's own
//! reading of the HTML body (its lines of formatted text and its tables), with only the tags
//! and styles this file writes. Nothing of the sender's code reaches the page: no script, no
//! style sheet, no form, no frame. Pictures are written into the page (`data:`): the ones the
//! message carries, and those from the web once the engine has loaded them, which it does only
//! when the user asks (or the sender is trusted). The page names nothing on the network.

use mailcraft_engine::Session;
use mailcraft_engine::mime::layout::{Align, Block, Cell, Line, Table, VAlign, Width};
use mailcraft_engine::mime::{Rise, Span};
use mailcraft_engine::model::MessageKey;
use serde_json::{Value, json};

/// Tables inside tables, at most: deeper ones are flattened into their text.
const DEPTH_MAX: usize = 24;

/// The most bytes of pictures written into one page.
const PICTURES_MAX: usize = 24 * 1024 * 1024;

/// The open message's page: `{"key", "html", "remote", "allowed", "ready"}`, or `null` when
/// there's nothing to show this way (no message open, plain text, not downloaded yet).
pub(crate) fn open_message(s: &Session) -> Value {
    let Some(r) = &s.reading else { return Value::Null };
    let Some(p) = r.parsed.as_ref() else { return Value::Null };
    if !p.had_html || (p.rich.is_empty() && p.layout.is_empty()) {
        return Value::Null;
    }
    let remote = s.remote_pictures();
    let ready = remote.iter().filter(|u| matches!(s.pictures.get(*u), Some(mailcraft_engine::Picture::Ready(_)))).count();
    let mut page = Page { s, key: &r.key, out: String::new(), pictures: 0 };
    if p.layout.is_empty() {
        page.lines(&p.rich);
    } else {
        page.blocks(&p.layout, 0);
    }
    json!({
        "key": r.key.to_id(),
        "html": wrap(&page.out),
        "remote": remote.len(),
        "allowed": s.pictures_allowed(),
        "ready": ready,
    })
}

/// The page around the message: white, as mail is written to be read, whatever the window's theme.
fn wrap(body: &str) -> String {
    format!(
        "<!DOCTYPE html><html><head><meta charset=\"utf-8\">\
         <meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; img-src data:; style-src 'unsafe-inline'\">\
         <style>html,body{{margin:0;padding:0;background:#fff;color:#1b1b1b}}\
         body{{font-family:'Segoe UI',Aptos,Calibri,Arial,sans-serif;font-size:14px;line-height:1.45;padding:4px 2px 16px;overflow-wrap:anywhere}}\
         img{{max-width:100%;height:auto}}a{{color:#0f6cbd}}table{{border-collapse:separate}}code{{font-family:Consolas,monospace}}</style>\
         </head><body>{body}</body></html>"
    )
}

struct Page<'a> {
    s: &'a Session,
    key: &'a MessageKey,
    out: String,
    /// Bytes of pictures written so far.
    pictures: usize,
}

impl Page<'_> {
    fn blocks(&mut self, blocks: &[Block], depth: usize) {
        for b in blocks {
            match b {
                Block::Text(lines) => self.lines(lines),
                Block::Table(t) if depth < DEPTH_MAX => self.table(t, depth + 1),
                Block::Table(t) => {
                    for cell in t.rows.iter().flatten() {
                        self.blocks(&cell.blocks, depth);
                    }
                }
            }
        }
    }

    fn lines(&mut self, lines: &[Vec<Span>]) {
        for line in lines {
            if line.iter().all(|s| s.text.trim().is_empty() && s.image.is_none()) {
                self.out.push_str("<div><br></div>");
                continue;
            }
            self.out.push_str("<div>");
            for span in line {
                self.span(span);
            }
            self.out.push_str("</div>");
        }
    }

    fn span(&mut self, s: &Span) {
        if let Some(src) = &s.image {
            self.picture(src, s);
            return;
        }
        let mut css = Vec::new();
        if let Some(c) = s.color {
            css.push(format!("color:{}", hex(c)));
        }
        if let Some(c) = s.background {
            css.push(format!("background:{}", hex(c)));
        }
        if s.heading > 0 {
            let size = [0, 28, 22, 18, 16, 14, 13].get(usize::from(s.heading)).copied().unwrap_or(14);
            css.push(format!("font-size:{size}px;font-weight:600"));
        } else if let Some(px) = s.size {
            css.push(format!("font-size:{}px", px.clamp(8, 48)));
        }
        if let Some(f) = s.font.as_deref().map(font_name).filter(|f| !f.is_empty()) {
            css.push(format!("font-family:'{f}',sans-serif"));
        }
        let mut open = String::new();
        let mut close = String::new();
        let mut tag = |o: &str, c: &str| {
            open.push_str(o);
            close.insert_str(0, c);
        };
        if let Some(href) = s.link.as_deref().filter(|h| safe_link(h)) {
            tag(&format!("<a href=\"{}\">", attr(href)), "</a>");
        }
        if s.bold {
            tag("<b>", "</b>");
        }
        if s.italic {
            tag("<i>", "</i>");
        }
        if s.strike {
            tag("<s>", "</s>");
        }
        if s.code {
            tag("<code>", "</code>");
        }
        match s.rise {
            Rise::Sup => tag("<sup>", "</sup>"),
            Rise::Sub => tag("<sub>", "</sub>"),
            Rise::Normal => {}
        }
        if !css.is_empty() {
            tag(&format!("<span style=\"{}\">", css.join(";")), "</span>");
        }
        self.out.push_str(&open);
        self.out.push_str(&text(&s.text));
        self.out.push_str(&close);
    }

    /// A picture: written into the page when it's here, else its description in its place.
    fn picture(&mut self, src: &str, s: &Span) {
        let bytes = self.s.picture_bytes(self.key, src);
        let data = bytes.as_deref().and_then(|b| picture_type(b).map(|t| (t, b)));
        let Some((kind, b)) = data.filter(|(_, b)| self.pictures.saturating_add(b.len()) <= PICTURES_MAX) else {
            let alt = s.text.trim();
            if !alt.is_empty() {
                self.out.push_str(&format!("<span style=\"color:#6b6b6b\">[{}]</span>", text(alt)));
            }
            return;
        };
        self.pictures = self.pictures.saturating_add(b.len());
        let mut css = String::from("max-width:100%;height:auto");
        if let Some(size) = &s.image_size {
            match size.width {
                Some(Width::Px(px)) => css.push_str(&format!(";width:{}px", px.min(2000))),
                Some(Width::Percent(pc)) => css.push_str(&format!(";width:{}%", pc.min(100))),
                None => {}
            }
            if let Some(m) = size.max_width {
                css.push_str(&format!(";max-width:min(100%,{}px)", m.min(4000)));
            }
        }
        let img = format!("<img alt=\"{}\" style=\"{css}\" src=\"data:{kind};base64,{}\">", attr(s.text.trim()), base64(b));
        match s.link.as_deref().filter(|h| safe_link(h)) {
            Some(href) => self.out.push_str(&format!("<a href=\"{}\">{img}</a>", attr(href))),
            None => self.out.push_str(&img),
        }
    }

    fn table(&mut self, t: &Table, depth: usize) {
        let mut css = Vec::new();
        match t.width {
            Some(Width::Px(px)) => css.push(format!("width:{}px;max-width:100%", px.min(4000))),
            Some(Width::Percent(pc)) => css.push(format!("width:{}%", pc.min(100))),
            None if !t.fit => css.push("width:100%".into()),
            None => {}
        }
        match t.align {
            Align::Center => css.push("margin-left:auto;margin-right:auto".into()),
            Align::Right => css.push("margin-left:auto".into()),
            Align::Left => {}
        }
        if let Some(c) = t.background {
            css.push(format!("background:{}", hex(c)));
        }
        if let Some(r) = t.radius {
            css.push(format!("border-radius:{}px", r.min(64)));
        }
        if let Some(l) = &t.border {
            css.push(format!("border:{}", line(l)));
        }
        let spacing = t.spacing.unwrap_or(0).min(64);
        let padding = t.padding.unwrap_or(0).min(64);
        self.out.push_str(&format!("<table cellspacing=\"{spacing}\" style=\"{}\">", css.join(";")));
        for row in &t.rows {
            self.out.push_str("<tr>");
            for cell in row {
                self.cell(cell, padding, depth);
            }
            self.out.push_str("</tr>");
        }
        self.out.push_str("</table>");
    }

    fn cell(&mut self, c: &Cell, padding: u16, depth: usize) {
        let mut css = Vec::new();
        match c.width {
            Some(Width::Px(px)) => css.push(format!("width:{}px", px.min(4000))),
            Some(Width::Percent(pc)) => css.push(format!("width:{}%", pc.min(100))),
            None => {}
        }
        if let Some(b) = c.background {
            css.push(format!("background:{}", hex(b)));
        }
        css.push(format!(
            "text-align:{}",
            match c.align {
                Align::Left => "left",
                Align::Center => "center",
                Align::Right => "right",
            }
        ));
        css.push(format!(
            "vertical-align:{}",
            match c.valign {
                VAlign::Top => "top",
                VAlign::Middle => "middle",
                VAlign::Bottom => "bottom",
            }
        ));
        match c.padding {
            Some([t, r, b, l]) => css.push(format!("padding:{}px {}px {}px {}px", t.min(64), r.min(64), b.min(64), l.min(64))),
            None => css.push(format!("padding:{padding}px")),
        }
        if let Some(h) = c.height {
            css.push(format!("height:{}px", h.min(2000)));
        }
        if let Some(r) = c.radius {
            css.push(format!("border-radius:{}px", r.min(64)));
        }
        for (side, l) in ["top", "right", "bottom", "left"].iter().zip(&c.borders) {
            if let Some(l) = l {
                css.push(format!("border-{side}:{}", line(l)));
            }
        }
        let span = c.span.clamp(1, 64);
        self.out.push_str(&format!("<td colspan=\"{span}\" style=\"{}\">", css.join(";")));
        self.blocks(&c.blocks, depth);
        self.out.push_str("</td>");
    }
}

fn hex(c: [u8; 3]) -> String {
    format!("#{:02x}{:02x}{:02x}", c[0], c[1], c[2])
}

fn line(l: &Line) -> String {
    format!("{}px solid {}", l.width.min(8), hex(l.color))
}

/// A typeface's name with nothing but letters, digits, spaces and dashes: it goes in a style.
fn font_name(f: &str) -> String {
    f.chars().filter(|c| c.is_alphanumeric() || *c == ' ' || *c == '-').take(64).collect()
}

/// Links the page may carry: to the web and to an address. A click opens them outside the window.
fn safe_link(href: &str) -> bool {
    let h = href.trim().to_ascii_lowercase();
    (h.starts_with("https://") || h.starts_with("http://") || h.starts_with("mailto:")) && href.len() <= 4096
}

/// Text as HTML.
fn text(s: &str) -> String {
    let mut out = String::with_capacity(s.len());
    for c in s.chars() {
        match c {
            '&' => out.push_str("&amp;"),
            '<' => out.push_str("&lt;"),
            '>' => out.push_str("&gt;"),
            '\u{a0}' => out.push_str("&nbsp;"),
            c => out.push(c),
        }
    }
    out
}

/// Text in a quoted attribute.
fn attr(s: &str) -> String {
    text(s).replace('"', "&quot;").replace('\'', "&#39;")
}

/// What a picture is, by its first bytes: only these four are written into the page.
fn picture_type(b: &[u8]) -> Option<&'static str> {
    if b.starts_with(b"\x89PNG") {
        Some("image/png")
    } else if b.starts_with(b"\xff\xd8\xff") {
        Some("image/jpeg")
    } else if b.starts_with(b"GIF8") {
        Some("image/gif")
    } else if b.len() > 12 && b.starts_with(b"RIFF") && b.get(8..12) == Some(b"WEBP") {
        Some("image/webp")
    } else {
        None
    }
}

fn base64(b: &[u8]) -> String {
    const A: &[u8; 64] = b"ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
    let mut out = String::with_capacity(b.len().div_ceil(3) * 4);
    for chunk in b.chunks(3) {
        let n = chunk.iter().enumerate().fold(0u32, |n, (i, byte)| n | (u32::from(*byte) << (16 - 8 * i)));
        for i in 0..4 {
            if i <= chunk.len() {
                let idx = usize::try_from((n >> (18 - 6 * i)) & 63).unwrap_or(0);
                out.push(char::from(A.get(idx).copied().unwrap_or(b'A')));
            } else {
                out.push('=');
            }
        }
    }
    out
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn base64_is_standard() {
        assert_eq!(base64(b""), "");
        assert_eq!(base64(b"f"), "Zg==");
        assert_eq!(base64(b"fo"), "Zm8=");
        assert_eq!(base64(b"foo"), "Zm9v");
        assert_eq!(base64(b"foobar"), "Zm9vYmFy");
    }

    #[test]
    fn nothing_of_the_senders_code_gets_through() {
        assert_eq!(text("<script>alert(1)</script>"), "&lt;script&gt;alert(1)&lt;/script&gt;");
        assert_eq!(attr("\" onmouseover=\"x"), "&quot; onmouseover=&quot;x");
        assert!(!safe_link("javascript:alert(1)"));
        assert!(!safe_link("data:text/html,x"));
        assert!(safe_link("https://example.com/a?b=1"));
        assert_eq!(font_name("Arial'; background:url(x)"), "Arial backgroundurlx");
    }
}
