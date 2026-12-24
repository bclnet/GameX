// PORT-SOURCE: Families/GameX.Disney/Formats/Lucas+Scumm/Binary.cs
// PORT-STATUS: partial
//
// Binary_Scumm detects the index with the game's `scumm` detector, then lists
// rooms, scripts, sounds, costumes, charsets, and version-8 room scripts.
// FileSize is the resource id C# stores, and Offset is the resource offset.
// readData throws NotImplementedException, as C# does.
// ByteXorStream is local: OpenX's Rust ByteXorStream is parked under `_/`.
// ITransformAsset is not wired.

use std::collections::HashMap;
use std::io::{Error, ErrorKind, Read, Seek, SeekFrom};
use std::sync::{Arc, LazyLock};
use gamex::binary::{ArcBinary, BinaryArchive, Stream, Task};
use gamex::family::{Detector, FamilyGame};
use gamex::meta::{FileSource, Tag};
use openx_poly::log::Log;
use openx_poly::prelude::BinaryReaderExt;
use openx_vfx::vfx::VfsRead;

// #region Binary_Scumm

const CLASSIC_MAGIC: u16 = 0x0A31;
const ENHANCE_MAGIC: u16 = 0x0100;

const FEATURE_NONE: i32 = 0;
const FEATURE_SIXTEEN_COLORS: i32 = 0x01;
const FEATURE_OLD256: i32 = 0x02;
const FEATURE_DEMO: i32 = 0x08;

const PLATFORM_NONE: i32 = 0;
const PLATFORM_APPLE2GS: i32 = 1;
const PLATFORM_C64: i32 = 2;
const PLATFORM_FMTOWNS: i32 = 7;

const OBJ_COUNT_X: u8 = 0b00;
const OBJ_COUNT_S: u8 = 0b01;
const OBJ_COUNT_I: u8 = 0b10;
const OBJ_COUNT_MASK: u8 = 0b11;
const OBJ_LOOP1: u8 = 0b00100;
const OBJ_LOOP2: u8 = 0b01000;
const OBJ_LOOP3: u8 = 0b01100;
const OBJ_LOOP4: u8 = 0b10000;
const OBJ_LOOP5: u8 = 0b10100;
const OBJ_LOOP_MASK: u8 = 0b11100;
const OBJ_CXL1: u8 = OBJ_COUNT_X | OBJ_LOOP1;
const OBJ_CSL1: u8 = OBJ_COUNT_S | OBJ_LOOP1;
const OBJ_CSL2: u8 = OBJ_COUNT_S | OBJ_LOOP2;
const OBJ_CSL3: u8 = OBJ_COUNT_S | OBJ_LOOP3;
const OBJ_CSL4: u8 = OBJ_COUNT_S | OBJ_LOOP4;
const OBJ_CIL5: u8 = OBJ_COUNT_S | OBJ_LOOP5; // C# CountS | Loop5

const RES_COUNT_X: u8 = 0b00;
const RES_COUNT_B: u8 = 0b01;
const RES_COUNT_S: u8 = 0b10;
const RES_COUNT_MASK: u8 = 0b11;
const RES_LOOP1: u8 = 0b00100;
const RES_LOOP2: u8 = 0b01000;
const RES_LOOP3: u8 = 0b01100;
const RES_LOOP4: u8 = 0b10000;
const RES_LOOP_MASK: u8 = 0b11100;
const RES_CXL1: u8 = RES_COUNT_X | RES_LOOP1;
const RES_CXL2: u8 = RES_COUNT_X | RES_LOOP2;
const RES_CBL1: u8 = RES_COUNT_B | RES_LOOP1;
const RES_CBL2: u8 = RES_COUNT_B | RES_LOOP2;
const RES_CSL3: u8 = RES_COUNT_B | RES_LOOP3;
const RES_CSL4: u8 = RES_COUNT_B | RES_LOOP4;

/// C# `ByteXorStream`: XOR every byte that passes through.
struct ByteXorStream<'a> {
    stream: &'a mut dyn VfsRead,
    byte: u8,
}

impl Read for ByteXorStream<'_> {
    fn read(&mut self, buf: &mut [u8]) -> std::io::Result<usize> {
        let n = self.stream.read(buf)?;
        for b in buf[..n].iter_mut() { *b ^= self.byte; }
        Ok(n)
    }
}

