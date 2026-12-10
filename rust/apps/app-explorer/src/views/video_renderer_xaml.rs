// PORT-SOURCE: Apps/GameX.App.Explorer/Views/VideoRenderer.xaml.cs
// PORT-SHA: b6fc8f093723decf
// PORT-STATUS: partial
//
// C# hosts WMPlayer.OCX in an ActiveX control and passes that control to MediaPlayer.
// Rust has no ActiveX host. Play calls MediaPlayer::play, which returns WMPlayer.OCX.

use std::io::Read;
use eframe::egui;
use gamex::meta::Tag;
use gamex_uncore::formats::media_player::MediaPlayer;

/// VideoRenderer
pub struct VideoRenderer {
    player: MediaPlayer,
    note: String,
}

impl VideoRenderer {
    pub fn new(value: &Tag, format: &Tag) -> Self {
        let ext = format.asStr().unwrap_or(".bik");
        let mut player = MediaPlayer::new();
        let note = match player.open(&bytes(value), ext) {
            Ok(()) => format!("{}\n{}", MediaPlayer::ProgId, player.filePath.clone().unwrap_or_default()),
            Err(e) => e.to_string(),
        };
        Self { player, note }
    }

    pub fn ui(&mut self, ui: &mut egui::Ui) {
        ui.label(&self.note);
        if ui.button("Play").clicked() {
            self.note = match self.player.play() {
                Ok(()) => self.player.filePath.clone().unwrap_or_default(),
                Err(e) => e.to_string(),
            };
        }
    }
}

fn bytes(value: &Tag) -> Vec<u8> {
    match value {
        Tag::Bytes(z) => z.clone(),
        Tag::Stream(z) => {
            let mut g = z.lock().unwrap_or_else(|p| p.into_inner());
            let mut buf = Vec::new();
            let _ = g.read_to_end(&mut buf);
            buf
        }
        _ => Vec::new(),
    }
}
