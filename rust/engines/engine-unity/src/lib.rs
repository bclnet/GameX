//! `gamex-engine-unity` — 1:1 port of .NET project `GameX.Engine.Unity`.
//!
//! Module layout mirrors the C# folder/file layout exactly so the two trees
//! can be diffed and updated in parallel. See PORT_MAP.tsv and PORTING.md.

pub mod scripts;
pub mod unity_arkane;
pub mod unity_bioware;
pub mod unity_beamdog;
pub mod unity_crystal;
pub mod unity_renderware;
pub mod unity_black;
pub mod unity_gamebryo;
pub mod unity_render;