impl Seek for ByteXorStream<'_> {
    fn seek(&mut self, pos: SeekFrom) -> std::io::Result<u64> { self.stream.seek(pos) }
}

fn streamLen<R: Seek + ?Sized>(r: &mut R) -> std::io::Result<u64> {
    let pos = r.stream_position()?;
    let len = r.seek(SeekFrom::End(0))?;
    r.seek(SeekFrom::Start(pos))?;
    Ok(len)
}

fn toOffset(offset: u16) -> i64 { if offset == 0xFFFF { 0xFFFFFFFF } else { offset as i64 } }

fn parseFeature(name: &str) -> std::io::Result<i32> {
    Ok(match name.to_ascii_lowercase().as_str() {
        "none" => FEATURE_NONE,
        "sixteencolors" => FEATURE_SIXTEEN_COLORS,
        "old256" => FEATURE_OLD256,
        "fewlocals" => 0x04,
        "demo" => FEATURE_DEMO,
        "is16bitcolor" => 0x10,
        "audiotracks" => 0x20,
        _ => return Err(Error::new(ErrorKind::InvalidData, format!("ArgumentException: {name}"))),
    })
}

fn parsePlatform(name: &str) -> std::io::Result<i32> {
    Ok(match name.to_ascii_lowercase().as_str() {
        "none" => PLATFORM_NONE,
        "apple2gs" => PLATFORM_APPLE2GS,
        "c64" => PLATFORM_C64,
        "amiga" => 3,
        "atarist" => 4,
        "segacd" => 5,
        "macintosh" => 6,
        "fmtowns" => PLATFORM_FMTOWNS,
        _ => return Err(Error::new(ErrorKind::InvalidData, format!("ArgumentException: {name}"))),
    })
}

fn scummDetect(p: &Detector, s: Tag) -> Tag {
    let Tag::Map(mut map) = s else { return s };
    let variantName = map.get("variant").and_then(Tag::asStr).unwrap_or("").to_string();
    let Some(Tag::Map(variants)) = p.data.get("variants") else { return Tag::Map(map) };
    if let Some(v) = variants.get(&variantName) { map.insert("variant".into(), v.clone()); }
    let features = map.get("features").and_then(Tag::asStr).unwrap_or("");
    let mut bits = FEATURE_NONE;
    for f in features.split(' ') {
        if let Ok(z) = parseFeature(f) { bits |= z; }
        else { return Tag::None; }
    }
    map.insert("features".into(), Tag::Int(bits as i64));
    let platform = map.get("platform").and_then(Tag::asStr).unwrap_or("None");
    match parsePlatform(platform) {
        Ok(z) => { map.insert("platform".into(), Tag::Int(z as i64)); }
        Err(_) => return Tag::None,
    }
    Tag::Map(map)
}

#[derive(Clone, Default)]
struct ArrayDefinition {
    index: u32,
    type_: i32,
    dim1: i32,
    dim2: i32,
}

struct ResourceIndex {
    objectIDMap: Option<HashMap<String, i32>>,
    objectOwnerTable: Option<Vec<u8>>,
    objectStateTable: Option<Vec<u8>>,
    classData: Option<Vec<u32>>,
    roomNames: Option<HashMap<u8, String>>,
    roomResources: Option<Vec<(u8, i64)>>,
    scriptResources: Option<Vec<(u8, i64)>>,
    soundResources: Option<Vec<(u8, i64)>>,
    costumeResources: Option<Vec<(u8, i64)>>,
    charsetResources: Option<Vec<(u8, i64)>>,
    roomScriptResources: Option<Vec<(u8, i64)>>,
    arrayDefinitions: Vec<ArrayDefinition>,
    numVerbs: i32,
    numInventory: i32,
    numVariables: i32,
    numBitVariables: i32,
    numLocalObjects: i32,
    numArray: i32,
    numGlobalScripts: i32,
    objectRoomTable: Option<Vec<u8>>,
    audioNames: Vec<String>,
    v0RoomDisks: Option<Vec<u8>>,
    v0RoomTracks: Option<Vec<u8>>,
    v0RoomSectors: Option<Vec<u8>>,
}

