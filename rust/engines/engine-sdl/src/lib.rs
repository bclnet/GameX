//! `gamex-engine-sdl` — 1:1 port of .NET project `GameX.Engine.Sdl`.
//!
//! Module layout mirrors the C# folder/file layout exactly so the two trees
//! can be diffed and updated in parallel. See PORT_MAP.tsv and PORTING.md.

pub mod sdl_arkane;
pub mod sdl_bioware;
pub mod sdl_object_holder;
pub mod sdl_render;
