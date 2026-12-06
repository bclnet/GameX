from __future__ import annotations
from io import BytesIO
from openx.core import BinaryReader
from gamex import ArcBinaryT, BinaryArchive, FileSource

# Raw Mode 2/2352. The 2048 user bytes start at offset 24. ISO9660 names are stored without the ;version.
# FileSource.offset is the logical block, and readData copies each sector's user bytes.

#region Binary_Car

# Binary_Car
class Binary_Car(ArcBinaryT):
    Sector = 2352
    User = 2048
    UserAt = 24

    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        length = r.length
        if length < 16 * self.Sector + self.UserAt + self.User: raise Exception('Binary_Car: no sample')
        r.seek(0)
        head = r.readBytes(16)
        if len(head) != 16 or head[0] != 0 or head[1] != 0xFF or head[15] != 2: raise Exception(f'Binary_Car: unknown magic {int.from_bytes(head[0:4], "little"):08X}')
        pvd = self.userOf(r, length, 16)
        if pvd[1:6] != b'CD001': raise Exception(f'Binary_Car: unknown magic {int.from_bytes(pvd[1:5], "little"):08X}')
        if int.from_bytes(pvd[128:130], 'little') != self.User: raise Exception(f'Binary_Car: unknown magic {int.from_bytes(pvd[128:132], "little"):08X}')
        files = []
        self.walk(r, length, int.from_bytes(pvd[158:162], 'little'), int.from_bytes(pvd[166:170], 'little'), '', files)
        source.files = files

    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        length = r.length
        lba = file.offset
        left = file.fileSize
        body = bytearray()
        while left > 0:
            user = self.userOf(r, length, lba)
            n = self.User if left > self.User else left
            body += user[:n]
            left -= n
            lba += 1
        return BytesIO(body)

    def walk(self, r: BinaryReader, length: int, lba: int, size: int, prefix: str, files: list) -> None:
        if size == 0: return
        data = self.extent(r, length, lba, size)
        i = 0
        while i < len(data):
            record = data[i]
            if record == 0:
                aligned = (i + 2047) & ~2047
                i = i + 2048 if aligned == i else aligned
                continue
            if i + record > len(data) or record < 33: break
            nameLen = data[i + 32]
            if i + 33 + nameLen > len(data): break
            flags = data[i + 25]
            extent = int.from_bytes(data[i + 2:i + 6], 'little')
            child = int.from_bytes(data[i + 10:i + 14], 'little')
            if nameLen == 1 and data[i + 33] in (0, 1):
                i += record
                continue
            name = self.nameOf(data, i + 33, nameLen)
            if name:
                path = prefix + name
                if flags & 2: self.walk(r, length, extent, child, path + '/', files)
                else: files.append(FileSource(path=path, offset=extent, fileSize=child))
            i += record

    def extent(self, r: BinaryReader, length: int, lba: int, size: int) -> bytearray:
        data = bytearray()
        at = lba
        while len(data) < size:
            user = self.userOf(r, length, at)
            data += user[:size - len(data)]
            at += 1
        return data

    def userOf(self, r: BinaryReader, length: int, lba: int) -> bytes:
        pos = lba * self.Sector + self.UserAt
        if lba < 0 or pos + self.User > length: raise Exception('Binary_Car: no sample')
        r.seek(pos)
        buf = r.readBytes(self.User)
        if len(buf) != self.User: raise Exception('Binary_Car: no sample')
        return buf

    @staticmethod
    def nameOf(rec, at: int, nameLen: int) -> str:
        n = 0
        while n < nameLen and rec[at + n] != ord(';'): n += 1
        while n > 0 and rec[at + n - 1] == ord(' '): n -= 1
        return bytes(rec[at:at + n]).decode('ascii', 'replace')

#endregion