impl ResourceIndex {
    fn new(r: &mut dyn VfsRead, game: &FamilyGame, detect: &Tag) -> std::io::Result<Self> {
        let Tag::Map(detect) = detect else { return Err(Error::new(ErrorKind::InvalidData, "No Detect")); };
        let Some(Tag::Map(varient)) = detect.get("variant") else { return Err(Error::new(ErrorKind::InvalidData, "variant")); };
        let features = detect.get("features").and_then(Tag::asInt).unwrap_or(0) as i32;
        let platform = detect.get("platform").and_then(Tag::asInt).unwrap_or(0) as i32;
        let version = varient.get("version").and_then(Tag::asInt).unwrap_or(0) as i32;
        let oldBundle = version <= 3 && (features & FEATURE_SIXTEEN_COLORS) != 0;
        let mut s = Self {
            objectIDMap: None, objectOwnerTable: None, objectStateTable: None, classData: None,
            roomNames: None, roomResources: None, scriptResources: None, soundResources: None,
            costumeResources: None, charsetResources: None, roomScriptResources: None,
            arrayDefinitions: Vec::new(),
            numVerbs: 100, numInventory: 80, numVariables: 800, numBitVariables: 4096,
            numLocalObjects: 200, numArray: 50, numGlobalScripts: 200,
            objectRoomTable: None, audioNames: Vec::new(),
            v0RoomDisks: None, v0RoomTracks: None, v0RoomSectors: None,
        };
        match version {
            0 => s.load0(game, r, features, platform)?,
            1 => if platform == PLATFORM_C64 { s.load0(game, r, features, platform)?; } else { s.load2(game, r)?; },
            2 => s.load2(game, r)?,
            3 => if oldBundle { s.load3_16(game, r)?; } else { s.load3(game, r, platform, if (features & FEATURE_OLD256) != 0 { 0 } else { 0xff })?; },
            4 => s.load4(game, r, platform)?,
            5 => s.load5(game, r, features)?,
            6 => s.load6(game, r, features)?,
            7 => s.load7(game, r, features)?,
            8 => s.load8(game, r, features)?,
            _ => return Err(Error::new(ErrorKind::Unsupported, "Version {0} is not supported.")),
        }
        Ok(s)
    }

    fn readObjects<R: Read + Seek + ?Sized>(&mut self, r: &mut R, flags: u8, mut count: i32) -> std::io::Result<()> {
        count = match flags & OBJ_COUNT_MASK {
            OBJ_COUNT_X => count,
            OBJ_COUNT_S => r.readUInt16()? as i32,
            OBJ_COUNT_I => r.readInt32()?,
            _ => return Err(Error::new(ErrorKind::Unsupported, "NotSupportedException")),
        };
        match flags & OBJ_LOOP_MASK {
            OBJ_LOOP1 => {
                self.objectOwnerTable = Some(vec![0; count as usize]);
                self.objectStateTable = Some(vec![0; count as usize]);
                self.classData = Some(vec![0; count as usize]);
                for i in 0..count as usize {
                    let tmp = r.readByte()?;
                    self.objectStateTable.as_mut().unwrap()[i] = tmp >> 4;
                    self.objectOwnerTable.as_mut().unwrap()[i] = tmp & 0x0F;
                }
            }
            OBJ_LOOP2 => {
                self.objectOwnerTable = Some(vec![0; count as usize]);
                self.objectStateTable = Some(vec![0; count as usize]);
                self.classData = Some(vec![0; count as usize]);
                for i in 0..count as usize {
                    self.classData.as_mut().unwrap()[i] = r.readByte()? as u32 | ((r.readByte()? as u32) << 8) | ((r.readByte()? as u32) << 16);
                    let tmp = r.readByte()?;
                    self.objectStateTable.as_mut().unwrap()[i] = tmp >> 4;
                    self.objectOwnerTable.as_mut().unwrap()[i] = tmp & 0x0F;
                }
            }
            OBJ_LOOP3 => {
                self.objectOwnerTable = Some(vec![0; count as usize]);
                self.objectStateTable = Some(vec![0; count as usize]);
                for i in 0..count as usize {
                    let tmp = r.readByte()?;
                    self.objectStateTable.as_mut().unwrap()[i] = tmp >> 4;
                    self.objectOwnerTable.as_mut().unwrap()[i] = tmp & 0x0F;
                }
                self.classData = Some(r.readPArray::<u32>("I", count as usize)?);
            }
            OBJ_LOOP4 => {
                self.objectStateTable = Some(r.readBytes(count as usize)?);
                self.objectRoomTable = Some(r.readBytes(count as usize)?);
                self.objectOwnerTable = Some(vec![0xFF; count as usize]);
                self.classData = Some(r.readPArray::<u32>("I", count as usize)?);
            }
            OBJ_LOOP5 => {
                self.objectIDMap = Some(HashMap::new());
                self.objectStateTable = Some(vec![0; count as usize]);
                self.objectRoomTable = Some(vec![0; count as usize]);
                self.objectOwnerTable = Some(vec![0; count as usize]);
                self.classData = Some(vec![0; count as usize]);
                for i in 0..count as usize {
                    let name = r.readFWString(40)?.unwrap_or_default();
                    self.objectIDMap.as_mut().unwrap().insert(name, i as i32);
                    self.objectStateTable.as_mut().unwrap()[i] = r.readByte()?;
                    self.objectRoomTable.as_mut().unwrap()[i] = r.readByte()?;
                    self.classData.as_mut().unwrap()[i] = r.readUInt32()?;
                    self.objectOwnerTable.as_mut().unwrap()[i] = 0xFF;
                }
            }
            _ => {}
        }
        Ok(())
    }

