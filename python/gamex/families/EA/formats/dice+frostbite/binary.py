# Frostbite .toc and .sb. The smallest file opened is SWB Data/Win32/chunks0.sb (14 bytes):
# 82 0C 01 62 75 6E 64 6C 65 73 00 01 00 00. Every .sb in that install starts with 82
# and has 01 "bundles" 00 in the first 24 bytes. Every .toc starts 00 D1 CE 01 00 00 00 00.
# .cas has no shared magic and is not selected. The file list is not read.
from __future__ import annotations
from openx.core import BinaryReader
from gamex import ArcBinaryT, BinaryArchive, FileSource

#region Binary_DICE

# Binary_DICE
class Binary_DICE(ArcBinaryT):
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        if r.length < 4: raise Exception('Binary_DICE: unknown magic')
        r.seek(0)
        n = 24 if r.length > 24 else r.length
        head = bytes(r.readBytes(n))
        if self.toc(head) or self.sb(head): raise Exception('Binary_DICE')
        magic = int.from_bytes(head[:4], 'little')
        raise Exception(f'Binary_DICE: unknown magic {magic:08X}')

    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None):
        raise Exception('Binary_DICE')

    @staticmethod
    def toc(h: bytes) -> bool:
        return len(h) >= 8 and h[0] == 0x00 and h[1] == 0xD1 and h[2] == 0xCE and h[3] == 0x01 and h[4] == 0 and h[5] == 0 and h[6] == 0 and h[7] == 0

    @staticmethod
    def sb(h: bytes) -> bool:
        if len(h) < 12 or h[0] != 0x82: return False
        marker = b'\x01bundles\x00'
        for i in range(1, len(h) - 8):
            if h[i:i + 9] == marker: return True
        return False

#endregion
