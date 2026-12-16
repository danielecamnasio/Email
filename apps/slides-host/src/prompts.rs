//! The prompts of empty placeholders ("Fai clic per aggiungere un titolo") in Italian.
//!
//! DeckCraft's renderer writes them in English (`PhType::prompt`), unless the layout gives a
//! prompt of its own: so the slide being edited is drawn from a copy of the presentation whose
//! layouts give the Italian ones as theirs. Prompts a file's layouts bring stay as they are.
//! The presentation itself, what's saved, thumbnails and the slide show are left alone.

use std::sync::Arc;

use deckcraft_engine::model::text::{Align, Anchor, Bullet, Run};
use deckcraft_engine::model::{Master, PhType, Presentation, Shape};

/// The prompt for a placeholder of `kind`; `None` for those that show none (footers).
fn prompt(kind: PhType) -> Option<&'static str> {
    Some(match kind {
        PhType::Title | PhType::CtrTitle => "Fai clic per aggiungere un titolo",
        PhType::SubTitle => "Fai clic per aggiungere un sottotitolo",
        PhType::Body | PhType::Obj => "Fai clic per aggiungere del testo",
        PhType::Chart => "Fai clic sull'icona per aggiungere un grafico",
        PhType::Table => "Fai clic sull'icona per aggiungere una tabella",
        PhType::Diagram => "Fai clic sull'icona per aggiungere un elemento grafico",
        PhType::Media => "Fai clic sull'icona per aggiungere un contenuto multimediale",
        PhType::Picture | PhType::ClipArt => "Fai clic sull'icona per aggiungere un'immagine",
        PhType::Date | PhType::Footer | PhType::SlideNum | PhType::Header | PhType::SlideImage => return None,
    })
}

/// Placeholders whose prompt sits at the bottom, under the icon that adds their content.
fn with_icon(kind: PhType) -> bool {
    matches!(kind, PhType::Picture | PhType::Chart | PhType::Table | PhType::Media | PhType::Diagram | PhType::ClipArt)
}

/// The masters with their layouts' placeholders prompting in Italian.
pub fn italian_masters(masters: &[Arc<Master>]) -> Vec<Arc<Master>> {
    masters
        .iter()
        .map(|m| {
            let mut m = (**m).clone();
            for layout in &mut m.layouts {
                for shape in &mut layout.shapes {
                    italian(shape);
                }
            }
            Arc::new(m)
        })
        .collect()
}

fn italian(shape: &mut Shape) {
    let Some(ph) = shape.ph.as_mut() else { return };
    if ph.has_custom_prompt && shape.text.as_ref().is_some_and(|t| !t.is_empty()) {
        return;
    }
    let Some(words) = prompt(ph.kind) else { return };
    let kind = ph.kind;
    ph.has_custom_prompt = true;
    // The layout's own text keeps its formatting (its list styles and the first paragraph's
    // look); only what it says changes.
    let mut body = shape.text.clone().unwrap_or_default();
    let mut para = body.paragraphs.first().cloned().unwrap_or_default();
    let props = para.runs.first().map(|r| r.props.clone()).unwrap_or_default();
    para.runs = vec![Run::with(words, props)];
    if with_icon(kind) {
        body.body.anchor = Some(Anchor::Bottom);
        para.props.align = Some(Align::Center);
        para.props.bullet = Some(Bullet::None);
        para.props.margin_left = Some(0.0);
        para.props.indent = Some(0.0);
        for r in &mut para.runs {
            r.props.size = Some(14.0);
        }
    }
    body.paragraphs = vec![para];
    shape.text = Some(body);
}

/// `doc` with `masters` in place of its own: slides and everything else are shared.
pub fn with_masters(doc: &Presentation, masters: &[Arc<Master>]) -> Presentation {
    let mut d = doc.clone();
    d.masters = masters.to_vec();
    d
}
