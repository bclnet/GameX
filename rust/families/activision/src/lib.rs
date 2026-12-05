//! `gamex-activision` — IW and Blizzard, moved into GameX.Activision.
//!
//! FastFile is the IW engine format. Casc is the Blizzard filesystem client,
//! not an engine. `rust/Cargo.toml` members are unchanged, so this crate is
//! its own workspace and the old crates re-export it.

pub mod activision;
pub mod blizzard;
pub mod formats;
pub mod iw;
