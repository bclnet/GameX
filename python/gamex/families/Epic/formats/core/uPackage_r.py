from __future__ import annotations
import hashlib
from io import BytesIO
from openx.core import BinaryReader
from openx.core.poly.system import MathX

class FObjectExport:
    def __init__(self, objectName, serialOffset, serialSize, packedSize, compressed, flags, method):
        self.objectName = objectName
        self.serialOffset = serialOffset
        self.serialSize = serialSize
        self.packedSize = packedSize
        self.compressed = compressed
        self.flags = flags
        self.method = method

# AesStream. AES-256-ECB, no padding. The key is Game.Key.
# TryReadPak and Decrypt live here, next to the stream. The other streams are not ported.
class AesStream:
    def __init__(self, r: BinaryReader, game):
        self.f = r.f
        key = game.key
        if not isinstance(key, (bytes, bytearray)) or len(key) != 32: raise Exception('key')
        self.key = bytes(key)

    def read(self, count: int) -> bytes:
        data = bytes(self.f.read(count))
        if len(data) == 0: return data
        if len(data) % 16 != 0: raise Exception('key')
        from Crypto.Cipher import AES
        return AES.new(self.key, AES.MODE_ECB).decrypt(data)

def decrypt(game, data) -> bytes:
    stream = AesStream(BinaryReader(BytesIO(data)), game)
    plain = stream.read(len(data))
    if len(plain) != len(data): raise EOFError()
    return plain

# UnrealPak v11. bEncryptedIndex is the byte before magic 0x5A6F12E1.
def tryReadPak(game, r: BinaryReader):
    length = r.length
    if length is None or length < 4: return None
    tail = min(300, length)
    r.seek(length - tail)
    buf = bytes(r.readBytes(tail))
    at = -1
    for i in range(len(buf) - 4, -1, -1):
        if buf[i] == 0xE1 and buf[i + 1] == 0x12 and buf[i + 2] == 0x6F and buf[i + 3] == 0x5A:
            at = i
            break
    if at < 0: return None
    off = length - tail + at
    if off < 1 or off + 204 > length: return None
    encrypted = buf[at - 1] != 0
    fr = BinaryReader(BytesIO(buf[at + 4:]))
    version = fr.readInt32()
    if version != 11: return None
    indexOffset = fr.readInt64()
    indexSize = fr.readInt64()
    indexHash = bytes(fr.readBytes(20))
    methods = []
    for _ in range(5):
        raw = bytes(fr.readBytes(32))
        n = raw.find(0)
        if n < 0: n = len(raw)
        methods.append(raw[:n].decode('ascii', 'replace'))
    if indexOffset < 0 or indexSize <= 0 or indexOffset > length or indexSize > length - indexOffset:
        raise Exception('pak index')
    r.seek(indexOffset)
    index = bytes(r.readBytes(indexSize))
    if len(index) != indexSize: raise Exception('pak index')
    if encrypted: index = decrypt(game, index)
    if hashlib.sha1(index).digest() != indexHash: raise Exception('pak index hash')
    ir = BinaryReader(BytesIO(index))
    ir.readL32VString()
    numEntries = ir.readInt32()
    ir.readUInt64()
    if ir.readInt32() != 0:
        ir.readInt64(); ir.readInt64(); ir.readBytes(20)
    hasDir = ir.readInt32() != 0
    dirOff = ir.readInt64() if hasDir else 0
    dirSize = ir.readInt64() if hasDir else 0
    dirHash = bytes(ir.readBytes(20)) if hasDir else None
    if not hasDir:
        if numEntries != 0: raise Exception('pak directory')
        return []
    encodedSize = ir.readInt32()
    if encodedSize < 0: raise Exception('pak index')
    encoded = bytes(ir.readBytes(encodedSize))
    if len(encoded) != encodedSize: raise Exception('pak index')
    if ir.readInt32() != 0: raise Exception('non-encoded pak entries')
    if dirOff < 0 or dirSize <= 0 or dirOff > length or dirSize > length - dirOff:
        raise Exception('pak directory')
    r.seek(dirOff)
    directory = bytes(r.readBytes(dirSize))
    if len(directory) != dirSize: raise Exception('pak directory')
    if encrypted: directory = decrypt(game, directory)
    if hashlib.sha1(directory).digest() != dirHash: raise Exception('pak directory hash')
    dr = BinaryReader(BytesIO(directory))
    dirCount = dr.readInt32()
    found = []
    for _d in range(dirCount):
        dirName = dr.readL32VString()
        fileCount = dr.readInt32()
        for _f in range(fileCount):
            leaf = dr.readL32VString()
            loc = dr.readInt32()
            if loc < 0: raise Exception('negative pak entry')
            path = dirName + leaf
            if path.startswith('/'): path = path[1:]
            offset, uSize, size, cmi, blocks, enc = decode(encoded, loc)
            headerSize = 53 + (4 + 16 * blocks if cmi != 0 else 0)
            method = methods[cmi - 1] if 0 < cmi <= len(methods) and methods[cmi - 1] else None
            found.append(FObjectExport(path, MathX.fit(offset + headerSize), MathX.fit(uSize), size, cmi, 1 if enc else 0, method))
    if len(found) != numEntries: raise Exception('pak index')
    return found

def decode(blob: bytes, loc: int):
    r = BinaryReader(BytesIO(blob[loc:]))
    flags = r.readUInt32()
    if (flags & 0x3F) == 0x3F: r.readUInt32()
    offset = r.readUInt32() if flags & 0x80000000 else r.readInt64()
    uSize = r.readUInt32() if flags & 0x40000000 else r.readInt64()
    cmi = (flags >> 23) & 0x3F
    size = uSize if cmi == 0 else (r.readUInt32() if flags & 0x20000000 else r.readInt64())
    blocks = (flags >> 6) & 0xFFFF
    enc = (flags >> 22) & 1
    if blocks > 0 and (blocks > 1 or enc): r.readBytes(blocks * 4)
    return offset, uSize, size, cmi, blocks, enc
