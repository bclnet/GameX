//! `gamex-volition` — 1:1 port of .NET project `GameX.Volition`.
//!
//! Module layout mirrors the C# folder/file layout exactly so the two trees
//! can be diffed and updated in parallel. See PORT_MAP.tsv and PORTING.md.

pub mod games;
pub mod volition;

pub mod formats;
