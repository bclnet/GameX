// PORT-SOURCE: Families/GameX.Epic/Formats/Core/UPackage4.cs
// PORT-SHA: b96acb163977d08d
// PORT-STATUS: todo (14 live LOC in C#)
//
// Summary, name table, and one UE4 export record. Package bools are 4 bytes.
// readExportHeader4 reads a tagged property header when that span is inside the reader.
// PORT-STATUS stays todo: the rest of UPackage is not ported.

use std::io::{Error, ErrorKind, Result};
use openx_poly::io::reader::BinaryReaderExt;

const ARRAY_PROPERTY_INNER_TAGS: i32 = 282;
const REMOVE_ARCHETYPE_INDEX_FROM_LINKER_TABLES: i32 = 163;
const REMOVE_NET_INDEX: i32 = 196;
const LOAD_FOR_EDITOR_GAME: i32 = 365;
const SERIALIZE_TEXT_IN_PACKAGES: i32 = 459;
const STRUCT_GUID_IN_PROPERTY_TAG: i32 = 441;
const COOKED_ASSETS_IN_EDITOR_SUPPORT: i32 = 485;
const PROPERTY_GUID_IN_PROPERTY_TAG: i32 = 503;
const NAME_HASHES_SERIALIZED: i32 = 504;
const PRELOAD_DEPENDENCIES_IN_COOKED_EXPORTS: i32 = 507;
const TEMPLATE_INDEX_IN_COOKED_EXPORTS: i32 = 508;
const PROPERTY_TAG_SET_MAP_SUPPORT: i32 = 509;
const X64BIT_EXPORTMAP_SERIALSIZES: i32 = 511;
const X26: i32 = 522;

pub struct Summary4 {
    pub nameCount: u32,
    pub nameOffset: u32,
    pub exportCount: u32,
    pub exportOffset: u32,
    pub importCount: u32,
    pub packageFlags: i32,
    pub arVer: i32,
}

pub fn serialize4<R: BinaryReaderExt + ?Sized>(r: &mut R) -> Result<Summary4> {
    r.readInt32()?;
    let fileVersionUE4 = r.readInt32()?;
    let licensee = r.readInt32()?;
    let customCount = r.readInt32()?;
    for _ in 0..customCount { r.skip(20)?; }
    let _headersSize = r.readInt32()?;
    let _folder = readFString(r)?;
    let packageFlags = r.readInt32()?;
    let nameCount = r.readUInt32()?;
    let nameOffset = r.readUInt32()?;
    let isUnversioned = fileVersionUE4 == 0;
    let ver = if isUnversioned { X26 } else { fileVersionUE4 };
    let _fileVersion = ver as u16;
    let _licenseeVersion = licensee as u16;
    if ver >= SERIALIZE_TEXT_IN_PACKAGES { r.readInt32()?; r.readInt32()?; }
    let exportCount = r.readUInt32()?;
    let exportOffset = r.readUInt32()?;
    let importCount = r.readUInt32()?;
    let _importOffset = r.readUInt32()?;
    Ok(Summary4 { nameCount, nameOffset, exportCount, exportOffset, importCount, packageFlags, arVer: ver })
}

/// One `FObjectExport` at the working file version. Returns class index, object name, serial size, and serial offset.
pub fn serializeExport4<R: BinaryReaderExt + ?Sized>(r: &mut R, arVer: i32, names: &[String]) -> Result<(i32, String, i64, i64)> {
    let classIndex = r.readInt32()?;
    let _superIndex = r.readInt32()?;
    if arVer >= TEMPLATE_INDEX_IN_COOKED_EXPORTS { r.readInt32()?; }
    let _outer = r.readInt32()?;
    let nameIndex = r.readInt32()?;
    let extraIndex = r.readInt32()?;
    let objectName = objectName(names, nameIndex, extraIndex)?;
    if arVer < REMOVE_ARCHETYPE_INDEX_FROM_LINKER_TABLES { r.readInt32()?; }
    r.readUInt32()?; // ObjectFlags
    let (serialSize, serialOffset) = if arVer < X64BIT_EXPORTMAP_SERIALSIZES {
        (r.readInt32()? as i64, r.readInt32()? as i64)
    } else {
        (r.readInt64()?, r.readInt64()?)
    };
    let _forced = r.readInt32()?; // bForcedExport
    r.readInt32()?; // bNotForClient
    r.readInt32()?; // bNotForServer
    if arVer < REMOVE_NET_INDEX {
        let n = r.readInt32()?;
        if n < 0 { return Err(Error::new(ErrorKind::InvalidData, "Non-negative number required.")); }
        for _ in 0..n { r.readInt32()?; }
    }
    r.skip(16)?; // PackageGuid
    r.readInt32()?; // PackageFlags
    if arVer >= LOAD_FOR_EDITOR_GAME { r.readInt32()?; } // bNotAlwaysLoadedForEditorGame
    if arVer >= COOKED_ASSETS_IN_EDITOR_SUPPORT { r.readInt32()?; } // bIsAsset
    if arVer >= PRELOAD_DEPENDENCIES_IN_COOKED_EXPORTS {
        r.readInt32()?;
        r.readInt32()?;
        r.readInt32()?;
        r.readInt32()?;
        r.readInt32()?;
    }
    Ok((classIndex, objectName, serialSize, serialOffset))
}

fn objectName(names: &[String], index: i32, extra: i32) -> Result<String> {
    if index < 0 || index as usize >= names.len() {
        return Err(Error::new(ErrorKind::InvalidData, format!("wrong name index {index}")));
    }
    let name = &names[index as usize];
    if extra == 0 { Ok(name.clone()) } else { Ok(format!("{name}_{}", extra - 1)) }
}

