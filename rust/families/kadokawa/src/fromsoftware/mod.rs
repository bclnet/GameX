//! `gamex-fromsoftware` — 1:1 port of .NET project `GameX.FromSoftware`.
//!
//! Module layout mirrors the C# folder/file layout exactly so the two trees
//! can be diffed and updated in parallel. See PORT_MAP.tsv and PORTING.md.

pub mod from_software;
pub mod formats;