    fn readResources<R: Read + Seek + ?Sized>(r: &mut R, flags: u8, mut count: i32) -> std::io::Result<Vec<(u8, i64)>> {
        count = match flags & RES_COUNT_MASK {
            RES_COUNT_X => count,
            RES_COUNT_B => r.readByte()? as i32,
            RES_COUNT_S => r.readUInt16()? as i32,
            _ => return Err(Error::new(ErrorKind::Unsupported, "NotSupportedException")),
        };
        let mut res = vec![(0u8, 0i64); count as usize];
        let rooms = r.readBytes(count as usize)?;
        match flags & RES_LOOP_MASK {
            RES_LOOP1 => for i in 0..count as usize { res[i] = (i as u8, toOffset(r.readUInt16()?)); },
            RES_LOOP2 => for i in 0..count as usize { res[i] = (rooms[i], toOffset(r.readUInt16()?)); },
            RES_LOOP3 => for i in 0..count as usize { res[i] = (r.readByte()?, r.readUInt32()? as i64); },
            RES_LOOP4 => for i in 0..count as usize { res[i] = (rooms[i], r.readUInt32()? as i64); },
            _ => {}
        }
        Ok(res)
    }

    fn readNames<R: Read + Seek + ?Sized>(r: &mut R) -> std::io::Result<Vec<String>> {
        let n = r.readUInt16()? as usize;
        let mut values = vec![String::new(); n];
        for i in 0..n { values[i] = r.readFWString(9)?.unwrap_or_default(); }
        Ok(values)
    }

    fn readRoomNames<R: Read + Seek + ?Sized>(r: &mut R) -> std::io::Result<HashMap<u8, String>> {
        let mut values = HashMap::new();
        loop {
            let room = r.readByte()?;
            if room == 0 { break; }
            let name = r.readBytes(9)?;
            let mut b = String::new();
            for i in 0..9 {
                let c = name[i] ^ 0xFF;
                if c == 0 { continue; }
                b.push(c as char);
            }
            values.insert(room, b);
        }
        Ok(values)
    }

