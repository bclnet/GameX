from __future__ import annotations
import struct
from io import BytesIO
from openx.core import BinaryReader
from gamex import ArcBinaryT, BinaryArchive, FileSource

# RPF7. The table of contents starts at byte 16 and is entries * 16 plus the name bytes.
# encryption 0x4E45504F is OPEN, 0x0FFFFFF9 is AES, and 0x0FEFFFFF is NG.
# The retail archives are NG. The table is not read.

#region Binary_Rpf

class Binary_Rpf(ArcBinaryT):
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        if r.length < 16: raise Exception('Binary_Rpf: bad magic')
        data = bytes(r.readBytes(16))
        if len(data) < 16: raise Exception('Binary_Rpf: bad magic')
        magic, entries, names, encryption = struct.unpack_from('<IIII', data)
        if magic != 0x52504637: raise Exception('Binary_Rpf: bad magic')
        toc = 16 + entries * 16 + names
        if entries > 2147483647 or toc > r.length: raise Exception('Binary_Rpf: short')
        source.magic = magic
        source.version = encryption
        source.params['entries'] = str(entries)
        source.params['names'] = str(names)
        source.files = []

    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        raise Exception('NotImplementedException')

#endregion
