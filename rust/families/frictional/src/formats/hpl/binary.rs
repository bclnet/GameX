// PORT-SOURCE: Families/GameX.Frictional/Formats/Hpl/Binary.cs
// PORT-SHA: 25befd9d58f48d62
// PORT-STATUS: partial
//
// Binary_Msh, Binary_Anm, Binary_MapCache, and HplBinary match C#.
// Binary_Hpl is the empty archive stub in this file and is not ported. Binary_Abc stays in Formats/Binary.cs and is not ported.
// A mesh or an animation must be consumed to the last byte. A map cache
// stops after the header counts. .fsb is Uncore Binary_Fsb.

use std::io::{self, Error, ErrorKind, Read, Seek, SeekFrom};
use std::sync::Arc;
use gamex::binary::{Archive, Stream, Task};
use gamex::meta::{FileSource, IHaveMetaInfo, MetaInfo, MetaManager, Tag};

fn fromResult<'a>(value: io::Result<Tag>) -> Task<'a, Tag> { Box::pin(std::future::ready(value)) }
fn node(name: String) -> MetaInfo { MetaInfo::new(Some(name), Tag::None, vec![], false) }
fn formatError(message: String) -> Error { Error::new(ErrorKind::InvalidData, message) }

struct Hpl<'a, R: Read + Seek + ?Sized> {
    r: &'a mut R,
    len: u64,
}

impl<'a, R: Read + Seek + ?Sized> Hpl<'a, R> {
    fn open(r: &'a mut R) -> io::Result<Self> {
        let pos = r.stream_position()?;
        let len = r.seek(SeekFrom::End(0))?;
        r.seek(SeekFrom::Start(pos))?;
        Ok(Self { r, len })
    }

    fn left(&mut self) -> io::Result<i64> { Ok(self.len as i64 - self.r.stream_position()? as i64) }

    fn u32(&mut self, who: &str) -> io::Result<u32> {
        if self.left()? < 4 { return Err(formatError(format!("{who}: truncated"))); }
        let mut b = [0u8; 4];
        self.r.read_exact(&mut b)?;
        Ok(u32::from_le_bytes(b))
    }

    fn u16(&mut self, who: &str) -> io::Result<u16> {
        if self.left()? < 2 { return Err(formatError(format!("{who}: truncated"))); }
        let mut b = [0u8; 2];
        self.r.read_exact(&mut b)?;
        Ok(u16::from_le_bytes(b))
    }

    fn u8(&mut self, who: &str) -> io::Result<u8> {
        if self.r.stream_position()? >= self.len { return Err(formatError(format!("{who}: truncated"))); }
        let mut b = [0u8; 1];
        self.r.read_exact(&mut b)?;
        Ok(b[0])
    }

    fn count(&mut self, who: &str) -> io::Result<i32> {
        let n = self.u32(who)?;
        if n > i32::MAX as u32 { return Err(formatError(format!("{who}: truncated"))); }
        Ok(n as i32)
    }

    fn skip(&mut self, count: i64, size: i32, who: &str) -> io::Result<()> {
        let Some(n) = count.checked_mul(size as i64) else { return Err(formatError(format!("{who}: truncated"))); };
        if count < 0 || n < 0 || self.left()? < n { return Err(formatError(format!("{who}: truncated"))); }
        self.r.seek(SeekFrom::Current(n))?;
        Ok(())
    }

    fn skipCString(&mut self, who: &str) -> io::Result<()> {
        let left = self.left()?;
        let mut i = 0i64;
        while i < left {
            let mut b = [0u8; 1];
            self.r.read_exact(&mut b)?;
            if b[0] == 0 { return Ok(()); }
            i += 1;
        }
        Err(formatError(format!("{who}: truncated")))
    }

    fn end(&mut self, who: &str) -> io::Result<()> {
        let left = self.left()?;
        if left != 0 { return Err(formatError(format!("{who}: {left} bytes left"))); }
        Ok(())
    }

    fn bones(&mut self, count: i32) -> io::Result<i32> {
        let mut n = 0i32;
        for _ in 0..count {
            self.skipCString("Binary_Msh")?;
            self.skipCString("Binary_Msh")?;
            self.skip(16, 4, "Binary_Msh")?;
            let children = self.count("Binary_Msh")?;
            n += 1 + self.bones(children)?;
        }
        Ok(n)
    }

    fn nodes(&mut self, count: i32) -> io::Result<i32> {
        let mut n = 0i32;
        for _ in 0..count {
            self.skipCString("Binary_Msh")?;
            self.skip(16, 4, "Binary_Msh")?;
            let _flags = self.u32("Binary_Msh")?;
            let children = self.count("Binary_Msh")?;
            n += 1 + self.nodes(children)?;
        }
        Ok(n)
    }