    fn readMaxSizes<R: Read + Seek + ?Sized>(&mut self, r: &mut R, game: &FamilyGame, features: i32, ver: i32) -> std::io::Result<()> {
        match ver {
            5 => {
                self.numVariables = r.readUInt16()? as i32;
                r.readUInt16()?;
                self.numBitVariables = r.readUInt16()? as i32;
                self.numLocalObjects = r.readUInt16()? as i32;
                r.readUInt16()?;
                let _numCharsets = r.readUInt16()?;
                r.readUInt16()?;
                r.readUInt16()?;
                self.numInventory = r.readUInt16()? as i32;
            }
            6 => {
                self.numVariables = r.readUInt16()? as i32;
                r.readUInt16()?;
                self.numBitVariables = r.readUInt16()? as i32;
                self.numLocalObjects = r.readUInt16()? as i32;
                self.numArray = r.readUInt16()? as i32;
                r.readUInt16()?;
                self.numVerbs = r.readUInt16()? as i32;
                let _numFlObject = r.readUInt16()?;
                self.numInventory = r.readUInt16()? as i32;
                let _numRooms = r.readUInt16()?;
                let _numScripts = r.readUInt16()?;
                let _numSounds = r.readUInt16()?;
                let _numCharsets = r.readUInt16()?;
                let _numCostumes = r.readUInt16()?;
                let _numGlobalObjects = r.readUInt16()?;
            }
            7 => {
                r.skip(50)?;
                r.skip(50)?;
                self.numVariables = r.readUInt16()? as i32;
                self.numBitVariables = r.readUInt16()? as i32;
                r.readUInt16()?;
                let _numGlobalObjects = r.readUInt16()?;
                self.numLocalObjects = r.readUInt16()? as i32;
                let _numNewNames = r.readUInt16()?;
                self.numVerbs = r.readUInt16()? as i32;
                let _numFlObject = r.readUInt16()?;
                self.numInventory = r.readUInt16()? as i32;
                self.numArray = r.readUInt16()? as i32;
                let _numRooms = r.readUInt16()?;
                let _numScripts = r.readUInt16()?;
                let _numSounds = r.readUInt16()?;
                let _numCharsets = r.readUInt16()?;
                let _numCostumes = r.readUInt16()?;
                self.numGlobalScripts = if game.id == "FT" && (features & FEATURE_DEMO) != 0 { 300 } else { 2000 };
            }
            8 => {
                r.skip(50)?;
                r.skip(50)?;
                self.numVariables = r.readInt32()?;
                self.numBitVariables = r.readInt32()?;
                r.readInt32()?;
                let _numScripts = r.readInt32()?;
                let _numSounds = r.readInt32()?;
                let _numCharsets = r.readInt32()?;
                let _numCostumes = r.readInt32()?;
                let _numRooms = r.readInt32()?;
                r.readInt32()?;
                let _numGlobalObjects = r.readInt32()?;
                r.readInt32()?;
                self.numLocalObjects = r.readInt32()?;
                let _numNewNames = r.readInt32()?;
                let _numFlObject = r.readInt32()?;
                self.numInventory = r.readInt32()?;
                self.numArray = r.readInt32()?;
                self.numVerbs = r.readInt32()?;
                self.numGlobalScripts = 2000;
            }
            _ => {}
        }
        Ok(())
    }

    fn readIndexFile<R: Read + Seek + ?Sized>(r: &mut R) -> std::io::Result<Vec<ArrayDefinition>> {
        let mut values = Vec::new();
        loop {
            let num = r.readUInt16()? as u32;
            if num == 0 { break; }
            let a = r.readUInt16()? as i32;
            let b = r.readUInt16()? as i32;
            let c = r.readUInt16()? as i32;
            values.push(ArrayDefinition { index: num, type_: c, dim2: a, dim1: b });
        }
        Ok(values)
    }

    fn load0(&mut self, game: &FamilyGame, r: &mut dyn VfsRead, features: i32, platform: i32) -> std::io::Result<()> {
        self.v0RoomDisks = Some(vec![0; 59]);
        self.v0RoomTracks = Some(vec![0; 59]);
        self.v0RoomSectors = Some(vec![0; 59]);
        let (numGlobalObjects, numRooms, numCostumes, numScripts, numSounds);
        if game.id == "MM" {
            numGlobalObjects = 256; numRooms = 55; numCostumes = 25;
            if (features & FEATURE_DEMO) != 0 { numScripts = 55; numSounds = 40; }
            else { numScripts = 160; numSounds = 70; }
        }
        else { numGlobalObjects = 775; numRooms = 59; numCostumes = 38; numScripts = 155; numSounds = 127; }
        if platform == PLATFORM_APPLE2GS { r.seek(SeekFrom::Start(142080))?; }
        let magic = r.readUInt16()?;
        if magic != CLASSIC_MAGIC { return Err(Error::new(ErrorKind::InvalidData, "BAD MAGIC")); }
        self.readObjects(r, OBJ_CXL1, numGlobalObjects)?;
        for i in 0..numRooms { self.v0RoomDisks.as_mut().unwrap()[i as usize] = r.readByte()?.wrapping_sub(b'0'); }
        for i in 0..numRooms {
            self.v0RoomSectors.as_mut().unwrap()[i as usize] = r.readByte()?;
            self.v0RoomTracks.as_mut().unwrap()[i as usize] = r.readByte()?;
        }
        self.costumeResources = Some(Self::readResources(r, RES_CXL2, numCostumes)?);
        self.scriptResources = Some(Self::readResources(r, RES_CXL2, numScripts)?);
        self.soundResources = Some(Self::readResources(r, RES_CXL2, numSounds)?);
        Ok(())
    }

