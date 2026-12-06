from __future__ import annotations
import os
from io import BytesIO
from openx.core import BinaryReader
from gamex import ArcBinaryT, FileSource
from gamex.families.Uncore.formats.compression import decompressZlib
from gamex.families.EA.formats.binary_bioware import _ascii

def _bifPath(binPath: str, rel: str) -> str:
    dir_ = os.path.dirname(binPath or '')
    full = os.path.abspath(os.path.normpath(os.path.join(dir_, rel)))
    if os.path.isfile(full): return full
    parent = os.path.dirname(dir_)
    folder = os.path.basename(dir_)
    slash = rel.replace('\\', '/')
    if parent and folder and slash.lower().startswith(folder.lower() + '/'):
        return os.path.abspath(os.path.normpath(os.path.join(parent, rel)))
    return full

def _slice(data, offset, size) -> bytes:
    o = int(offset); n = int(size)
    if o < 0 or n < 0 or o + n > len(data): raise Exception('Offset and length were out of bounds.')
    return bytes(data[o:o + n])

# BIFC V1.0. Cap the copy at the stated uncompressed size.

def _inflateBifc(r: BinaryReader) -> bytes:
    version = r.readUInt32()
    if version != 0x302E3156: raise Exception('BAD MAGIC')
    uncompressed = r.readUInt32()
    if uncompressed > 0x7FFFFFFF: raise Exception('zlib')
    output = bytearray()
    while len(output) < uncompressed:
        declen = r.readUInt32()
        complen = r.readUInt32()
        if declen == 0 or complen == 0 or declen > 0x7FFFFFFF or complen > 0x7FFFFFFF: raise Exception('zlib')
        chunk = decompressZlib(r, complen, declen)
        if len(chunk) < declen: raise Exception('zlib')
        take = declen if len(output) + declen <= uncompressed else uncompressed - len(output)
        output += chunk[:take]
    return bytes(output)

#region Binary_Key

