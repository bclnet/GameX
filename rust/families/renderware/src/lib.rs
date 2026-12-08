//! `gamex-renderware` — 1:1 port of .NET project `GameX.RenderWare`.
//!
//! Module layout mirrors the C# folder/file layout exactly so the two trees
//! can be diffed and updated in parallel. See PORT_MAP.tsv and PORTING.md.

pub mod engines;
pub mod formats;
pub mod renderware;
