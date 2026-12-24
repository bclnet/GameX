//! `gamex-ubisoft` — 1:1 port of .NET project `GameX.Ubisoft`.
//!
//! Module layout mirrors the C# folder/file layout exactly so the two trees
//! can be diffed and updated in parallel. See PORT_MAP.tsv and PORTING.md.

pub mod formats;
pub mod ubisoft;

pub mod bluebyte;
pub mod massive;
pub mod redstorm;
pub mod reflections;
