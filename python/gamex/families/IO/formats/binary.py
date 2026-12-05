# Glacier 2 header library. Magic BILH. A chunk names a resource id.
# The body is runtime/{folder}/{md5}.ext and is not read while listing.
from __future__ import annotations
import hashlib, os
from openx.core import BinaryReader
from gamex import ArcBinaryT, BinaryArchive, FileSource

#region Binary_IO

# Binary_IO
class Binary_IO(ArcBinaryT):
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        source.files = self._load(source, r)

    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None):
        path = file.tag
        if not path: raise FileNotFoundError('Binary_IO: missing')
        if os.path.isfile(path): return open(path, 'rb')
        vfx = getattr(source, 'vfx', None)
        opened = vfx.open(path, None) if vfx is not None else None
        if opened is None: raise FileNotFoundError(f'Binary_IO: {path}')
        return opened

    def _load(self, source: BinaryArchive, r: BinaryReader) -> list:
        length = r.length
        if length < 4: raise Exception('Binary_IO: bad magic')
        r.seek(0)
        magic = bytes(r.readBytes(4))
        if magic != b'BILH':
            raise Exception('Binary_IO: bad magic' if len(magic) < 4 else f'Binary_IO: bad magic {int.from_bytes(magic, "little"):08X}')
        if length < 24: raise Exception('Binary_IO: bad magic')
        refSize = r.readUInt32()
        r.readUInt32(); r.readUInt32(); r.readUInt32(); r.readUInt32()
        if refSize > length: raise Exception('Binary_IO: bad magic')
        table = 24 + refSize + 0x30
        if table + 4 > length: raise Exception('Binary_IO: bad magic')
        r.seek(table)
        count = r.readInt32()
        if count < 0: raise Exception('Binary_IO: bad magic')
        rows = table + 4
        if rows + count * 0x50 > length: raise Exception('Binary_IO: bad magic')
        root = self._runtime(source.binPath)
        files = []
        for i in range(count):
            r.seek(rows + i * 0x50 + 4)
            pos = r.tell()
            at = pos + r.readUInt32()
            if at < 4 or at > length: raise Exception('Binary_IO: bad magic')
            r.seek(at - 4)
            ln = r.readInt32()
            if ln < 1: raise Exception('Binary_IO: bad magic')
            n = ln - 1
            if at + n > length: raise Exception('Binary_IO: bad magic')
            name = bytes(r.readBytes(n)).decode('ascii')
            if len(name) != n: raise Exception('Binary_IO: bad magic')
            body = self._body(root, source.binPath, name)
            size = os.path.getsize(body) if os.path.isfile(body) else 0
            files.append(FileSource(id=i, path=name, fileSize=size, packedSize=size, tag=body))
        return files

    @staticmethod
    def _runtime(binPath: str) -> str:
        d = os.path.dirname(binPath or '')
        while d:
            if os.path.basename(d).lower() == 'runtime': return d
            parent = os.path.dirname(d)
            if parent == d: break
            d = parent
        return os.path.dirname(binPath or '')

    @staticmethod
    def _body(runtime: str, binPath: str, name: str) -> str:
        id = name.lower()
        dot = id.rfind('.')
        colon = id.find(':')
        if dot < 0 or colon < 0: return os.path.join(os.path.dirname(binPath or ''), name)
        ext = id[dot + 1:]
        q = id.find('?')
        bracket = id.find(']')
        folder = id[colon + 1:q] if q >= 0 and colon < q else id[colon + 1:bracket] if bracket > colon else ''
        stem = id[:dot + 1]
        rel = folder.lstrip('/').replace('/', os.sep)
        return os.path.join(runtime, rel, Binary_IO._md5(stem) + '.' + ext)

    @staticmethod
    def _md5(text: str) -> str:
        return hashlib.md5(text.encode('ascii')).hexdigest().upper()

#endregion
