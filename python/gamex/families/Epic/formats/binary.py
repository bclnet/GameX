from __future__ import annotations
from io import BytesIO
from openx.core import BinaryReader
from gamex import ArcBinaryT, FileSource
from gamex.families.Epic.formats.core.uPackage_r import decrypt

def _file(header, item) -> FileSource:
    name = item.objectName if isinstance(item.objectName, str) else str(item.objectName)
    if header is not None and header.R is not None: name = f'{header.getClassNameFor(item)}/{name}'
    return FileSource(
        path=name, offset=item.serialOffset, fileSize=item.serialSize,
        packedSize=item.packedSize, compressed=item.compressed, flags=item.flags, tag=item.method,
    )

# On-disk block: int64 start, int64 end, relative to the entry. The uint32 before the payload is the chunk size.
# A single block returns None so readData keeps the one-buffer decompress.
def _pakBlocks(r: BinaryReader, file: FileSource):
    if file.offset < 4 or file.fileSize <= 0 or file.packedSize <= 0: return None
    r.seek(file.offset - 4)
    cbs = r.readUInt32()
    if cbs <= 0: return None
    n = 1 if file.fileSize <= cbs else (file.fileSize + cbs - 1) // cbs
    if n <= 1 or n > 0xFFFF: return None
    headerSize = 53 + 4 + 16 * n
    if file.offset < headerSize: return None
    r.seek(file.offset - headerSize)
    r.readInt64()
    hSize = r.readInt64()
    hUSize = r.readInt64()
    hCmi = r.readUInt32()
    r.readBytes(20)
    count = r.readInt32()
    if hSize != file.packedSize or hUSize != file.fileSize or hCmi != file.compressed or count != n: return None
    blocks = []
    prev = headerSize
    remain = file.fileSize
    for _ in range(n):
        a = r.readInt64()
        b = r.readInt64()
        if a != prev or b <= a: return None
        start = a - headerSize
        end = b - headerSize
        if start < 0 or end > file.packedSize: return None
        chunk = cbs if remain > cbs else remain
        blocks.append((start, end - start, chunk))
        prev = b
        remain -= chunk
    if prev != headerSize + file.packedSize or remain != 0: return None
    return blocks

#region Binary_Pck

# Binary_Pck
class Binary_Pck(ArcBinaryT):
    def read(self, source, r: BinaryReader, tag: object = None) -> None:
        if r is None:
            source.files = []
            raise Exception("UPackage isn't ported")
        key = None if source.game is None else getattr(source.game, 'key', None)
        if not key:
            from gamex.families.Epic.formats.core.uPackage_r import tryReadPak
            exports = tryReadPak(source.game, r)
            if exports is not None:
                source.files = [_file(None, item) for item in exports]
                return
            r.seek(0)
        from gamex.families.Epic.formats.core.uPackage import UPackage
        header = UPackage(r, source.binPath, source.game)
        if not header.exports:
            source.files = []
            return
        source.files = [_file(header, item) for item in header.exports]

    def readData(self, source, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        if isinstance(file.tag, BinaryReader):
            file.tag.seek(file.offset)
            return BytesIO(file.tag.readBytes(file.fileSize))
        r.seek(file.offset)
        data = bytes(r.readBytes(file.packedSize))
        if file.flags & 1: data = decrypt(source.game, data)
        method = file.tag if isinstance(file.tag, str) and file.tag else None
        if method is None:
            if file.compressed: raise NotImplementedError()
            return BytesIO(data)
        blocks = _pakBlocks(r, file) if method in ('Zlib', 'Oodle') else None
        if blocks:
            out = bytearray(int(file.fileSize))
            pos = 0
            if method == 'Zlib':
                import zlib
            else:
                from gamex.families.Uncore.formats.compression import decompressOodle
            for start, length, chunk in blocks:
                sl = data[start:start + length]
                if method == 'Zlib':
                    raw = zlib.decompress(sl)
                    if len(raw) != chunk: raise Exception('pak block')
                    out[pos:pos + chunk] = raw
                else:
                    part = bytearray(chunk)
                    if decompressOodle(sl, part) != chunk: raise Exception('pak block')
                    out[pos:pos + chunk] = part
                pos += chunk
            return BytesIO(out)
        if method == 'Zlib':
            import zlib
            return BytesIO(zlib.decompress(data))
        if method == 'Oodle':
            from gamex.families.Uncore.formats.compression import decompressOodle
            output = bytearray(int(file.fileSize))
            decompressOodle(data, output)
            return BytesIO(output)
        raise NotImplementedError(method)

    def writeData(self, source, w, file: FileSource, data, option: object = None) -> None:
        raise NotImplementedError()

#endregion
