//! `gamex-microsoft` — 1:1 port of .NET project `GameX.Microsoft`.
//!
//! Module layout mirrors the C# folder/file layout exactly so the two trees
//! can be diffed and updated in parallel. See PORT_MAP.tsv and PORTING.md.

pub mod formats;
pub mod renderers;
pub mod xbox;
pub mod mojang;