    fn load2(&mut self, game: &FamilyGame, r_: &mut dyn VfsRead) -> std::io::Result<()> {
        let mut r = ByteXorStream { stream: r_, byte: 0xff };
        let magic = r.readUInt16()?;
        match magic {
            CLASSIC_MAGIC => {
                let (numGlobalObjects, numRooms, numCostumes, numScripts, numSounds);
                if game.id == "MM" { numGlobalObjects = 800; numRooms = 55; numCostumes = 35; numScripts = 200; numSounds = 100; }
                else if game.id == "ZMatAM" { numGlobalObjects = 775; numRooms = 61; numCostumes = 37; numScripts = 155; numSounds = 120; }
                else { return Err(Error::new(ErrorKind::Unsupported, format!("Version2 for {} is not supported.", game.id))); }
                self.readObjects(&mut r, OBJ_CXL1, numGlobalObjects)?;
                self.roomResources = Some(Self::readResources(&mut r, RES_CXL1, numRooms)?);
                self.costumeResources = Some(Self::readResources(&mut r, RES_CXL2, numCostumes)?);
                self.scriptResources = Some(Self::readResources(&mut r, RES_CXL2, numScripts)?);
                self.soundResources = Some(Self::readResources(&mut r, RES_CXL2, numSounds)?);
                Ok(())
            }
            ENHANCE_MAGIC => {
                self.readObjects(&mut r, OBJ_CSL1, 0)?;
                self.roomResources = Some(Self::readResources(&mut r, RES_CBL1, 0)?);
                self.costumeResources = Some(Self::readResources(&mut r, RES_CBL2, 0)?);
                self.scriptResources = Some(Self::readResources(&mut r, RES_CBL2, 0)?);
                self.soundResources = Some(Self::readResources(&mut r, RES_CBL2, 0)?);
                Ok(())
            }
            _ => Err(Error::new(ErrorKind::InvalidData, "BAD MAGIC")),
        }
    }

    fn load3_16(&mut self, _game: &FamilyGame, r_: &mut dyn VfsRead) -> std::io::Result<()> {
        let mut r = ByteXorStream { stream: r_, byte: 0xff };
        let magic = r.readUInt16()?;
        if magic != ENHANCE_MAGIC { return Err(Error::new(ErrorKind::InvalidData, "BAD MAGIC")); }
        self.readObjects(&mut r, OBJ_CSL2, 0)?;
        self.roomResources = Some(Self::readResources(&mut r, RES_CBL1, 0)?);
        self.costumeResources = Some(Self::readResources(&mut r, RES_CBL2, 0)?);
        self.scriptResources = Some(Self::readResources(&mut r, RES_CBL2, 0)?);
        self.soundResources = Some(Self::readResources(&mut r, RES_CBL2, 0)?);
        Ok(())
    }

    fn load3(&mut self, game: &FamilyGame, r_: &mut dyn VfsRead, platform: i32, xorByte: u8) -> std::io::Result<()> {
        let indy3FmTowns = game.id == "IJatLC" && platform == PLATFORM_FMTOWNS;
        if xorByte != 0 {
            let mut r = ByteXorStream { stream: r_, byte: xorByte };
            self.load3Blocks(game, &mut r, indy3FmTowns)
        }
        else { self.load3Blocks(game, r_, indy3FmTowns) }
    }