pub fn loadNames4<R: BinaryReaderExt + ?Sized>(r: &mut R, summary: &Summary4) -> Result<Vec<String>> {
    r.seekTo(summary.nameOffset as i64)?;
    let mut names = Vec::with_capacity(summary.nameCount as usize);
    for i in 0..summary.nameCount {
        let nameStr = readFString(r)?;
        names.push(verifyName(&nameStr, i as usize));
        if summary.arVer >= NAME_HASHES_SERIALIZED { r.skip(4)?; }
    }
    Ok(names)
}

fn readFString<R: BinaryReaderExt + ?Sized>(r: &mut R) -> Result<String> {
    let len = r.readInt32()?;
    if len == 0 { return Ok(String::new()); }
    if len > 0 {
        let b = r.readBytes(len as usize)?;
        if b.len() != len as usize { return Err(Error::new(ErrorKind::UnexpectedEof, "Short string")); }
        let n = if b.last() == Some(&0) { b.len() - 1 } else { b.len() };
        return Ok(b[..n].iter().map(|&c| if c < 128 { c as char } else { '?' }).collect());
    }
    let n = (-len) as usize;
    let mut chars = String::with_capacity(n);
    for _ in 0..n {
        let c = r.readUInt16()?;
        chars.push(if c & 0xFF00 != 0 { '$' } else { char::from(c as u8) });
    }
    if chars.ends_with('\0') { chars.pop(); }
    Ok(chars)
}

fn verifyName(nameStr: &str, nameIndex: usize) -> String {
    let mut goodName = true;
    let mut numBadChars = 0usize;
    for c in nameStr.chars() {
        let o = c as u32;
        if o == 0 { break; }
        else if o < 32 || o > 0x7F { goodName = false; break; }
        else if c == '$' { numBadChars += 1; }
    }
    if goodName && numBadChars != 0 {
        let nameLen = nameStr.chars().count();
        if nameLen >= 64 || (numBadChars >= nameLen / 2 && nameLen > 16) { goodName = false; }
    }
    if goodName { nameStr.to_string() } else { format!("__name_{nameIndex}__") }
}

/// Tagged properties through None. A cursor already at the serial end closes with no flag.
/// One, two, or three bytes left fail. Otherwise an int32 object-guid flag (1 is 16 bytes).
/// Each tag size is the payload count. Payloads are not decoded. Names come from the name table.
/// True when that header ends at `end`.
pub fn readExportHeader4<R: BinaryReaderExt + ?Sized>(r: &mut R, arVer: i32, names: &[String], end: u64) -> Result<bool> {
    loop {
        let Some(name) = readHeaderName(r, names, end)? else { return Ok(false); };
        if name == "None" { break; }
        let Some(typeName) = readHeaderName(r, names, end)? else { return Ok(false); };
        if r.tell()? + 8 > end { return Ok(false); }
        let size = r.readInt32()?;
        let _arrayIndex = r.readInt32()?;
        if size < 0 { return Ok(false); }
        if typeName == "StructProperty" {
            if readHeaderName(r, names, end)?.is_none() { return Ok(false); }
            if arVer >= STRUCT_GUID_IN_PROPERTY_TAG {
                if r.tell()? + 16 > end { return Ok(false); }
                r.skip(16)?;
            }
        } else if typeName == "BoolProperty" {
            if r.tell()? + 1 > end { return Ok(false); }
            r.readByte()?;
        } else if typeName == "ByteProperty" || typeName == "EnumProperty" {
            if readHeaderName(r, names, end)?.is_none() { return Ok(false); }
        } else if typeName == "ArrayProperty" && arVer >= ARRAY_PROPERTY_INNER_TAGS {
            if readHeaderName(r, names, end)?.is_none() { return Ok(false); }
        } else if arVer >= PROPERTY_TAG_SET_MAP_SUPPORT && typeName == "SetProperty" {
            if readHeaderName(r, names, end)?.is_none() { return Ok(false); }
        } else if arVer >= PROPERTY_TAG_SET_MAP_SUPPORT && typeName == "MapProperty" {
            if readHeaderName(r, names, end)?.is_none() || readHeaderName(r, names, end)?.is_none() { return Ok(false); }
        }
        if arVer >= PROPERTY_GUID_IN_PROPERTY_TAG {
            if r.tell()? + 1 > end { return Ok(false); }
            if r.readByte()? != 0 {
                if r.tell()? + 16 > end { return Ok(false); }
                r.skip(16)?;
            }
        }
        let pos = r.tell()?;
        if size as u64 > end - pos { return Ok(false); }
        r.skip(size as i64)?;
    }
    let pos = r.tell()?;
    if pos == end { return Ok(true); }
    if pos + 4 > end { return Ok(false); }
    let flag = r.readInt32()?;
    if flag < 0 || flag > 1 { return Ok(false); }
    if flag == 1 {
        if r.tell()? + 16 > end { return Ok(false); }
        r.skip(16)?;
    }
    Ok(r.tell()? == end)
}

fn readHeaderName<R: BinaryReaderExt + ?Sized>(r: &mut R, names: &[String], end: u64) -> Result<Option<String>> {
    if r.tell()? + 8 > end { return Ok(None); }
    let index = r.readInt32()?;
    let extra = r.readInt32()?;
    if index < 0 || extra < 0 || index as usize >= names.len() { return Ok(None); }
    Ok(Some(objectName(names, index, extra)?))
}
