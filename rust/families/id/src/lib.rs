//! The sources stay here. A re-export of gamex-zenimax would cycle: gamex-zenimax
//! depends on gamex-valve, and gamex-valve depends on gamex-id.
//! `gamex-id` — 1:1 port of .NET project `GameX.ID`.
//!
//! Module layout mirrors the C# folder/file layout exactly so the two trees
//! can be diffed and updated in parallel. See PORT_MAP.tsv and PORTING.md.

pub mod engines;
pub mod formats;
pub mod games;
pub mod id;
