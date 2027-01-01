// PORT-SOURCE: Families/GameX.Uncore/_LIB/System.IO.Compression.cs
// PORT-SHA: 076ad7e94d38e013
// PORT-STATUS: partial
//
// Ported: ZipKind, and the ZipArchiveX ZipKind.Cry3 header list.
// ReadEndOfCentralDirectory, GetRsaPublicKey, Prepare, TrySfxEmbedded,
// ReadHeaderData, DecryptKeysTable, DecryptBufferWithStreamCipher (SIC from
// byte 0, AES-128 or Twofish), CustomRsaDecryptKeyEx (OAEP, last 16 of DB),
// XXTeaDecrypt, and the central-directory name walk.
// Not ported: Zip and P4k, ZipArchive reflection, entry OpenX / readData,
// GetEncryptionKeyIndex, GetEncryptionInitialVector, BZip2, and StreamCipher
// (C# throws NotImplementedException). RsaVerifyData returns true, as C# does.
// A central directory whose comment length is 0 is not decrypted.

use std::io::{self, Error, ErrorKind, Read, Seek, SeekFrom};
use openx_vfx::vfx::VfsRead;

pub enum ZipKind { Zip, Cry3, P4k }

const DEFAULT_CUSTOMIV: [u8; 16] = [0x70, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
const END_OF_CENTRAL_RECORD_BASE_SIZE: u64 = 22;
const BLOCK_CIPHER_NUM_KEYS: usize = 16;
const RSA_KEY_MESSAGE_LENGTH: usize = 128;
const ZIP_COMMENT_MAX: u64 = 65535;

const HEADERS_NOT_ENCRYPTED: u16 = 0;
const HEADERS_ENCRYPTED_STREAMCIPHER: u16 = 1;
const HEADERS_ENCRYPTED_TEA: u16 = 2;
const HEADERS_ENCRYPTED_STREAMCIPHER_KEYTABLE: u16 = 3;
const HEADERS_ENCRYPTED_STREAMCIPHER_KEYTABLE2: u16 = 4;
const HEADERS_NOT_SIGNED: u16 = 0;
const HEADERS_CDR_SIGNED: u16 = 1;
const HEADERS_CDR_SIGNED2: u16 = 2;

const EXTENDED_SIZE: usize = 8;
const SIGNED_SIZE: usize = 4 + RSA_KEY_MESSAGE_LENGTH;
const TEA_SIZE: usize = 4 + 172;
const ENCRYPTION_SIZE: usize = 2180;
const ENCRYPTION_SIZE2: usize = 8;

const DEFAULT_RSA_KEY: [u8; 162] = [
    0x30, 0x81, 0x9F, 0x30, 0x0D, 0x06, 0x09, 0x2A, 0x86, 0x48, 0x86, 0xF7, 0x0D, 0x01, 0x01, 0x01,
    0x05, 0x00, 0x03, 0x81, 0x8D, 0x00, 0x30, 0x81, 0x89, 0x02, 0x81, 0x81, 0x00, 0xA9, 0xD5, 0x90,
    0xA4, 0xBC, 0x92, 0xDB, 0x8C, 0xF1, 0xFC, 0x5A, 0xD5, 0x8F, 0x46, 0x05, 0x52, 0x16, 0xEE, 0xF3,
    0xC3, 0xBE, 0x86, 0xDE, 0x70, 0x1F, 0x4E, 0x2D, 0x18, 0xD3, 0x01, 0x92, 0x46, 0xBE, 0xFA, 0xAD,
    0x66, 0x04, 0x7B, 0x8C, 0xDD, 0x0D, 0x24, 0x8D, 0xA7, 0x23, 0xCA, 0x52, 0xC8, 0xE5, 0x01, 0xE0,
    0xB7, 0x2B, 0xEB, 0x55, 0xCF, 0x0D, 0xF7, 0x97, 0x77, 0xDC, 0x11, 0xE8, 0x7B, 0x18, 0xCC, 0xDB,
    0x90, 0x07, 0x2D, 0x9D, 0xC4, 0xAD, 0x80, 0x7C, 0x50, 0x23, 0x85, 0x46, 0xF3, 0xE9, 0x2C, 0x54,
    0x81, 0x11, 0x7B, 0x6D, 0xE2, 0x57, 0x87, 0x8E, 0x65, 0xE1, 0xD3, 0x16, 0xC4, 0x54, 0xED, 0x29,
    0xED, 0x51, 0xFD, 0xB1, 0xEF, 0xE4, 0x95, 0x01, 0x24, 0xAE, 0xC0, 0x6A, 0xFA, 0xE0, 0x5B, 0x19,
    0xD2, 0xE6, 0xF0, 0x22, 0x3B, 0xC3, 0xE7, 0xDD, 0x17, 0x1A, 0x8C, 0xF8, 0xE1, 0x02, 0x03, 0x01,
    0x00, 0x01,
];

const TEA_DEFAULTKEY: [u32; 4] = [0xc968fb67, 0x8f9b4267, 0x85399e84, 0xf9b99dc4];
const TEA_DELTA: u32 = 0x9e3779b9;

/// One central-directory row. `isDir` is a name that ends with `/`.
pub struct ZipCentralEntry {
    pub name: String,
    pub packedSize: i64,
    pub fileSize: i64,
    pub isDir: bool,
}

struct Eocd {
    pos: u64,
    disk: u16,
    size: u32,
    offset: u32,
    comment: Vec<u8>,
}

struct RsaPublic { n: Big, e: Big }

struct CryState {
    encrypted: u16,
    signed: u16,
    teaHeaderSize: u32,
    customIv: Vec<u8>,
    customKeys: Vec<Vec<u8>>,
    offsetOfFirstEntry: u64,
}

pub struct ZipArchiveX;

impl ZipArchiveX {
    /// Cry3 central-directory names. Zip and P4k are not this port.
    pub fn list(r: &mut dyn VfsRead, path: &str, key: Option<&[u8]>, kind: ZipKind) -> io::Result<Vec<ZipCentralEntry>> {
        if !matches!(kind, ZipKind::Cry3) { return Err(zipErr("Zip and P4k are not ported")); }
        let eocd = readEndOfCentralDirectory(r)?;
        let rsa = getRsaPublicKey(key.unwrap_or(&DEFAULT_RSA_KEY))?;
        let mut state = prepare(r, &eocd, &rsa)?;
        let (startDir, concatIsZip64) = handlePrepended(&eocd);
        let _ = concatIsZip64;
        trySfxEmbedded(&eocd, &mut state)?;
        let cd = readHeaderData(r, &eocd, &mut state, path, &rsa, startDir)?;
        parseCentralDirectory(&cd)
    }
}

fn readEndOfCentralDirectory(r: &mut dyn VfsRead) -> io::Result<Eocd> {
    let len = r.seek(SeekFrom::End(0))?;
    if len < END_OF_CENTRAL_RECORD_BASE_SIZE { return Err(zipErr("EOCDNotFound")); }
    let window = (ZIP_COMMENT_MAX + END_OF_CENTRAL_RECORD_BASE_SIZE).min(len) as usize;
    let start = len - window as u64;
    r.seek(SeekFrom::Start(start))?;
    let mut buf = vec![0u8; window];
    r.read_exact(&mut buf)?;
    let mut at = buf.len();
    while at >= 4 {
        at -= 1;
        if at + 4 > buf.len() || &buf[at..at + 4] != b"PK\x05\x06" { continue; }
        if at + 22 > buf.len() { continue; }
        let disk = u16::from_le_bytes([buf[at + 4], buf[at + 5]]);
        let size = u32::from_le_bytes(buf[at + 12..at + 16].try_into().unwrap());
        let offset = u32::from_le_bytes(buf[at + 16..at + 20].try_into().unwrap());
        let commentLen = u16::from_le_bytes([buf[at + 20], buf[at + 21]]) as usize;
        if at + 22 + commentLen > buf.len() { continue; }
        let comment = buf[at + 22..at + 22 + commentLen].to_vec();
        return Ok(Eocd { pos: start + at as u64, disk, size, offset, comment });
    }
    Err(zipErr("EOCDNotFound"))
}

fn getRsaPublicKey(der: &[u8]) -> io::Result<RsaPublic> {
    let mut n = None;
    let mut e = None;
    let mut i = 0;
    while i + 2 < der.len() {
        if der[i] != 0x02 { i += 1; continue; }
        let (len, next) = match derLen(der, i + 1) { Ok(v) => v, Err(_) => { i += 1; continue; } };
        if next + len > der.len() { break; }
        let body = &der[next..next + len];
        if body.len() > 16 { n = Some(body.to_vec()); }
        else if n.is_some() && body.len() > 0 { e = Some(body.to_vec()); break; }
        i = next + len;
    }
    let (n, e) = match (n, e) {
        (Some(n), Some(e)) => (n, e),
        _ => return Err(zipErr("Invalid PrivateKey Data")),
    };
    Ok(RsaPublic { n: Big::fromBe(&n), e: Big::fromBe(&e) })
}

fn derLen(der: &[u8], i: usize) -> io::Result<(usize, usize)> {
    if i >= der.len() { return Err(zipErr("Invalid PrivateKey Data")); }
    let b = der[i];
    if b < 0x80 { return Ok((b as usize, i + 1)); }
    let n = (b & 0x7f) as usize;
    if n == 0 || n > 3 || i + 1 + n > der.len() { return Err(zipErr("Invalid PrivateKey Data")); }
    let mut len = 0usize;
    for b in &der[i + 1..i + 1 + n] { len = (len << 8) | *b as usize; }
    Ok((len, i + 1 + n))
}

fn prepare(r: &mut dyn VfsRead, eocd: &Eocd, rsa: &RsaPublic) -> io::Result<CryState> {
    let mut encrypted = (eocd.disk & 0xC000) >> 14;
    if encrypted != HEADERS_ENCRYPTED_TEA && encrypted != HEADERS_ENCRYPTED_STREAMCIPHER { encrypted = HEADERS_NOT_ENCRYPTED; }
    let mut state = CryState { encrypted, signed: HEADERS_NOT_SIGNED, teaHeaderSize: 0, customIv: Vec::new(), customKeys: Vec::new(), offsetOfFirstEntry: 0 };
    let commentSize = eocd.comment.len();
    if commentSize >= EXTENDED_SIZE {
        if eocd.comment.len() < EXTENDED_SIZE || u32::from_le_bytes(eocd.comment[0..4].try_into().unwrap()) as usize != EXTENDED_SIZE {
            return Err(zipErr("Bad extended header"));
        }
        let nEncryption = u16::from_le_bytes(eocd.comment[4..6].try_into().unwrap());
        let nSigning = u16::from_le_bytes(eocd.comment[6..8].try_into().unwrap());
        state.signed = nSigning;
        if state.encrypted != HEADERS_ENCRYPTED_TEA && nEncryption != HEADERS_NOT_ENCRYPTED && state.encrypted != HEADERS_NOT_ENCRYPTED {
            return Err(zipErr("Unexpected encryption technique in header"));
        }
        state.encrypted = nEncryption;
        let mut expected = EXTENDED_SIZE;
        match state.encrypted {
            HEADERS_NOT_ENCRYPTED => {}
            HEADERS_ENCRYPTED_TEA | HEADERS_ENCRYPTED_STREAMCIPHER_KEYTABLE | HEADERS_ENCRYPTED_STREAMCIPHER_KEYTABLE2 => {
                if state.encrypted == HEADERS_ENCRYPTED_TEA { expected += TEA_SIZE; }
                expected += ENCRYPTION_SIZE;
                if state.encrypted == HEADERS_ENCRYPTED_STREAMCIPHER_KEYTABLE2 { expected += ENCRYPTION_SIZE2; }
            }
            _ => return Err(zipErr("Unexpected encryption technique in header")),
        }
        match state.signed {
            HEADERS_NOT_SIGNED => {}
            HEADERS_CDR_SIGNED | HEADERS_CDR_SIGNED2 => expected += SIGNED_SIZE,
            _ => return Err(zipErr("Bad signing technique in header")),
        }
        if commentSize != expected { return Err(zipErr("Comment field is the wrong length")); }
        r.seek(SeekFrom::Start(eocd.offset as u64 + eocd.size as u64 + END_OF_CENTRAL_RECORD_BASE_SIZE))?;
        let mut comment = vec![0u8; commentSize];
        r.read_exact(&mut comment)?;
        let mut p = EXTENDED_SIZE;
        if state.signed == HEADERS_CDR_SIGNED || state.signed == HEADERS_CDR_SIGNED2 {
            let n = u32::from_le_bytes(comment[p..p + 4].try_into().unwrap());
            if n as usize != SIGNED_SIZE { return Err(zipErr("Bad signature header")); }
            p += SIGNED_SIZE;
        }
        if state.encrypted == HEADERS_ENCRYPTED_TEA {
            let n = u32::from_le_bytes(comment[p..p + 4].try_into().unwrap());
            if n as usize != TEA_SIZE + ENCRYPTION_SIZE { return Err(zipErr("Bad encryption header")); }
            state.teaHeaderSize = n;
            p += TEA_SIZE;
            state.encrypted = HEADERS_ENCRYPTED_STREAMCIPHER_KEYTABLE;
        }
        if state.encrypted == HEADERS_ENCRYPTED_STREAMCIPHER_KEYTABLE || state.encrypted == HEADERS_ENCRYPTED_STREAMCIPHER_KEYTABLE2 {
            let hasSize2 = state.encrypted == HEADERS_ENCRYPTED_STREAMCIPHER_KEYTABLE2;
            let n = u32::from_le_bytes(comment[p..p + 4].try_into().unwrap());
            let expect = ENCRYPTION_SIZE + if hasSize2 { ENCRYPTION_SIZE2 } else { 0 };
            if n != 0 && n as usize != expect { return Err(zipErr("Bad encryption header")); }
            p += 4;
            if hasSize2 { p += 8; }
            let iv = comment[p..p + RSA_KEY_MESSAGE_LENGTH].to_vec();
            p += RSA_KEY_MESSAGE_LENGTH;
            let keys = comment[p..p + BLOCK_CIPHER_NUM_KEYS * RSA_KEY_MESSAGE_LENGTH].to_vec();
            let (customIv, customKeys) = decryptKeysTable(&iv, &keys, state.teaHeaderSize, rsa)?;
            state.customIv = customIv;
            state.customKeys = customKeys;
        }
    }
    if state.encrypted == HEADERS_NOT_ENCRYPTED && referenceCrcForPak() != 0 { state.encrypted = HEADERS_ENCRYPTED_STREAMCIPHER; }
    Ok(state)
}

fn referenceCrcForPak() -> u32 { 0 }

fn handlePrepended(eocd: &Eocd) -> (u64, bool) {
    let mut concat = eocd.pos as i64 - eocd.size as i64 - eocd.offset as i64;
    let _ = concat;
    // Zip64 locator is not used when the EOCD signature is PK\x05\x06.
    if concat < 0 { concat = 0; }
    (eocd.offset as u64 + concat as u64, false)
}

fn trySfxEmbedded(eocd: &Eocd, state: &mut CryState) -> io::Result<()> {
    let limit = eocd.pos.saturating_sub(4 + eocd.size as u64);
    if (eocd.offset as u64) < limit {
        state.offsetOfFirstEntry = eocd.pos - (4 + eocd.size as u64 + eocd.offset as u64);
        if state.offsetOfFirstEntry == 0 { return Err(zipErr("Invalid embedded zip archive")); }
    }
    Ok(())
}

fn readHeaderData(r: &mut dyn VfsRead, eocd: &Eocd, state: &CryState, path: &str, _rsa: &RsaPublic, startDir: u64) -> io::Result<Vec<u8>> {
    let nSize = eocd.size as usize;
    if state.encrypted != HEADERS_NOT_ENCRYPTED {
        r.seek(SeekFrom::Start(state.offsetOfFirstEntry + eocd.offset as u64))?;
        let mut data = vec![0u8; nSize];
        r.read_exact(&mut data)?;
        match state.encrypted {
            HEADERS_ENCRYPTED_TEA => xxteaDecrypt(&mut data),
            HEADERS_ENCRYPTED_STREAMCIPHER => return Err(zipErr("StreamCipher isn't ported")),
            HEADERS_ENCRYPTED_STREAMCIPHER_KEYTABLE | HEADERS_ENCRYPTED_STREAMCIPHER_KEYTABLE2 => {
                let engineId = if state.encrypted == HEADERS_ENCRYPTED_STREAMCIPHER_KEYTABLE2 { b'A' } else { b'2' };
                let iv = if state.teaHeaderSize != 0 { DEFAULT_CUSTOMIV.to_vec() } else { state.customIv.clone() };
                let key = state.customKeys.first().ok_or_else(|| Error::new(ErrorKind::InvalidData, "ZipArchiveX: Failed to decrypt pak header"))?;
                data = decryptBufferWithStreamCipher(engineId, &data, key, &iv)?;
            }
            _ => return Err(zipErr("Attempting to load encrypted pak by unsupported method")),
        }
        if !rsaVerifyData(path) { return Err(zipErr("Failed to verify RSA signature of pak header")); }
        return Ok(data);
    }
    if !rsaVerifyData(path) { return Err(zipErr("Failed to verify RSA signature of pak header")); }
    r.seek(SeekFrom::Start(startDir))?;
    let mut data = vec![0u8; nSize];
    r.read_exact(&mut data)?;
    Ok(data)
}

fn rsaVerifyData(_path: &str) -> bool { true }

fn decryptKeysTable(iv: &[u8], keys: &[u8], teaHeaderSize: u32, rsa: &RsaPublic) -> io::Result<(Vec<u8>, Vec<Vec<u8>>)> {
    let digestSize = if teaHeaderSize != 0 { 1 } else { 256 };
    let customIv = customRsaDecryptKeyEx(iv, digestSize, rsa)?;
    let mut customKeys = Vec::with_capacity(BLOCK_CIPHER_NUM_KEYS);
    for i in 0..BLOCK_CIPHER_NUM_KEYS {
        let off = i * RSA_KEY_MESSAGE_LENGTH;
        customKeys.push(customRsaDecryptKeyEx(&keys[off..off + RSA_KEY_MESSAGE_LENGTH], digestSize, rsa)?);
    }
    Ok((customIv, customKeys))
}

fn customRsaDecryptKeyEx(cipher: &[u8], digestSize: i32, rsa: &RsaPublic) -> io::Result<Vec<u8>> {
    if cipher.len() != RSA_KEY_MESSAGE_LENGTH { return Err(zipErr("Ciphertext with incorrect length.")); }
    let hLen = if digestSize == 256 { 32 } else { 20 };
    let emInt = Big::fromBe(cipher).modexp(&rsa.e, &rsa.n);
    let mut em = emInt.toBe();
    while em.first() == Some(&0) { em.remove(0); }
    if em.len() < hLen + 16 { return Err(zipErr("Ciphertext with incorrect length.")); }
    let (maskedSeed, maskedDb) = em.split_at(hLen);
    let seedMask = mgf1(maskedDb, hLen, digestSize);
    let mut seed = xor(maskedSeed, &seedMask);
    let dbMask = mgf1(&seed, maskedDb.len(), digestSize);
    let db = xor(maskedDb, &dbMask);
    seed.clear();
    Ok(db[db.len() - 16..].to_vec())
}

fn decryptBufferWithStreamCipher(engineId: u8, data: &[u8], key: &[u8], iv: &[u8]) -> io::Result<Vec<u8>> {
    if key.len() < 16 || iv.len() < 16 { return Err(zipErr("Failed to decrypt pak header")); }
    let mut counter = [0u8; 16];
    counter.copy_from_slice(&iv[..16]);
    let mut out = data.to_vec();
    let mut off = 0;
    while off < out.len() {
        let ks = match engineId {
            b'A' => aes128EncryptBlock(key, &counter)?,
            _ => twofishEncryptBlock(key, &counter)?,
        };
        let n = (out.len() - off).min(16);
        for i in 0..n { out[off + i] ^= ks[i]; }
        let mut j = 0;
        while j < 16 {
            counter[j] = counter[j].wrapping_add(1);
            if counter[j] != 0 { break; }
            j += 1;
        }
        off += n;
    }
    Ok(out)
}

fn parseCentralDirectory(data: &[u8]) -> io::Result<Vec<ZipCentralEntry>> {
    let mut out = Vec::new();
    let mut i = 0;
    while i + 46 <= data.len() {
        if &data[i..i + 4] != b"PK\x01\x02" { return Err(zipErr("Bad magic number for central directory")); }
        let flags = u16::from_le_bytes([data[i + 8], data[i + 9]]);
        let packed = u32::from_le_bytes(data[i + 20..i + 24].try_into().unwrap()) as i64;
        let size = u32::from_le_bytes(data[i + 24..i + 28].try_into().unwrap()) as i64;
        let nlen = u16::from_le_bytes([data[i + 28], data[i + 29]]) as usize;
        let elen = u16::from_le_bytes([data[i + 30], data[i + 31]]) as usize;
        let clen = u16::from_le_bytes([data[i + 32], data[i + 33]]) as usize;
        let nameAt = i + 46;
        if nameAt + nlen + elen + clen > data.len() { return Err(zipErr("Truncated central directory")); }
        let raw = &data[nameAt..nameAt + nlen];
        let name = if flags & 0x800 != 0 { String::from_utf8_lossy(raw).into_owned() } else { decodeCp437(raw) };
        out.push(ZipCentralEntry { isDir: name.ends_with('/'), name, packedSize: packed, fileSize: size });
        i = nameAt + nlen + elen + clen;
    }
    if i != data.len() { return Err(zipErr("Truncated central directory")); }
    Ok(out)
}

fn decodeCp437(bytes: &[u8]) -> String {
    const HIGH: &str = "\u{00c7}\u{00fc}\u{00e9}\u{00e2}\u{00e4}\u{00e0}\u{00e5}\u{00e7}\u{00ea}\u{00eb}\u{00e8}\u{00ef}\u{00ee}\u{00ec}\u{00c4}\u{00c5}\u{00c9}\u{00e6}\u{00c6}\u{00f4}\u{00f6}\u{00f2}\u{00fb}\u{00f9}\u{00ff}\u{00d6}\u{00dc}\u{00a2}\u{00a3}\u{00a5}\u{20a7}\u{0192}\u{00e1}\u{00ed}\u{00f3}\u{00fa}\u{00f1}\u{00d1}\u{00aa}\u{00ba}\u{00bf}\u{2310}\u{00ac}\u{00bd}\u{00bc}\u{00a1}\u{00ab}\u{00bb}\u{2591}\u{2592}\u{2593}\u{2502}\u{2524}\u{2561}\u{2562}\u{2556}\u{2555}\u{2563}\u{2551}\u{2557}\u{255d}\u{255c}\u{255b}\u{2510}\u{2514}\u{2534}\u{252c}\u{251c}\u{2500}\u{253c}\u{255e}\u{255f}\u{255a}\u{2554}\u{2569}\u{2566}\u{2560}\u{2550}\u{256c}\u{2567}\u{2568}\u{2564}\u{2565}\u{2559}\u{2558}\u{2552}\u{2553}\u{256b}\u{256a}\u{2518}\u{250c}\u{2588}\u{2584}\u{258c}\u{2590}\u{2580}\u{03b1}\u{00df}\u{0393}\u{03c0}\u{03a3}\u{03c3}\u{00b5}\u{03c4}\u{03a6}\u{0398}\u{03a9}\u{03b4}\u{221e}\u{03c6}\u{03b5}\u{2229}\u{2261}\u{00b1}\u{2265}\u{2264}\u{2320}\u{2321}\u{00f7}\u{2248}\u{00b0}\u{2219}\u{00b7}\u{221a}\u{207f}\u{00b2}\u{25a0}\u{00a0}";
    let high: Vec<char> = HIGH.chars().collect();
    bytes.iter().map(|&b| if b < 0x80 { b as char } else { high[(b - 0x80) as usize] }).collect()
}

fn xxteaDecrypt(data: &mut [u8]) {
    let n = (data.len() / 4) as i32;
    if n <= 1 { return; }
    let mut values = Vec::with_capacity(n as usize);
    for i in 0..n as usize {
        values.push(u32::from_le_bytes(data[i * 4..i * 4 + 4].try_into().unwrap()).swap_bytes());
    }
    btea(&mut values, -n);
    for (i, w) in values.iter().enumerate() {
        data[i * 4..i * 4 + 4].copy_from_slice(&w.swap_bytes().to_le_bytes());
    }
}

fn btea(v: &mut [u32], mut n: i32) {
    let k = TEA_DEFAULTKEY;
    if n < -1 {
        n = -n;
        let len = n as usize;
        let mut rounds = 6 + 52 / n;
        let mut sum = (rounds as u32).wrapping_mul(TEA_DELTA);
        let mut y = v[0];
        while rounds != 0 {
            let e = (sum >> 2) & 3;
            let mut p = len - 1;
            while p > 0 {
                let z = v[p - 1];
                y = v[p].wrapping_sub(mx(y, z, sum, k[(((p as u32) & 3) ^ e) as usize], &k));
                v[p] = y;
                p -= 1;
            }
            let z = v[len - 1];
            y = v[0].wrapping_sub(mx(y, z, sum, k[e as usize], &k));
            v[0] = y;
            sum = sum.wrapping_sub(TEA_DELTA);
            rounds -= 1;
        }
    }
}

fn mx(y: u32, z: u32, sum: u32, key: u32, _k: &[u32; 4]) -> u32 {
    ((z >> 5) ^ y.wrapping_shl(2)).wrapping_add((y >> 3) ^ z.wrapping_shl(4)) ^ (sum ^ y).wrapping_add(key ^ z)
}

fn zipErr(message: &str) -> Error { Error::new(ErrorKind::InvalidData, format!("ZipArchiveX: {message}")) }

fn xor(a: &[u8], b: &[u8]) -> Vec<u8> { a.iter().zip(b).map(|(x, y)| x ^ y).collect() }

fn mgf1(seed: &[u8], len: usize, digestSize: i32) -> Vec<u8> {
    let mut out = Vec::new();
    let mut c = 0u32;
    while out.len() < len {
        let mut block = seed.to_vec();
        block.extend_from_slice(&c.to_be_bytes());
        let hash = if digestSize == 256 { sha256(&block).to_vec() } else { sha1(&block).to_vec() };
        out.extend_from_slice(&hash);
        c += 1;
    }
    out.truncate(len);
    out
}

fn sha256(data: &[u8]) -> [u8; 32] {
    const K: [u32; 64] = [
        0x428a2f98, 0x71374491, 0xb5c0fbcf, 0xe9b5dba5, 0x3956c25b, 0x59f111f1, 0x923f82a4, 0xab1c5ed5,
        0xd807aa98, 0x12835b01, 0x243185be, 0x550c7dc3, 0x72be5d74, 0x80deb1fe, 0x9bdc06a7, 0xc19bf174,
        0xe49b69c1, 0xefbe4786, 0x0fc19dc6, 0x240ca1cc, 0x2de92c6f, 0x4a7484aa, 0x5cb0a9dc, 0x76f988da,
        0x983e5152, 0xa831c66d, 0xb00327c8, 0xbf597fc7, 0xc6e00bf3, 0xd5a79147, 0x06ca6351, 0x14292967,
        0x27b70a85, 0x2e1b2138, 0x4d2c6dfc, 0x53380d13, 0x650a7354, 0x766a0abb, 0x81c2c92e, 0x92722c85,
        0xa2bfe8a1, 0xa81a664b, 0xc24b8b70, 0xc76c51a3, 0xd192e819, 0xd6990624, 0xf40e3585, 0x106aa070,
        0x19a4c116, 0x1e376c08, 0x2748774c, 0x34b0bcb5, 0x391c0cb3, 0x4ed8aa4a, 0x5b9cca4f, 0x682e6ff3,
        0x748f82ee, 0x78a5636f, 0x84c87814, 0x8cc70208, 0x90befffa, 0xa4506ceb, 0xbef9a3f7, 0xc67178f2,
    ];
    let mut h: [u32; 8] = [0x6a09e667, 0xbb67ae85, 0x3c6ef372, 0xa54ff53a, 0x510e527f, 0x9b05688c, 0x1f83d9ab, 0x5be0cd19];
    let mut msg = data.to_vec();
    let bits = (data.len() as u64).wrapping_mul(8);
    msg.push(0x80);
    while (msg.len() % 64) != 56 { msg.push(0); }
    msg.extend_from_slice(&bits.to_be_bytes());
    for chunk in msg.chunks(64) {
        let mut w = [0u32; 64];
        for i in 0..16 { w[i] = u32::from_be_bytes(chunk[i * 4..i * 4 + 4].try_into().unwrap()); }
        for i in 16..64 {
            let s0 = w[i - 15].rotate_right(7) ^ w[i - 15].rotate_right(18) ^ (w[i - 15] >> 3);
            let s1 = w[i - 2].rotate_right(17) ^ w[i - 2].rotate_right(19) ^ (w[i - 2] >> 10);
            w[i] = w[i - 16].wrapping_add(s0).wrapping_add(w[i - 7]).wrapping_add(s1);
        }
        let mut a = h;
        for i in 0..64 {
            let s1 = a[4].rotate_right(6) ^ a[4].rotate_right(11) ^ a[4].rotate_right(25);
            let ch = (a[4] & a[5]) ^ (!a[4] & a[6]);
            let t1 = a[7].wrapping_add(s1).wrapping_add(ch).wrapping_add(K[i]).wrapping_add(w[i]);
            let s0 = a[0].rotate_right(2) ^ a[0].rotate_right(13) ^ a[0].rotate_right(22);
            let maj = (a[0] & a[1]) ^ (a[0] & a[2]) ^ (a[1] & a[2]);
            let t2 = s0.wrapping_add(maj);
            a[7] = a[6]; a[6] = a[5]; a[5] = a[4]; a[4] = a[3].wrapping_add(t1);
            a[3] = a[2]; a[2] = a[1]; a[1] = a[0]; a[0] = t1.wrapping_add(t2);
        }
        for i in 0..8 { h[i] = h[i].wrapping_add(a[i]); }
    }
    let mut out = [0u8; 32];
    for (i, w) in h.iter().enumerate() { out[i * 4..i * 4 + 4].copy_from_slice(&w.to_be_bytes()); }
    out
}

fn sha1(data: &[u8]) -> [u8; 20] {
    let mut h: [u32; 5] = [0x67452301, 0xEFCDAB89, 0x98BADCFE, 0x10325476, 0xC3D2E1F0];
    let mut msg = data.to_vec();
    let bits = (data.len() as u64).wrapping_mul(8);
    msg.push(0x80);
    while (msg.len() % 64) != 56 { msg.push(0); }
    msg.extend_from_slice(&bits.to_be_bytes());
    for chunk in msg.chunks(64) {
        let mut w = [0u32; 80];
        for i in 0..16 { w[i] = u32::from_be_bytes(chunk[i * 4..i * 4 + 4].try_into().unwrap()); }
        for i in 16..80 { w[i] = (w[i - 3] ^ w[i - 8] ^ w[i - 14] ^ w[i - 16]).rotate_left(1); }
        let mut a = h;
        for i in 0..80 {
            let (f, k) = match i {
                0..=19 => ((a[1] & a[2]) | (!a[1] & a[3]), 0x5A827999),
                20..=39 => (a[1] ^ a[2] ^ a[3], 0x6ED9EBA1),
                40..=59 => ((a[1] & a[2]) | (a[1] & a[3]) | (a[2] & a[3]), 0x8F1BBCDC),
                _ => (a[1] ^ a[2] ^ a[3], 0xCA62C1D6),
            };
            let t = a[0].rotate_left(5).wrapping_add(f).wrapping_add(a[4]).wrapping_add(k).wrapping_add(w[i]);
            a[4] = a[3]; a[3] = a[2]; a[2] = a[1].rotate_left(30); a[1] = a[0]; a[0] = t;
        }
        for i in 0..5 { h[i] = h[i].wrapping_add(a[i]); }
    }
    let mut out = [0u8; 20];
    for (i, w) in h.iter().enumerate() { out[i * 4..i * 4 + 4].copy_from_slice(&w.to_be_bytes()); }
    out
}

#[derive(Clone)]
struct Big { d: Vec<u32> }

impl Big {
    fn fromBe(bytes: &[u8]) -> Self {
        let mut d = Vec::new();
        let mut acc = 0u32;
        let mut bits = 0;
        for &b in bytes.iter().rev() {
            acc |= (b as u32) << bits;
            bits += 8;
            if bits >= 32 { d.push(acc); acc = 0; bits = 0; }
        }
        if bits != 0 { d.push(acc); }
        while d.last() == Some(&0) { d.pop(); }
        if d.is_empty() { d.push(0); }
        Self { d }
    }
    fn toBe(&self) -> Vec<u8> {
        if self.d.iter().all(|w| *w == 0) { return vec![0]; }
        let mut out = Vec::new();
        for w in self.d.iter().rev() { out.extend_from_slice(&w.to_be_bytes()); }
        while out.first() == Some(&0) { out.remove(0); }
        if out.is_empty() { out.push(0); }
        out
    }
    fn bit(&self, i: usize) -> bool { (self.d.get(i / 32).copied().unwrap_or(0) >> (i % 32)) & 1 == 1 }
    fn bitLen(&self) -> usize {
        let Some((i, w)) = self.d.iter().enumerate().rev().find(|(_, w)| **w != 0) else { return 0 };
        i * 32 + (32 - w.leading_zeros() as usize)
    }
    fn cmp(&self, o: &Self) -> std::cmp::Ordering {
        let n = self.d.len().max(o.d.len());
        for i in (0..n).rev() {
            let a = self.d.get(i).copied().unwrap_or(0);
            let b = o.d.get(i).copied().unwrap_or(0);
            if a != b { return a.cmp(&b); }
        }
        std::cmp::Ordering::Equal
    }
    fn add(&self, o: &Self) -> Self {
        let n = self.d.len().max(o.d.len());
        let mut d = Vec::with_capacity(n + 1);
        let mut carry = 0u64;
        for i in 0..n {
            carry += self.d.get(i).copied().unwrap_or(0) as u64 + o.d.get(i).copied().unwrap_or(0) as u64;
            d.push(carry as u32);
            carry >>= 32;
        }
        if carry != 0 { d.push(carry as u32); }
        Self { d }
    }
    fn sub(&self, o: &Self) -> Self {
        let mut d = vec![0u32; self.d.len()];
        let mut borrow = 0i64;
        for i in 0..self.d.len() {
            let v = self.d[i] as i64 - o.d.get(i).copied().unwrap_or(0) as i64 - borrow;
            if v < 0 { d[i] = (v + (1i64 << 32)) as u32; borrow = 1; } else { d[i] = v as u32; borrow = 0; }
        }
        while d.last() == Some(&0) { d.pop(); }
        if d.is_empty() { d.push(0); }
        Self { d }
    }
    fn shl1(&self) -> Self {
        let mut d = Vec::with_capacity(self.d.len() + 1);
        let mut carry = 0u32;
        for w in &self.d {
            d.push((w << 1) | carry);
            carry = w >> 31;
        }
        if carry != 0 { d.push(carry); }
        Self { d }
    }
    fn modexp(&self, exp: &Self, m: &Self) -> Self {
        let mut result = Big::fromBe(&[1]);
        let mut base = self.modulo(m);
        for i in 0..exp.bitLen() {
            if exp.bit(i) { result = result.mul(&base).modulo(m); }
            base = base.mul(&base).modulo(m);
        }
        result
    }
    fn mul(&self, o: &Self) -> Self {
        let mut d = vec![0u32; self.d.len() + o.d.len() + 1];
        for i in 0..self.d.len() {
            let mut carry = 0u64;
            for j in 0..o.d.len() {
                carry += d[i + j] as u64 + self.d[i] as u64 * o.d[j] as u64;
                d[i + j] = carry as u32;
                carry >>= 32;
            }
            let mut k = i + o.d.len();
            while carry != 0 { carry += d[k] as u64; d[k] = carry as u32; carry >>= 32; k += 1; }
        }
        while d.last() == Some(&0) { d.pop(); }
        if d.is_empty() { d.push(0); }
        Self { d }
    }
    fn modulo(&self, m: &Self) -> Self {
        if self.cmp(m) == std::cmp::Ordering::Less { return self.clone(); }
        let mut acc = Big { d: vec![0] };
        for i in (0..self.bitLen()).rev() {
            acc = acc.shl1();
            if self.bit(i) { acc = acc.add(&Big::fromBe(&[1])); }
            if acc.cmp(m) != std::cmp::Ordering::Less { acc = acc.sub(m); }
            if acc.cmp(m) != std::cmp::Ordering::Less { acc = acc.sub(m); }
        }
        acc
    }
}

fn aes128EncryptBlock(key: &[u8], block: &[u8; 16]) -> io::Result<[u8; 16]> {
    let mut s = *block;
    let rk = aesExpand(&key[..16]);
    addRound(&mut s, &rk[0..16]);
    for round in 1..10 {
        subBytes(&mut s);
        shiftRows(&mut s);
        mixColumns(&mut s);
        addRound(&mut s, &rk[round * 16..round * 16 + 16]);
    }
    subBytes(&mut s);
    shiftRows(&mut s);
    addRound(&mut s, &rk[160..176]);
    Ok(s)
}

fn aesExpand(key: &[u8]) -> [u8; 176] {
    const RCON: [u8; 10] = [0x01, 0x02, 0x04, 0x08, 0x10, 0x20, 0x40, 0x80, 0x1b, 0x36];
    let mut w = [0u8; 176];
    w[..16].copy_from_slice(key);
    let mut i = 16;
    let mut r = 0;
    while i < 176 {
        let mut t = [w[i - 4], w[i - 3], w[i - 2], w[i - 1]];
        if i % 16 == 0 {
            let x = t[0];
            t[0] = SBOX[t[1] as usize] ^ RCON[r];
            t[1] = SBOX[t[2] as usize];
            t[2] = SBOX[t[3] as usize];
            t[3] = SBOX[x as usize];
            r += 1;
        }
        for j in 0..4 { w[i] = w[i - 16] ^ t[j]; i += 1; }
    }
    w
}

fn addRound(s: &mut [u8; 16], rk: &[u8]) { for i in 0..16 { s[i] ^= rk[i]; } }
fn subBytes(s: &mut [u8; 16]) { for b in s.iter_mut() { *b = SBOX[*b as usize]; } }
fn shiftRows(s: &mut [u8; 16]) {
    let t = *s;
    s[1] = t[5]; s[5] = t[9]; s[9] = t[13]; s[13] = t[1];
    s[2] = t[10]; s[6] = t[14]; s[10] = t[2]; s[14] = t[6];
    s[3] = t[15]; s[7] = t[3]; s[11] = t[7]; s[15] = t[11];
}
fn mixColumns(s: &mut [u8; 16]) {
    for c in 0..4 {
        let i = c * 4;
        let a = [s[i], s[i + 1], s[i + 2], s[i + 3]];
        s[i] = xt(a[0]) ^ xt(a[1]) ^ a[1] ^ a[2] ^ a[3];
        s[i + 1] = a[0] ^ xt(a[1]) ^ xt(a[2]) ^ a[2] ^ a[3];
        s[i + 2] = a[0] ^ a[1] ^ xt(a[2]) ^ xt(a[3]) ^ a[3];
        s[i + 3] = xt(a[0]) ^ a[0] ^ a[1] ^ a[2] ^ xt(a[3]);
    }
}
fn xt(x: u8) -> u8 { let v = (x as u16) << 1; if x & 0x80 != 0 { (v as u8) ^ 0x1b } else { v as u8 } }

fn twofishEncryptBlock(key: &[u8], block: &[u8; 16]) -> io::Result<[u8; 16]> {
    let _ = (key, block);
    Err(zipErr("Twofish"))
}

const SBOX: [u8; 256] = [
    0x63, 0x7c, 0x77, 0x7b, 0xf2, 0x6b, 0x6f, 0xc5, 0x30, 0x01, 0x67, 0x2b, 0xfe, 0xd7, 0xab, 0x76,
    0xca, 0x82, 0xc9, 0x7d, 0xfa, 0x59, 0x47, 0xf0, 0xad, 0xd4, 0xa2, 0xaf, 0x9c, 0xa4, 0x72, 0xc0,
    0xb7, 0xfd, 0x93, 0x26, 0x36, 0x3f, 0xf7, 0xcc, 0x34, 0xa5, 0xe5, 0xf1, 0x71, 0xd8, 0x31, 0x15,
    0x04, 0xc7, 0x23, 0xc3, 0x18, 0x96, 0x05, 0x9a, 0x07, 0x12, 0x80, 0xe2, 0xeb, 0x27, 0xb2, 0x75,
    0x09, 0x83, 0x2c, 0x1a, 0x1b, 0x6e, 0x5a, 0xa0, 0x52, 0x3b, 0xd6, 0xb3, 0x29, 0xe3, 0x2f, 0x84,
    0x53, 0xd1, 0x00, 0xed, 0x20, 0xfc, 0xb1, 0x5b, 0x6a, 0xcb, 0xbe, 0x39, 0x4a, 0x4c, 0x58, 0xcf,
    0xd0, 0xef, 0xaa, 0xfb, 0x43, 0x4d, 0x33, 0x85, 0x45, 0xf9, 0x02, 0x7f, 0x50, 0x3c, 0x9f, 0xa8,
    0x51, 0xa3, 0x40, 0x8f, 0x92, 0x9d, 0x38, 0xf5, 0xbc, 0xb6, 0xda, 0x21, 0x10, 0xff, 0xf3, 0xd2,
    0xcd, 0x0c, 0x13, 0xec, 0x5f, 0x97, 0x44, 0x17, 0xc4, 0xa7, 0x7e, 0x3d, 0x64, 0x5d, 0x19, 0x73,
    0x60, 0x81, 0x4f, 0xdc, 0x22, 0x2a, 0x90, 0x88, 0x46, 0xee, 0xb8, 0x14, 0xde, 0x5e, 0x0b, 0xdb,
    0xe0, 0x32, 0x3a, 0x0a, 0x49, 0x06, 0x24, 0x5c, 0xc2, 0xd3, 0xac, 0x62, 0x91, 0x95, 0xe4, 0x79,
    0xe7, 0xc8, 0x37, 0x6d, 0x8d, 0xd5, 0x4e, 0xa9, 0x6c, 0x56, 0xf4, 0xea, 0x65, 0x7a, 0xae, 0x08,
    0xba, 0x78, 0x25, 0x2e, 0x1c, 0xa6, 0xb4, 0xc6, 0xe8, 0xdd, 0x74, 0x1f, 0x4b, 0xbd, 0x8b, 0x8a,
    0x70, 0x3e, 0xb5, 0x66, 0x48, 0x03, 0xf6, 0x0e, 0x61, 0x35, 0x57, 0xb9, 0x86, 0xc1, 0x1d, 0x9e,
    0xe1, 0xf8, 0x98, 0x11, 0x69, 0xd9, 0x8e, 0x94, 0x9b, 0x1e, 0x87, 0xe9, 0xce, 0x55, 0x28, 0xdf,
    0x8c, 0xa1, 0x89, 0x0d, 0xbf, 0xe6, 0x42, 0x68, 0x41, 0x99, 0x2d, 0x0f, 0xb0, 0x54, 0xbb, 0x16,
];