# Infinity Engine chitin.key. 8-byte resref. Low 14 bits are the file index.
# Bits 19-14 name a tileset row in the bif table. Bits 31-20 are the bif index.
class Binary_Key(ArcBinaryT):
    KEY_MAGIC = 0x2059454B
    KEY_VERSION = 0x20203156
    BIFF_MAGIC = 0x46464942
    BIFF_VERSION = 0x20203156
    BIFC_MAGIC = 0x43464942
    BIFC_VERSION = 0x302E3156
    EXTS = {
        0x0001: '.bmp', 0x0002: '.mve', 0x0004: '.wav', 0x0005: '.wfx', 0x0006: '.plt',
        0x03e8: '.bam', 0x03e9: '.wed', 0x03ea: '.chu', 0x03eb: '.tis', 0x03ec: '.mos',
        0x03ed: '.itm', 0x03ee: '.spl', 0x03ef: '.bcs', 0x03f0: '.ids', 0x03f1: '.cre',
        0x03f2: '.are', 0x03f3: '.dlg', 0x03f4: '.2da', 0x03f5: '.gam', 0x03f6: '.sto',
        0x03f7: '.wmp', 0x03f8: '.eff', 0x03f9: '.bs', 0x03fa: '.chr', 0x03fb: '.vvc',
        0x03fc: '.vef', 0x03fd: '.pro', 0x03fe: '.bio', 0x03ff: '.wbm', 0x0400: '.fnt',
        0x0402: '.gui', 0x0403: '.sql', 0x0404: '.pvrz', 0x0405: '.glsl', 0x0406: '.tot',
        0x0407: '.toh', 0x0408: '.menu', 0x0409: '.lua', 0x040a: '.ttf', 0x040b: '.png',
        0x044c: '.bah', 0x0802: '.ini', 0x0803: '.src', 0x0804: '.maze',
    }

    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        files = []
        magic = r.readUInt32()
        source.magic = magic
        if magic == self.KEY_MAGIC: self.readKey(source, r, files)
        elif magic == self.BIFF_MAGIC: self.readBiff(source, r, files, None, None, None, None, True)
        elif magic == self.BIFC_MAGIC: self.readBifc(source, r, files, None, None, None, None, True)
        else: raise Exception(f'Unknown File Type {magic}')
        source.files = files

    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        if isinstance(file.tag, str): return self.readPath(source, file.tag, file.offset, file.fileSize)
        if isinstance(source.tag, (bytes, bytearray)): return BytesIO(_slice(source.tag, file.offset, file.fileSize))
        if source.magic == self.BIFC_MAGIC:
            r.seek(0)
            magic = r.readUInt32()
            if magic != self.BIFC_MAGIC: raise Exception(f'Unknown File Type {magic}')
            return BytesIO(_slice(_inflateBifc(r), file.offset, file.fileSize))
        r.seek(file.offset)
        return BytesIO(r.readBytes(file.fileSize))

    def ext(self, resType: int) -> str: return self.EXTS.get(resType, '')

    def readKey(self, source: BinaryArchive, r: BinaryReader, files: list) -> None:
        version = r.readUInt32()
        if version != self.KEY_VERSION: raise Exception('BAD MAGIC')
        source.version = version
        bifCount = r.readUInt32()
        resourceCount = r.readUInt32()
        bifOffset = r.readUInt32()
        resourceOffset = r.readUInt32()

        raw = []
        r.seek(bifOffset)
        for _ in range(bifCount):
            r.readUInt32()
            nameOfs = r.readUInt32()
            nameLen = r.readUInt16()
            r.readUInt16()
            raw.append((nameOfs, nameLen))
        bifs = [self.readName(r, nameOfs, nameLen) for nameOfs, nameLen in raw]

        byBif = {}
        byTile = {}
        r.seek(resourceOffset)
        for _ in range(resourceCount):
            resref = _ascii(r.readBytes(8), True, True)
            resType = r.readUInt16()
            locator = r.readUInt32()
            tile = (locator >> 14) & 0x3F
            bif = (locator >> 20) & 0xFFF
            table = byTile if tile != 0 else byBif
            index = tile if tile != 0 else locator & 0x3FFF
            map_ = table.get(bif)
            if map_ is None: map_ = table[bif] = {}
            if index not in map_: map_[index] = (resref, resType)

        for i, rel in enumerate(bifs):
            located = self.locateBif(source, rel)
            if not located: continue
            stream, tag = located
            self.openBif(source, files, stream, tag, rel, byBif.get(i, {}), byTile.get(i, {}))

    # _bifPath keeps the NWN parent-folder bif. A relative binPath then opens through the archive VFS.
    def locateBif(self, source: BinaryArchive, rel: str):
        full = _bifPath(source.binPath, rel)
        if os.path.isfile(full): return open(full, 'rb'), full
        dir_ = os.path.dirname(source.binPath or '')
        joined = os.path.normpath(os.path.join(dir_, rel)).replace('\\', '/')
        vfx = source.vfx
        if vfx and vfx.fileExists(joined): return vfx.open(joined), joined
        return None

    def openBif(self, source, files, stream, tag, rel, map_, tiles) -> None:
        with BinaryReader(stream) as br:
            magic = br.readUInt32()
            if magic == self.BIFF_MAGIC: self.readBiff(source, br, files, rel, tag, map_, tiles, False)
            elif magic == self.BIFC_MAGIC: self.readBifc(source, br, files, rel, tag, map_, tiles, False)
            else: raise Exception(f'Unknown File Type {magic}')

    def readBifc(self, source, r, files, rel, tagPath, map_, tiles, setVersion: bool) -> None:
        inflated = _inflateBifc(r)
        if setVersion and not isinstance(source.tag, dict): source.tag = inflated
        with BinaryReader(BytesIO(inflated)) as inner:
            magic = inner.readUInt32()
            if magic != self.BIFF_MAGIC: raise Exception(f'Unknown File Type {magic}')
            self.readBiff(source, inner, files, rel, tagPath, map_, tiles, setVersion)

    def readBiff(self, source, r, files, rel, tagPath, map_, tiles, setVersion: bool) -> None:
        version = r.readUInt32()
        if version != self.BIFF_VERSION: raise Exception('BAD MAGIC')
        if setVersion: source.version = version
        fileCount = r.readUInt32()
        tilesetCount = r.readUInt32()
        fileTableOffset = r.readUInt32()
        r.seek(fileTableOffset)
        for i in range(fileCount):
            locator = r.readUInt32()
            offset = r.readUInt32()
            size = r.readUInt32()
            resType = r.readUInt16()
            r.readUInt16()
            if map_ is not None:
                res = map_.get(locator & 0x3FFF)
                if res is None: continue
                resref, resType = res
                files.append(FileSource(path=f'{rel}/{resref}{self.ext(resType)}', offset=offset, fileSize=size, tag=tagPath))
            else: files.append(FileSource(path=f'{i:04d}{self.ext(resType)}', offset=offset, fileSize=size))
        # IESDP tileset rows sit after the file table. Bits 14-19 name the row. The payload is tileCount records of tileSize bytes.
        for i in range(tilesetCount):
            locator = r.readUInt32()
            offset = r.readUInt32()
            tileCount = r.readUInt32()
            tileSize = r.readUInt32()
            resType = r.readUInt16()
            r.readUInt16()
            size = tileCount * tileSize
            if tiles is not None:
                res = tiles.get((locator >> 14) & 0x3F)
                if res is None: continue
                resref, resType = res
                files.append(FileSource(path=f'{rel}/{resref}{self.ext(resType)}', offset=offset, fileSize=size, tag=tagPath))
            else: files.append(FileSource(path=f'{i:04d}{self.ext(resType)}', offset=offset, fileSize=size))

    def readPath(self, source: BinaryArchive, path: str, offset: int, size: int) -> BytesIO:
        stream = open(path, 'rb') if os.path.isfile(path) else source.vfx.open(path) if source.vfx and source.vfx.fileExists(path) else None
        if stream is None: raise Exception(path)
        with BinaryReader(stream) as br:
            magic = br.readUInt32()
            if magic == self.BIFC_MAGIC: return BytesIO(_slice(_inflateBifc(br), offset, size))
            br.seek(offset)
            return BytesIO(br.readBytes(size))

    def readName(self, r: BinaryReader, offset: int, length: int) -> str:
        if length <= 0: return ''
        r.seek(offset)
        return _ascii(r.readBytes(length), True, False).replace('\\', '/')

#endregion