    fn load3Blocks<R: Read + Seek + ?Sized>(&mut self, _game: &FamilyGame, r: &mut R, indy3FmTowns: bool) -> std::io::Result<()> {
        let len = streamLen(r)?;
        while r.stream_position()? < len {
            r.readUInt32()?;
            let block = r.readInt16()?;
            match block {
                0x4E52 => self.roomNames = Some(Self::readRoomNames(r)?),
                0x5230 => self.roomResources = Some(Self::readResources(r, RES_CSL3, 0)?),
                0x5330 => self.scriptResources = Some(Self::readResources(r, RES_CSL3, 0)?),
                0x4E30 => self.soundResources = Some(Self::readResources(r, RES_CSL3, 0)?),
                0x4330 => self.costumeResources = Some(Self::readResources(r, RES_CSL3, 0)?),
                0x4F30 => { self.readObjects(r, OBJ_CSL2, 0)?; if indy3FmTowns { r.skip(32)?; } }
                _ => Log::info(&format!("Unknown block {block:02X}")),
            }
        }
        Ok(())
    }

    fn load4(&mut self, game: &FamilyGame, r_: &mut dyn VfsRead, platform: i32) -> std::io::Result<()> {
        self.load3(game, r_, platform, 0)
    }

    fn load5(&mut self, game: &FamilyGame, r_: &mut dyn VfsRead, features: i32) -> std::io::Result<()> {
        let mut r = ByteXorStream { stream: r_, byte: 0x69 };
        let len = streamLen(&mut r)?;
        while r.stream_position()? < len {
            let block = r.readUInt32()?;
            r.readUInt32E()?;
            match block {
                0x4D414E52 => self.roomNames = Some(Self::readRoomNames(&mut r)?),
                0x5358414D => self.readMaxSizes(&mut r, game, features, 5)?,
                0x4F4F5244 => self.roomResources = Some(Self::readResources(&mut r, RES_CSL4, 0)?),
                0x52435344 => self.scriptResources = Some(Self::readResources(&mut r, RES_CSL4, 0)?),
                0x554F5344 => self.soundResources = Some(Self::readResources(&mut r, RES_CSL4, 0)?),
                0x534F4344 => self.costumeResources = Some(Self::readResources(&mut r, RES_CSL4, 0)?),
                0x52484344 => self.charsetResources = Some(Self::readResources(&mut r, RES_CSL4, 0)?),
                0x4A424F44 => self.readObjects(&mut r, OBJ_CSL3, 0)?,
                _ => Log::info(&format!("Unknown block {block:02X}")),
            }
        }
        Ok(())
    }

    fn load6(&mut self, game: &FamilyGame, r_: &mut dyn VfsRead, features: i32) -> std::io::Result<()> {
        let mut r = ByteXorStream { stream: r_, byte: 0x69 };
        let len = streamLen(&mut r)?;
        while r.stream_position()? < len {
            let block = r.readUInt32()?;
            r.readUInt32E()?;
            match block {
                0x52484344 | 0x46524944 => self.charsetResources = Some(Self::readResources(&mut r, RES_CSL4, 0)?),
                0x4A424F44 => self.readObjects(&mut r, OBJ_CSL3, 0)?,
                0x4D414E52 => self.roomNames = Some(Self::readRoomNames(&mut r)?),
                0x4F4F5244 | 0x52524944 => self.roomResources = Some(Self::readResources(&mut r, RES_CSL4, 0)?),
                0x52435344 | 0x53524944 => self.scriptResources = Some(Self::readResources(&mut r, RES_CSL4, 0)?),
                0x534F4344 | 0x43524944 => self.costumeResources = Some(Self::readResources(&mut r, RES_CSL4, 0)?),
                0x5358414D => self.readMaxSizes(&mut r, game, features, 6)?,
                0x554F5344 | 0x4E524944 => self.soundResources = Some(Self::readResources(&mut r, RES_CSL4, 0)?),
                0x59524141 => self.arrayDefinitions = Self::readIndexFile(&mut r)?,
                _ => Log::info(&format!("Unknown block {block:02X}")),
            }
        }
        Ok(())
    }

