//! `gamex-ea` — 1:1 port of .NET project `GameX.EA`.
//!
//! Module layout mirrors the C# folder/file layout exactly so the two trees
//! can be diffed and updated in parallel. See PORT_MAP.tsv and PORTING.md.

pub mod ea;

pub mod bioware;
pub mod bullfrog;
pub mod codemasters;
pub mod criterion;
pub mod dice;
pub mod fullcircle;
pub mod maxis;
pub mod motive;
pub mod mythic;
pub mod origin;
pub mod popcap;
pub mod respawn;
