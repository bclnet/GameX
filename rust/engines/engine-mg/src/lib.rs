//! `gamex-engine-mg` — 1:1 port of .NET project `GameX.Engine.Mg`.
//!
//! Module layout mirrors the C# folder/file layout exactly so the two trees
//! can be diffed and updated in parallel. See PORT_MAP.tsv and PORTING.md.

pub mod mg_arkane;
pub mod mg_bioware;
pub mod mg_object_holder;
pub mod mg_render;