    fn submesh(&mut self, version: u32, vertices: &mut i32, indices: &mut i32) -> io::Result<()> {
        self.skipCString("Binary_Msh")?;
        self.skipCString("Binary_Msh")?;
        self.skip(16, 4, "Binary_Msh")?;
        self.skip(3, 4, "Binary_Msh")?;
        let _shape = self.u8("Binary_Msh")?;
        let colliders = self.count("Binary_Msh")?;
        for _ in 0..colliders {
            let _shape = self.u16("Binary_Msh")?;
            self.skip(16, 4, "Binary_Msh")?;
            self.skip(3, 4, "Binary_Msh")?;
            let _player = self.u8("Binary_Msh")?;
        }
        let pairs = self.count("Binary_Msh")?;
        self.skip(pairs as i64, 12, "Binary_Msh")?;
        let verts = self.count("Binary_Msh")?;
        let arrays = self.count("Binary_Msh")?;
        *vertices += verts;
        for _ in 0..arrays {
            let _kind = self.u16("Binary_Msh")?;
            let format = self.u16("Binary_Msh")?;
            let _program = self.u32("Binary_Msh")?;
            let components = self.count("Binary_Msh")?;
            if format > 2 { return Err(formatError(format!("Binary_Msh: unknown element format {format}"))); }
            self.skip(verts as i64 * components as i64, 4, "Binary_Msh")?;
        }
        if version > 7 {
            let lods = self.count("Binary_Msh")?;
            for _ in 0..lods {
                let n = self.count("Binary_Msh")?;
                self.skip(1, 4, "Binary_Msh")?;
                self.skip(n as i64, 4, "Binary_Msh")?;
                *indices += n;
            }
        } else {
            let n = self.count("Binary_Msh")?;
            self.skip(n as i64, 4, "Binary_Msh")?;
            *indices += n;
        }
        Ok(())
    }

    fn animation(&mut self, hasBox: bool, who: &str) -> io::Result<i32> {
        let (_, frames, _) = self.animationCounts(hasBox, who)?;
        Ok(frames)
    }

    fn animationCounts(&mut self, hasBox: bool, who: &str) -> io::Result<(i32, i32, i32)> {
        self.skipCString(who)?;
        self.skip(1, 4, who)?;
        let tracks = self.count(who)?;
        let boxes = if hasBox { self.count(who)? } else { 0 };
        let mut frames = 0i32;
        for _ in 0..tracks {
            self.skipCString(who)?;
            let _flags = self.u16(who)?;
            let n = self.count(who)?;
            self.skip(n as i64, 32, who)?;
            frames += n;
        }
        self.skip(boxes as i64, 28, who)?;
        Ok((tracks, frames, boxes))
    }
}

// #region Binary_Msh

/// HPL2 version 7 and HPL3 version 8. Magic is 0x76034569. Penumbra has no .msh.
pub struct Binary_Msh {
    pub version: u32,
    pub submeshes: i32,
    pub vertices: i32,
    pub indices: i32,
    pub bones: i32,
    pub nodes: i32,
    pub animations: i32,
    pub frames: i32,
}

impl Binary_Msh {
    pub const Magic: u32 = 0x76034569;

    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Self::new(r).map(|s| Tag::Info(Arc::new(s))))
    }

    pub fn new(r: &mut (impl Read + Seek + ?Sized)) -> io::Result<Self> {
        let mut h = Hpl::open(r)?;
        let magic = h.u32("Binary_Msh")?;
        if magic != Self::Magic { return Err(formatError(format!("Binary_Msh: unknown magic {magic:08X}"))); }
        let version = h.u32("Binary_Msh")?;
        if version != 7 && version != 8 { return Err(formatError(format!("Binary_Msh: unknown version {version}"))); }
        let flags = if version > 7 { h.u32("Binary_Msh")? } else { 0 };
        let submeshes = h.count("Binary_Msh")?;
        let _unused = h.u32("Binary_Msh")?;
        let mut bones = 0i32;
        if h.u8("Binary_Msh")? != 0 {
            let n = h.count("Binary_Msh")?;
            bones = h.bones(n)?;
        }
        let n = h.count("Binary_Msh")?;
        let nodes = h.nodes(n)?;
        let mut vertices = 0i32;
        let mut indices = 0i32;
        for _ in 0..submeshes { h.submesh(version, &mut vertices, &mut indices)?; }
        let animations = h.count("Binary_Msh")?;
        let mut frames = 0i32;
        let hasBox = version > 7 && (flags & 3) != 0;
        for _ in 0..animations { frames += h.animation(hasBox, "Binary_Msh")?; }
        h.end("Binary_Msh")?;
        Ok(Self { version, submeshes, vertices, indices, bones, nodes, animations, frames })
    }
}

