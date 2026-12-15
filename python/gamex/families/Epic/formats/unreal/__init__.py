from __future__ import annotations
import os
from io import BytesIO
from openx.core import BinaryReader
from gamex import FileSource, IHaveMetaInfo, MetaContent, MetaInfo
from gamex.families.Epic.formats.core.uPackage import UPackage

# UE4 legacy summary, from the start of the file: tag, version, then the same fields serializeSummary4 reads up through the header size.
def _headerSizeEqualsLength(r) -> bool:
    length = r.length
    if not isinstance(length, int) or length < 24 or length >= (1 << 31): return False
    try:
        r.seek(0)
        r.readUInt32()
        version = r.readUInt32()
        if (version & 0xFFFFF000) != 0xFFFFF000: return False
        r.readInt32(); r.readInt32(); r.readInt32()
        custom = r.readInt32()
        if custom < 0 or custom > 4096: return False
        if r.tell() + custom * 20 + 4 > length: return False
        r.skip(custom * 20)
        return r.readInt32() == length
    finally:
        r.seek(0)

def _readUexp(s, f):
    path = '' if f is None or not f.path else f.path.replace('\\', '/')
    dot = path.rfind('.')
    files = getattr(s, 'filesByPath', None)
    if dot <= 0 or not files: return None
    ext = path[dot:].lower()
    if ext != '.uasset' and ext != '.umap': return None
    group = files.get((path[:dot] + '.uexp').lower())
    if not group: return None
    data = s.readData(group[0])
    if data is None: return None
    if isinstance(data, (bytes, bytearray)): return bytes(data)
    if hasattr(data, 'getvalue'): return data.getvalue()
    if hasattr(data, 'seek'): data.seek(0)
    return data.read()

def _joinUexp(r, f, s):
    if not _headerSizeEqualsLength(r): return r
    extra = _readUexp(s, f)
    if extra is None: return r
    r.seek(0)
    head = bytes(r.readBytes(r.length))
    return BinaryReader(BytesIO(head + extra))

# Binary_UAsset. Name and export tables are read. A tagged property header is read when the span is inside the reader, including a sibling .uexp appended when the header size equals the .uasset length. Payloads are not decoded.
class Binary_UAsset(IHaveMetaInfo):
    @staticmethod
    async def factory(r, f: FileSource, s): return Binary_UAsset(UPackage(_joinUexp(r, f, s), f.path, s.game).describe())

    def __init__(self, message: str):
        self.message = message

    def getInfoNodes(self, resource=None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Text', name = os.path.basename(file.path), value = self.message))
        ]

# Binary_UBulk. A .uexp, .ubulk, .uptnl, or .ufont companion. The bytes are not a package.
class Binary_UBulk(IHaveMetaInfo):
    @staticmethod
    async def factory(r, f: FileSource, s): return Binary_UBulk(f.fileSize)

    def __init__(self, size):
        self.message = f'Unreal bulk\nbytes: {size}'

    def getInfoNodes(self, resource=None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Text', name = os.path.basename(file.path), value = self.message))
        ]
