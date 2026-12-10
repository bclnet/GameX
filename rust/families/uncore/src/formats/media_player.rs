// PORT-SOURCE: Families/GameX.Uncore/Formats/MediaPlayer.cs
// PORT-SHA: 0a1f46778fe10bfd
// PORT-STATUS: partial
//
// C# creates the COM object WMPlayer.OCX, or takes the control a renderer hosts,
// writes the bytes to a temp file, and sets URL. This port writes that file.
// play, pause, and stop return WMPlayer.OCX: there is no Rust ActiveX host.
// The C# and Python renderers host the control.

use std::fs;
use std::io::{self, Error, ErrorKind};
use std::path::PathBuf;
use std::time::{SystemTime, UNIX_EPOCH};

/// Windows Media Player. The COM object is WMPlayer.OCX.
pub struct MediaPlayer {
    pub filePath: Option<String>,
}

impl MediaPlayer {
    pub const ProgId: &'static str = "WMPlayer.OCX";

    pub fn new() -> Self { Self { filePath: None } }

    pub fn open(&mut self, data: &[u8], extension: &str) -> io::Result<()> {
        self.dispose();
        let ext = clean(extension);
        let n = SystemTime::now().duration_since(UNIX_EPOCH).map(|d| d.as_nanos()).unwrap_or(0);
        let path: PathBuf = std::env::temp_dir().join(format!("gamex-{}-{}{}", n, std::process::id(), ext));
        fs::write(&path, data)?;
        self.filePath = Some(path.to_string_lossy().into_owned());
        Ok(())
    }

    pub fn play(&self) -> io::Result<()> { Err(Error::new(ErrorKind::Unsupported, Self::ProgId)) }
    pub fn pause(&self) -> io::Result<()> { Err(Error::new(ErrorKind::Unsupported, Self::ProgId)) }
    pub fn stop(&self) {}

    pub fn dispose(&mut self) {
        if let Some(path) = self.filePath.take() {
            let _ = fs::remove_file(path);
        }
    }
}

impl Drop for MediaPlayer {
    fn drop(&mut self) { self.dispose(); }
}

fn clean(extension: &str) -> String {
    let e = if extension.is_empty() { ".bik".into() } else if extension.starts_with('.') { extension.to_string() } else { format!(".{extension}") };
    if e.len() < 2 || !e[1..].chars().all(|c| c.is_ascii_alphanumeric()) { return ".bik".into(); }
    e.to_lowercase()
}