impl IHaveMetaInfo for Binary_Msh {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, _file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        vec![MetaInfo::new(Some("Mesh".into()), Tag::None, vec![
            node(format!("Version: {}", self.version)),
            node(format!("Submeshes: {}", self.submeshes)),
            node(format!("Vertices: {}", self.vertices)),
            node(format!("Indices: {}", self.indices)),
            node(format!("Bones: {}", self.bones)),
            node(format!("Nodes: {}", self.nodes)),
            node(format!("Animations: {}", self.animations)),
            node(format!("Frames: {}", self.frames)),
        ], false)]
    }
}

// #endregion

// #region Binary_Anm

/// Same magic as a mesh. Version 7 is HPL2, 8 is an HPL3 clip without bounds, 10 stores bounds.
pub struct Binary_Anm {
    pub version: u32,
    pub tracks: i32,
    pub frames: i32,
    pub boundingBoxes: i32,
}

impl Binary_Anm {
    pub const Magic: u32 = Binary_Msh::Magic;

    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Self::new(r).map(|s| Tag::Info(Arc::new(s))))
    }

    pub fn new(r: &mut (impl Read + Seek + ?Sized)) -> io::Result<Self> {
        let mut h = Hpl::open(r)?;
        let magic = h.u32("Binary_Anm")?;
        if magic != Self::Magic { return Err(formatError(format!("Binary_Anm: unknown magic {magic:08X}"))); }
        let version = h.u32("Binary_Anm")?;
        if version != 7 && version != 8 && version != 10 { return Err(formatError(format!("Binary_Anm: unknown version {version}"))); }
        let (tracks, frames, boxes) = h.animationCounts(version == 10, "Binary_Anm")?;
        h.end("Binary_Anm")?;
        Ok(Self { version, tracks, frames, boundingBoxes: boxes })
    }
}

impl IHaveMetaInfo for Binary_Anm {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, _file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        vec![MetaInfo::new(Some("Animation".into()), Tag::None, vec![
            node(format!("Version: {}", self.version)),
            node(format!("Tracks: {}", self.tracks)),
            node(format!("Frames: {}", self.frames)),
            node(format!("BoundingBoxes: {}", self.boundingBoxes)),
        ], false)]
    }
}

// #endregion

// #region Binary_MapCache

/// Magic 0xF441451F. Version 10 is HPL2. Versions 20 and 24 are HPL3 and add three header counts.
pub struct Binary_MapCache {
    pub version: u32,
    pub meshBodies: i32,
    pub shapeBodies: i32,
    pub meshEntities: i32,
    pub materials: i32,
    pub vertexBuffers: i32,
    pub extra: i32,
}

impl Binary_MapCache {
    pub const Magic: u32 = 0xF441451F;

    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Self::new(r).map(|s| Tag::Info(Arc::new(s))))
    }

    pub fn new(r: &mut (impl Read + Seek + ?Sized)) -> io::Result<Self> {
        let mut h = Hpl::open(r)?;
        let magic = h.u32("Binary_MapCache")?;
        if magic != Self::Magic { return Err(formatError(format!("Binary_MapCache: unknown magic {magic:08X}"))); }
        let version = h.u32("Binary_MapCache")?;
        if version != 10 && version != 11 && version != 20 && version != 24 { return Err(formatError(format!("Binary_MapCache: unknown version {version}"))); }
        let meshBodies = h.count("Binary_MapCache")?;
        let shapeBodies = h.count("Binary_MapCache")?;
        let meshEntities = h.count("Binary_MapCache")?;
        let (materials, vertexBuffers, extra) = if version > 11 {
            (h.count("Binary_MapCache")?, h.count("Binary_MapCache")?, h.count("Binary_MapCache")?)
        } else { (0, 0, 0) };
        Ok(Self { version, meshBodies, shapeBodies, meshEntities, materials, vertexBuffers, extra })
    }
}

impl IHaveMetaInfo for Binary_MapCache {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, _file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        let mut items = vec![
            node(format!("Version: {}", self.version)),
            node(format!("MeshBodies: {}", self.meshBodies)),
            node(format!("ShapeBodies: {}", self.shapeBodies)),
            node(format!("MeshEntities: {}", self.meshEntities)),
        ];
        if self.version > 11 {
            items.push(node(format!("Materials: {}", self.materials)));
            items.push(node(format!("VertexBuffers: {}", self.vertexBuffers)));
            items.push(node(format!("Extra: {}", self.extra)));
        }
        vec![MetaInfo::new(Some("MapCache".into()), Tag::None, items, false)]
    }
}

// #endregion
