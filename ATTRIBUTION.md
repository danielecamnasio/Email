# Third-party assets

Every non-code asset in this repository has a row here (path, author, source, licence).
`cargo xtask assets` (part of `cargo xtask ci`) fails otherwise.

None of this repository's assets are third-party: the interface icons are drawn in code
(`crates/ui-egui/src/look/icons.rs`), the sample picture is generated in code, and the UI uses an
installed system font when one is found. The app does carry egui's built-in fonts, which come in
with the `epaint_default_fonts` crate (egui's fallbacks for text, symbols and emoji, under their
own licences, in the crate beside each font): Ubuntu Light (Ubuntu Font Licence 1.0), Hack (MIT
and the Bitstream Vera licence), Noto Emoji (SIL Open Font License 1.1), and John Slegers'
emoji-icon-font with egui's subset of it, egui-icons (MIT). Builds made with `CRAFT_FONTS_DIR` (the releases) embed
the fonts listed in [storytold/craft-fonts](https://github.com/storytold/craft-fonts)' `ATTRIBUTION.md`
(SIL Open Font License 1.1); none are in this repository, and each one's licence is shown on the
About page. Builds made with `CRAFT_I18N_DIR` (CI and the releases) embed, through `craft-proof`,
the English Language data of [storytold/craft-i18n](https://github.com/storytold/craft-i18n) at
the commit in `craft-i18n.rev`: the last two rows below, none of it in this repository; SCOWL's
notice is shown on the About page. The app icon files in `assets/app-icon/`
are rendered by `cargo xtask icons` from MailCraft's own drawing in `xtask/src/icons.rs`.

`crates/pst` was written from Microsoft's published MS-PST specification. Microsoft's
[outlook-pst](https://github.com/microsoft/outlook-pst-rs) reader and Dong Shin's
[outlook-pst-rw](https://github.com/dongs0104/outlook-pst-rs) writer (both MIT) were read to check
how real files behave, and its results were compared with theirs.

| Path | Author | Source | Licence |
|---|---|---|---|
| `docs/images/reading.png` | MailCraft contributors | Screenshot of MailCraft's own sample mailbox | MIT OR Apache-2.0 |
| `docs/images/search-dark.png` | MailCraft contributors | Screenshot of MailCraft's own sample mailbox | MIT OR Apache-2.0 |
| `docs/images/compose.png` | MailCraft contributors | Screenshot of MailCraft's own sample mailbox | MIT OR Apache-2.0 |
| `assets/app-icon/hicolor/128x128/apps/io.github.zidan44.MailCraft.png` | MailCraft contributors | Rendered by `cargo xtask icons` (`xtask/src/icons.rs`) | MIT OR Apache-2.0 |
| `assets/app-icon/hicolor/16x16/apps/io.github.zidan44.MailCraft.png` | MailCraft contributors | Rendered by `cargo xtask icons` (`xtask/src/icons.rs`) | MIT OR Apache-2.0 |
| `assets/app-icon/hicolor/24x24/apps/io.github.zidan44.MailCraft.png` | MailCraft contributors | Rendered by `cargo xtask icons` (`xtask/src/icons.rs`) | MIT OR Apache-2.0 |
| `assets/app-icon/hicolor/256x256/apps/io.github.zidan44.MailCraft.png` | MailCraft contributors | Rendered by `cargo xtask icons` (`xtask/src/icons.rs`) | MIT OR Apache-2.0 |
| `assets/app-icon/hicolor/32x32/apps/io.github.zidan44.MailCraft.png` | MailCraft contributors | Rendered by `cargo xtask icons` (`xtask/src/icons.rs`) | MIT OR Apache-2.0 |
| `assets/app-icon/hicolor/48x48/apps/io.github.zidan44.MailCraft.png` | MailCraft contributors | Rendered by `cargo xtask icons` (`xtask/src/icons.rs`) | MIT OR Apache-2.0 |
| `assets/app-icon/hicolor/512x512/apps/io.github.zidan44.MailCraft.png` | MailCraft contributors | Rendered by `cargo xtask icons` (`xtask/src/icons.rs`) | MIT OR Apache-2.0 |
| `assets/app-icon/hicolor/64x64/apps/io.github.zidan44.MailCraft.png` | MailCraft contributors | Rendered by `cargo xtask icons` (`xtask/src/icons.rs`) | MIT OR Apache-2.0 |
| `assets/app-icon/hicolor/scalable/apps/io.github.zidan44.MailCraft.svg` | MailCraft contributors | Rendered by `cargo xtask icons` (`xtask/src/icons.rs`) | MIT OR Apache-2.0 |
| `assets/app-icon/mailcraft-1024.png` | MailCraft contributors | Rendered by `cargo xtask icons` (`xtask/src/icons.rs`) | MIT OR Apache-2.0 |
| `fuzz/seeds/photo/geotagged.jpg` | MailCraft contributors | Written byte by byte as a fuzzing seed (a few header bytes, no picture) | MIT OR Apache-2.0 |
| `fuzz/seeds/photo/geotagged.png` | MailCraft contributors | Written byte by byte as a fuzzing seed (a few header bytes, no picture) | MIT OR Apache-2.0 |
| `crates/smime/testdata/encrypted-cbc.eml` | MailCraft contributors | Made with `openssl cms` from MailCraft's own test certificates (S/MIME tests) | MIT OR Apache-2.0 |
| `crates/smime/testdata/encrypted-gcm.eml` | MailCraft contributors | Made with `openssl cms` from MailCraft's own test certificates (S/MIME tests) | MIT OR Apache-2.0 |
| `crates/smime/testdata/signed-clear.eml` | MailCraft contributors | Made with `openssl cms` from MailCraft's own test certificates (S/MIME tests) | MIT OR Apache-2.0 |
| `crates/smime/testdata/signed-ec.eml` | MailCraft contributors | Made with `openssl cms` from MailCraft's own test certificates (S/MIME tests) | MIT OR Apache-2.0 |
| `crates/smime/testdata/signed-encrypted.eml` | MailCraft contributors | Made with `openssl cms` from MailCraft's own test certificates (S/MIME tests) | MIT OR Apache-2.0 |
| `crates/smime/testdata/signed-opaque.eml` | MailCraft contributors | Made with `openssl cms` from MailCraft's own test certificates (S/MIME tests) | MIT OR Apache-2.0 |
| `crates/smime/testdata/signed-tampered.eml` | MailCraft contributors | Made with `openssl cms` from MailCraft's own test certificates (S/MIME tests) | MIT OR Apache-2.0 |
| `assets/app-icon/mailcraft.icns` | MailCraft contributors | Rendered by `cargo xtask icons` (`xtask/src/icons.rs`) | MIT OR Apache-2.0 |
| `assets/app-icon/mailcraft.ico` | MailCraft contributors | Rendered by `cargo xtask icons` (`xtask/src/icons.rs`) | MIT OR Apache-2.0 |
| craft-i18n Language data (optional build input, not files in this repo): the SCOWL English spelling dictionaries (`language-data/en-us/`, `en-gb/`, `en-ca/` and `en-au/`: `spelling.aff`, `spelling.dic` and `LICENCE-SCOWL.txt`) | Kevin Atkinson (SCOWL, with Australian data by Benjamin Titze); affix files from Geoff Kuenning's Ispell | SCOWL `rel-2026.02.25` Hunspell dictionaries (https://github.com/en-wl/wordlist/releases/tag/rel-2026.02.25), unmodified, through craft-i18n; each file's SHA-256 is in the Language data section of craft-i18n's `ATTRIBUTION.md`. Embedded by `craft-proof` only when built with `CRAFT_I18N_DIR` | LicenseRef-SCOWL AND BSD-3-Clause (the word lists: SCOWL's licence and Benjamin Titze's permissive notice; the affix files: Ispell's BSD licence, clause 4 removed with Geoff Kuenning's permission); the notice is shown in **File › About** |
| craft-i18n Language data (optional build input, not files in this repo): craft-proof's other English data (`language-data/en-us/en-us.dic`, `hyphenation.pat`, `en-extra.txt`, `en-variants.txt`) and its Russian word supplement (`language-data/ru/ru-extra.txt`) | Grady Ward (Moby Hyphenator II word list); DesignCraft and WordCraft contributors | craft-i18n `language-data/` (sources in its `ATTRIBUTION.md`). Embedded by `craft-proof` only when built with `CRAFT_I18N_DIR`; `CRAFT_PROOF_EMBED=en` (`.cargo/config.toml`) leaves out the other languages' hyphenation patterns | LicenseRef-Public-Domain (`en-us.dic`), CC0-1.0 (`hyphenation.pat`), MIT OR Apache-2.0 (the word supplements and variants) |
| `winui/Assets/AppIcon.svg` | Daniele Camnasio | Drawn for Email: the stamp with the paper plane and the orange E | MIT OR Apache-2.0 |
| `winui/Assets/AppIcon-originale.svg` | Daniele Camnasio | Drawn for Email (the first version) | MIT OR Apache-2.0 |
| `winui/Assets/AppIcon.ico` | Daniele Camnasio | Rendered from `winui/Assets/AppIcon.svg` by `winui/Assets/icone.py` | MIT OR Apache-2.0 |
| `winui/Assets/AppIcon.png` | Daniele Camnasio | Rendered from `winui/Assets/AppIcon.svg` by `winui/Assets/icone.py` | MIT OR Apache-2.0 |
| `winui/Assets/CalendarIcon.svg` | Daniele Camnasio | Drawn for Email: Calendar's icon (the tilted pink card, the C) | MIT OR Apache-2.0 |
| `winui/Assets/CalendarIcon.ico` | Daniele Camnasio | Rendered from `winui/Assets/CalendarIcon.svg` by `winui/Assets/icone.py` | MIT OR Apache-2.0 |
| `winui/Assets/CalendarIcon.png` | Daniele Camnasio | Rendered from `winui/Assets/CalendarIcon.svg` by `winui/Assets/icone.py` | MIT OR Apache-2.0 |
| `winui/Assets/PeopleIcon.svg` | Daniele Camnasio | Drawn for Email: People's icon (the blue card, the P) | MIT OR Apache-2.0 |
| `winui/Assets/PeopleIcon.ico` | Daniele Camnasio | Rendered from `winui/Assets/PeopleIcon.svg` by `winui/Assets/icone.py` | MIT OR Apache-2.0 |
| `winui/Assets/PeopleIcon.png` | Daniele Camnasio | Rendered from `winui/Assets/PeopleIcon.svg` by `winui/Assets/icone.py` | MIT OR Apache-2.0 |
| `winui/Assets/TasksIcon.svg` | Daniele Camnasio | Drawn for Email: Attività's icon (the green note, the N) | MIT OR Apache-2.0 |
| `winui/Assets/TasksIcon.ico` | Daniele Camnasio | Rendered from `winui/Assets/TasksIcon.svg` by `winui/Assets/icone.py` | MIT OR Apache-2.0 |
| `winui/Assets/TasksIcon.png` | Daniele Camnasio | Rendered from `winui/Assets/TasksIcon.svg` by `winui/Assets/icone.py` | MIT OR Apache-2.0 |
| `winui/Assets/MailRail.svg` | Daniele Camnasio | Drawn for Email: Email's stamp without the E, for the modules rail | MIT OR Apache-2.0 |
| `winui/Assets/MailRail.png` | Daniele Camnasio | Rendered from `winui/Assets/MailRail.svg` by `winui/Assets/icone.py` | MIT OR Apache-2.0 |
| `winui/Assets/MailRail.ico` | Daniele Camnasio | Rendered from `winui/Assets/MailRail.svg` by `winui/Assets/icone.py`, for the jump list | MIT OR Apache-2.0 |
| `winui/Assets/CalendarRail.svg` | Daniele Camnasio | Drawn for Email: Calendar's icon without the C, for the modules rail | MIT OR Apache-2.0 |
| `winui/Assets/CalendarRail.png` | Daniele Camnasio | Rendered from `winui/Assets/CalendarRail.svg` by `winui/Assets/icone.py` | MIT OR Apache-2.0 |
| `winui/Assets/CalendarRail.ico` | Daniele Camnasio | Rendered from `winui/Assets/CalendarRail.svg` by `winui/Assets/icone.py`, for the jump list | MIT OR Apache-2.0 |
| `winui/Assets/PeopleRail.svg` | Daniele Camnasio | Drawn for Email: People's icon without the P, for the modules rail | MIT OR Apache-2.0 |
| `winui/Assets/PeopleRail.png` | Daniele Camnasio | Rendered from `winui/Assets/PeopleRail.svg` by `winui/Assets/icone.py` | MIT OR Apache-2.0 |
| `winui/Assets/PeopleRail.ico` | Daniele Camnasio | Rendered from `winui/Assets/PeopleRail.svg` by `winui/Assets/icone.py`, for the jump list | MIT OR Apache-2.0 |
| `winui/Assets/TasksRail.svg` | Daniele Camnasio | Drawn for Email: the green note with the tick, Attività in the modules rail | MIT OR Apache-2.0 |
| `winui/Assets/TasksRail.png` | Daniele Camnasio | Rendered from `winui/Assets/TasksRail.svg` by `winui/Assets/icone.py` | MIT OR Apache-2.0 |
| `winui/Assets/TasksRail.ico` | Daniele Camnasio | Rendered from `winui/Assets/TasksRail.svg` by `winui/Assets/icone.py`, for the jump list | MIT OR Apache-2.0 |
| `winui/Assets/DocumentsRail.ico` | Daniele Camnasio | Rendered from `winui/Assets/DocumentsRail.svg` by `winui/Assets/icone.py`, for the Start menu's link to the app | MIT OR Apache-2.0 |
| `winui/Assets/DriveRail.ico` | Daniele Camnasio | Rendered from `winui/Assets/DriveRail.svg` by `winui/Assets/icone.py`, for the Start menu's link to the app | MIT OR Apache-2.0 |
| `winui/Assets/SheetsRail.ico` | Daniele Camnasio | Rendered from `winui/Assets/SheetsRail.svg` by `winui/Assets/icone.py`, for the Start menu's link to the app | MIT OR Apache-2.0 |
| `winui/Assets/SlidesRail.ico` | Daniele Camnasio | Rendered from `winui/Assets/SlidesRail.svg` by `winui/Assets/icone.py`, for the Start menu's link to the app | MIT OR Apache-2.0 |
| `winui/Assets/DocumentsRail.svg` | Daniele Camnasio | Drawn for Email: Documenti (the orange sheet and pen), for the modules rail | MIT OR Apache-2.0 |
| `winui/Assets/DocumentsRail.png` | Daniele Camnasio | Rendered from `winui/Assets/DocumentsRail.svg` by `winui/Assets/icone.py` | MIT OR Apache-2.0 |
| `winui/Assets/DocumentsIcon.svg` | Daniele Camnasio | Drawn for Email: Documenti's icon with the D | MIT OR Apache-2.0 |
| `winui/Assets/DocumentsIcon.ico` | Daniele Camnasio | Rendered from `winui/Assets/DocumentsIcon.svg` by `winui/Assets/icone.py` | MIT OR Apache-2.0 |
| `winui/Assets/DocumentsIcon.png` | Daniele Camnasio | Rendered from `winui/Assets/DocumentsIcon.svg` by `winui/Assets/icone.py` | MIT OR Apache-2.0 |
| `winui/Assets/SheetsIcon.svg` | Daniele Camnasio | Drawn for Email: Tabelle's icon with the T | MIT OR Apache-2.0 |
| `winui/Assets/SheetsIcon.ico` | Daniele Camnasio | Rendered from `winui/Assets/SheetsIcon.svg` by `winui/Assets/icone.py` | MIT OR Apache-2.0 |
| `winui/Assets/SheetsIcon.png` | Daniele Camnasio | Rendered from `winui/Assets/SheetsIcon.svg` by `winui/Assets/icone.py` | MIT OR Apache-2.0 |
| `winui/Assets/SlidesIcon.svg` | Daniele Camnasio | Drawn for Email: Presentazioni's icon with the P | MIT OR Apache-2.0 |
| `winui/Assets/SlidesIcon.ico` | Daniele Camnasio | Rendered from `winui/Assets/SlidesIcon.svg` by `winui/Assets/icone.py` | MIT OR Apache-2.0 |
| `winui/Assets/SlidesIcon.png` | Daniele Camnasio | Rendered from `winui/Assets/SlidesIcon.svg` by `winui/Assets/icone.py` | MIT OR Apache-2.0 |
| `winui/Assets/DriveRail.svg` | Daniele Camnasio | Drawn for Email: Drive (the violet cloud), for the modules rail | MIT OR Apache-2.0 |
| `winui/Assets/DriveRail.png` | Daniele Camnasio | Rendered from `winui/Assets/DriveRail.svg` by `winui/Assets/icone.py` | MIT OR Apache-2.0 |
| `winui/Assets/SheetsRail.svg` | Daniele Camnasio | Drawn for Email: Tabelle (the blue sheet and bars), for the modules rail | MIT OR Apache-2.0 |
| `winui/Assets/SheetsRail.png` | Daniele Camnasio | Rendered from `winui/Assets/SheetsRail.svg` by `winui/Assets/icone.py` | MIT OR Apache-2.0 |
| `winui/Assets/SlidesRail.svg` | Daniele Camnasio | Drawn for Email: Presentazioni (the green slide on its stand), for the modules rail | MIT OR Apache-2.0 |
| `winui/Assets/SlidesRail.png` | Daniele Camnasio | Rendered from `winui/Assets/SlidesRail.svg` by `winui/Assets/icone.py` | MIT OR Apache-2.0 |
| `docs/email/Le tappe di Email con WinUI.pdf` | Daniele Camnasio | The guide to the stages, made by `docs/email/genera.py` from `docs/email/contenuto.js` | MIT OR Apache-2.0 |
| `winui/Assets/TitleIcon.svg` | Daniele Camnasio | Drawn for Email: the stamp alone, for the title bar | MIT OR Apache-2.0 |
| `winui/Assets/TitleIcon.png` | Daniele Camnasio | Rendered from `winui/Assets/TitleIcon.svg` by `winui/Assets/icone.py` | MIT OR Apache-2.0 |
| `winui/Assets/TitleIcon.ico` | Daniele Camnasio | Rendered from `winui/Assets/TitleIcon.svg` by `winui/Assets/icone.py` | MIT OR Apache-2.0 |
| `winui/Assets/DeskloftIcon.ico` | Daniele Camnasio | The D of `winui/Assets/TitleLogoLight.svg`, made by `winui/Assets/icone.py`: the installer's icon | MIT OR Apache-2.0 |
| `winui/Assets/DeskloftIcon.png` | Daniele Camnasio | The D of `winui/Assets/TitleLogoLight.svg`, made by `winui/Assets/icone.py` | MIT OR Apache-2.0 |
| `winui/Assets/DriveFolder.ico` | Daniele Camnasio | Drawn for Deskloft: the Deskloft Drive folder's icon in the user's folder | MIT OR Apache-2.0 |
| `winui/Assets/DriveTray.ico` | Daniele Camnasio | The cloud of `winui/Assets/DriveRail.svg` in one colour, made by `winui/Assets/icone.py`: Drive's icon by the clock | MIT OR Apache-2.0 |
| `winui/Assets/DriveTrayDark.ico` | Daniele Camnasio | The cloud of `winui/Assets/DriveRail.svg` in one colour, made by `winui/Assets/icone.py`: Drive's icon by the clock | MIT OR Apache-2.0 |
| `winui/Assets/DocumentsFile.svg` | Daniele Camnasio | Drawn for Deskloft: the icon of Documenti's files | MIT OR Apache-2.0 |
| `winui/Assets/DocumentsFile.ico` | Daniele Camnasio | Rendered from `winui/Assets/DocumentsFile.svg` by `winui/Assets/icone.py` | MIT OR Apache-2.0 |
| `winui/Assets/DocumentsFile.png` | Daniele Camnasio | Rendered from `winui/Assets/DocumentsFile.svg` by `winui/Assets/icone.py` | MIT OR Apache-2.0 |
| `winui/Assets/SheetsFile.svg` | Daniele Camnasio | Drawn for Deskloft: the icon of Tabelle's files | MIT OR Apache-2.0 |
| `winui/Assets/SheetsFile.ico` | Daniele Camnasio | Rendered from `winui/Assets/SheetsFile.svg` by `winui/Assets/icone.py` | MIT OR Apache-2.0 |
| `winui/Assets/SheetsFile.png` | Daniele Camnasio | Rendered from `winui/Assets/SheetsFile.svg` by `winui/Assets/icone.py` | MIT OR Apache-2.0 |
| `winui/Assets/SlidesFile.svg` | Daniele Camnasio | Drawn for Deskloft: the icon of Presentazioni's files | MIT OR Apache-2.0 |
| `winui/Assets/SlidesFile.ico` | Daniele Camnasio | Rendered from `winui/Assets/SlidesFile.svg` by `winui/Assets/icone.py` | MIT OR Apache-2.0 |
| `winui/Assets/SlidesFile.png` | Daniele Camnasio | Rendered from `winui/Assets/SlidesFile.svg` by `winui/Assets/icone.py` | MIT OR Apache-2.0 |
| `winui/installer/WizardSmall.bmp` | Daniele Camnasio | The D of `winui/Assets/TitleLogoLight.svg`, made by `winui/Assets/icone.py`: the installer's picture | MIT OR Apache-2.0 |
| `winui/installer/WizardSmall2x.bmp` | Daniele Camnasio | The D of `winui/Assets/TitleLogoLight.svg`, made by `winui/Assets/icone.py`: the installer's picture | MIT OR Apache-2.0 |
| `winui/installer/WizardLarge.bmp` | Daniele Camnasio | The D of `winui/Assets/TitleLogoLight.svg`, made by `winui/Assets/icone.py`: the installer's picture | MIT OR Apache-2.0 |
| `winui/installer/WizardLarge2x.bmp` | Daniele Camnasio | The D of `winui/Assets/TitleLogoLight.svg`, made by `winui/Assets/icone.py`: the installer's picture | MIT OR Apache-2.0 |
| `winui/Assets/TitleLogoLight.svg` | Daniele Camnasio | Drawn for Deskloft: the logo with its name, dark letters for the light theme | MIT OR Apache-2.0 |
| `winui/Assets/TitleLogoLight.png` | Daniele Camnasio | Rendered from `winui/Assets/TitleLogoLight.svg` by `winui/Assets/icone.py` | MIT OR Apache-2.0 |
| `winui/Assets/TitleLogoDark.svg` | Daniele Camnasio | Drawn for Deskloft: the logo with its name, white letters for the dark theme | MIT OR Apache-2.0 |
| `winui/Assets/TitleLogoDark.png` | Daniele Camnasio | Rendered from `winui/Assets/TitleLogoDark.svg` by `winui/Assets/icone.py` | MIT OR Apache-2.0 |
