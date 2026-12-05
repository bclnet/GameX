//! `gamex-sega` — 1:1 port of .NET project `GameX.Sega`.
//!
//! Module layout mirrors the C# folder/file layout exactly so the two trees
//! can be diffed and updated in parallel. See PORT_MAP.tsv and PORTING.md.

pub mod sega;
pub mod creativeassembly;
pub mod formats;