    fn load7(&mut self, game: &FamilyGame, r: &mut dyn VfsRead, features: i32) -> std::io::Result<()> {
        let len = streamLen(r)?;
        while r.stream_position()? < len {
            let block = r.readUInt32()?;
            r.readUInt32E()?;
            match block {
                0x52484344 | 0x46524944 => self.charsetResources = Some(Self::readResources(r, RES_CSL4, 0)?),
                0x4A424F44 => self.readObjects(r, OBJ_CSL4, 0)?,
                0x4D414E52 => self.roomNames = Some(Self::readRoomNames(r)?),
                0x4F4F5244 | 0x52524944 => self.roomResources = Some(Self::readResources(r, RES_CSL4, 0)?),
                0x52435344 | 0x53524944 => self.scriptResources = Some(Self::readResources(r, RES_CSL4, 0)?),
                0x534F4344 | 0x43524944 => self.costumeResources = Some(Self::readResources(r, RES_CSL4, 0)?),
                0x5358414D => self.readMaxSizes(r, game, features, 7)?,
                0x554F5344 | 0x4E524944 => self.soundResources = Some(Self::readResources(r, RES_CSL4, 0)?),
                0x59524141 => self.arrayDefinitions = Self::readIndexFile(r)?,
                0x4D414E41 => self.audioNames = Self::readNames(r)?,
                _ => Log::info(&format!("Unknown block {block:02X}")),
            }
        }
        Ok(())
    }

    fn load8(&mut self, game: &FamilyGame, r: &mut dyn VfsRead, features: i32) -> std::io::Result<()> {
        let len = streamLen(r)?;
        while r.stream_position()? < len {
            let block = r.readUInt32()?;
            r.readUInt32E()?;
            match block {
                0x52484344 | 0x46524944 => self.charsetResources = Some(Self::readResources(r, RES_CSL4, 0)?),
                0x4A424F44 => self.readObjects(r, OBJ_CIL5, 0)?,
                0x4D414E52 => self.roomNames = Some(Self::readRoomNames(r)?),
                0x4F4F5244 | 0x52524944 => self.roomResources = Some(Self::readResources(r, RES_CSL4, 0)?),
                0x52435344 | 0x53524944 => self.scriptResources = Some(Self::readResources(r, RES_CSL4, 0)?),
                0x43535244 => self.roomScriptResources = Some(Self::readResources(r, RES_CSL4, 0)?),
                0x534F4344 | 0x43524944 => self.costumeResources = Some(Self::readResources(r, RES_CSL4, 0)?),
                0x5358414D => self.readMaxSizes(r, game, features, 8)?,
                0x554F5344 | 0x4E524944 => self.soundResources = Some(Self::readResources(r, RES_CSL4, 0)?),
                0x59524141 => self.arrayDefinitions = Self::readIndexFile(r)?,
                0x4D414E41 => self.audioNames = Self::readNames(r)?,
                _ => Log::info(&format!("Unknown block {block:02X}")),
            }
        }
        Ok(())
    }
}

pub struct Binary_Scumm;

impl Binary_Scumm {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_Scumm));
        CURRENT.clone()
    }
}

fn addResources(files: &mut Vec<Arc<FileSource>>, resources: &[(u8, i64)], path: impl Fn(usize) -> String) {
    files.extend(resources.iter().enumerate().map(|(i, s)| Arc::new(FileSource {
        path: path(i),
        fileSize: s.0 as i64,
        offset: s.1,
        ..Default::default()
    })));
}

impl ArcBinary for Binary_Scumm {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            let game = source.base.game.clone();
            let detect = game.detect("scumm", &source.base.binPath, r, Some(scummDetect))?;
            if detect.isNone() { return Err(Error::new(ErrorKind::InvalidData, "No Detect")); }
            let index = ResourceIndex::new(r, &game, &detect)?;
            let mut files = Vec::new();
            if let Some(z) = &index.roomResources { addResources(&mut files, z, |i| format!("rooms/room{i:02}.dat")); }
            if let Some(z) = &index.scriptResources { addResources(&mut files, z, |i| format!("scripts/script{i:03}.dat")); }
            if let Some(z) = &index.soundResources { addResources(&mut files, z, |i| format!("sounds/sound{i:03}.dat")); }
            if let Some(z) = &index.costumeResources { addResources(&mut files, z, |i| format!("costumes/costume{i:02}.dat")); }
            if let Some(z) = &index.charsetResources { addResources(&mut files, z, |i| format!("charsets/charset{i:03}.dat")); }
            if let Some(z) = &index.roomScriptResources { addResources(&mut files, z, |i| format!("scripts/roomScript{i:02}.dat")); }
            source.setFiles(Some(files));
            Ok(())
        })
    }

    fn readData<'a>(&'a self, _source: &'a BinaryArchive, _r: Option<&'a mut dyn VfsRead>, _file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async move { Err(Error::new(ErrorKind::Unsupported, "NotImplementedException")) })
    }
}

// #endregion
