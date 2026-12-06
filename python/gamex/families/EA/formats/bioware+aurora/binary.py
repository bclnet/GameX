from __future__ import annotations
import os
from io import BytesIO
from openx.core import BinaryReader
from gamex import ArcBinaryT, FileSource
import importlib
from gamex.families.EA.formats.binary_bioware import _ascii
_inf = importlib.import_module("gamex.families.EA.formats.bioware+infinity.binary")
_bifPath, _inflateBifc, _slice = _inf._bifPath, _inf._inflateBifc, _inf._slice

#region Binary_Aurora

# NWN / KotOR / Jade KEY+BIF. 16-byte resref. Index is the low 20 bits.
# Bif index is bits 31-20. Fixed (tileset) BIFF rows are not read.
class Binary_Aurora(ArcBinaryT):
    KEY_MAGIC = 0x2059454B
    KEY_VERSION = 0x20203156
    BIFF_MAGIC = 0x46464942
    BIFF_VERSION = 0x20203156
    BIFC_MAGIC = 0x43464942
    BIFC_VERSION = 0x302E3156
    EXTS = {
        0x0000: '.res', 0x0001: '.bmp', 0x0002: '.mve', 0x0003: '.tga', 0x0004: '.wav',
        0x0006: '.plt', 0x0007: '.ini', 0x0008: '.mp3', 0x0009: '.mpg', 0x000A: '.txt', 0x000B: '.xml',
        0x07D0: '.plh', 0x07D1: '.tex', 0x07D2: '.mdl', 0x07D3: '.thg',
        0x07D5: '.fnt',
        0x07D7: '.lua', 0x07D8: '.slt', 0x07D9: '.nss', 0x07DA: '.ncs', 0x07DB: '.mod', 0x07DC: '.are',
        0x07DD: '.set', 0x07DE: '.ifo', 0x07DF: '.bic', 0x07E0: '.wok', 0x07E1: '.2da', 0x07E2: '.tlk',
        0x07E6: '.txi', 0x07E7: '.git', 0x07E8: '.bti', 0x07E9: '.uti', 0x07EA: '.btc', 0x07EB: '.utc',
        0x07ED: '.dlg', 0x07EE: '.itp', 0x07EF: '.btt', 0x07F0: '.utt', 0x07F1: '.dds', 0x07F2: '.bts',
        0x07F3: '.uts', 0x07F4: '.ltr', 0x07F5: '.gff', 0x07F6: '.fac', 0x07F7: '.bte', 0x07F8: '.ute',
        0x07F9: '.btd', 0x07FA: '.utd', 0x07FB: '.btp', 0x07FC: '.utp', 0x07FD: '.dft', 0x07FE: '.gic',
        0x07FF: '.gui', 0x0800: '.css', 0x0801: '.ccs', 0x0802: '.btm', 0x0803: '.utm', 0x0804: '.dwk',
        0x0805: '.pwk', 0x0806: '.btg',
        0x0808: '.jrl', 0x0809: '.sav', 0x080A: '.utw', 0x080B: '.4pc', 0x080C: '.ssf',
        0x080F: '.bik', 0x0810: '.ndb', 0x0811: '.ptm', 0x0812: '.ptt', 0x0813: '.ncm', 0x0814: '.mfx',
        0x0815: '.mat', 0x0816: '.mdb', 0x0817: '.say', 0x0818: '.ttf', 0x0819: '.ttc', 0x081A: '.cut',
        0x081B: '.ka', 0x081C: '.jpg', 0x081D: '.ico', 0x081E: '.ogg', 0x081F: '.spt', 0x0820: '.spw',
        0x0821: '.wfx', 0x0822: '.ugm', 0x0823: '.qdb', 0x0824: '.qst', 0x0825: '.npc', 0x0826: '.spn',
        0x0827: '.utx', 0x0828: '.mmd', 0x0829: '.smm', 0x082A: '.uta', 0x082B: '.mde', 0x082C: '.mdv',
        0x082D: '.mda', 0x082E: '.mba', 0x082F: '.oct', 0x0830: '.bfx', 0x0831: '.pdb',
        0x0832: '.TheWitcherSave', 0x0833: '.pvs', 0x0834: '.cfx', 0x0835: '.luc',
        0x0837: '.prb', 0x0838: '.cam', 0x0839: '.vds', 0x083A: '.bin', 0x083B: '.wob', 0x083C: '.api',
        0x083D: '.properties', 0x083E: '.png',
        0x270B: '.big', 0x270D: '.erf', 0x270E: '.bif', 0x270F: '.key',
    }

    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        files = []
        magic = r.readUInt32()
        source.magic = magic
        if magic == self.KEY_MAGIC: self.readKey(source, r, files)
        elif magic == self.BIFF_MAGIC: self.readBiff(source, r, files, None, None, None, True)
        elif magic == self.BIFC_MAGIC: self.readBifc(source, r, files, None, None, None, True)
        else: raise Exception(f'Unknown File Type {magic:08X}')
        source.files = files

    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        if isinstance(file.tag, str): return self.readPath(file.tag, file.offset, file.fileSize)
        if isinstance(source.tag, (bytes, bytearray)): return BytesIO(_slice(source.tag, file.offset, file.fileSize))
        if source.magic == self.BIFC_MAGIC:
            r.seek(0)
            magic = r.readUInt32()
            if magic != self.BIFC_MAGIC: raise Exception(f'Unknown File Type {magic:08X}')
            return BytesIO(_slice(_inflateBifc(r), file.offset, file.fileSize))
        r.seek(file.offset)
        return BytesIO(r.readBytes(file.fileSize))

    def ext(self, resType: int) -> str: return self.EXTS.get(resType, '')

    def readKey(self, source: BinaryArchive, r: BinaryReader, files: list) -> None:
        version = r.readUInt32()
        if version != self.KEY_VERSION: raise Exception('BAD MAGIC')
        source.version = version
        bifCount = r.readUInt32()
        keyCount = r.readUInt32()
        filesOffset = r.readUInt32()
        keysOffset = r.readUInt32()
        r.readUInt32(); r.readUInt32(); r.readBytes(32)

        raw = []
        r.seek(filesOffset)
        for _ in range(bifCount):
            r.readUInt32()
            nameOfs = r.readUInt32()
            nameLen = r.readUInt16()
            r.readUInt16()
            raw.append((nameOfs, nameLen))
        bifs = [self.readName(r, nameOfs, nameLen) for nameOfs, nameLen in raw]

        byBif = {}
        r.seek(keysOffset)
        for _ in range(keyCount):
            resref = _ascii(r.readBytes(16), True, True)
            resType = r.readUInt16()
            id_ = r.readUInt32()
            bif = (id_ >> 20) & 0xFFF
            index = id_ & 0xFFFFF
            map_ = byBif.get(bif)
            if map_ is None: map_ = byBif[bif] = {}
            if index not in map_: map_[index] = (resref, resType)

        for i, rel in enumerate(bifs):
            full = _bifPath(source.binPath, rel)
            if not os.path.isfile(full): continue
            self.openBif(source, files, full, rel, byBif.get(i, {}))

    def openBif(self, source, files, full, rel, map_) -> None:
        with BinaryReader(open(full, 'rb')) as br:
            magic = br.readUInt32()
            if magic == self.BIFF_MAGIC: self.readBiff(source, br, files, rel, full, map_, False)
            elif magic == self.BIFC_MAGIC: self.readBifc(source, br, files, rel, full, map_, False)
            else: raise Exception(f'Unknown File Type {magic:08X}')

    def readBifc(self, source, r, files, rel, tagPath, map_, setVersion: bool) -> None:
        inflated = _inflateBifc(r)
        if setVersion and not isinstance(source.tag, dict): source.tag = inflated
        with BinaryReader(BytesIO(inflated)) as inner:
            magic = inner.readUInt32()
            if magic != self.BIFF_MAGIC: raise Exception(f'Unknown File Type {magic:08X}')
            self.readBiff(source, inner, files, rel, tagPath, map_, setVersion)

    def readBiff(self, source, r, files, rel, tagPath, map_, setVersion: bool) -> None:
        version = r.readUInt32()
        if version != self.BIFF_VERSION: raise Exception('BAD MAGIC')
        if setVersion: source.version = version
        fileCount = r.readUInt32()
        r.readUInt32()
        fileTableOffset = r.readUInt32()
        r.seek(fileTableOffset)
        for i in range(fileCount):
            fileId = r.readUInt32()
            offset = r.readUInt32()
            size = r.readUInt32()
            resType = r.readUInt32()
            if map_ is not None:
                res = map_.get(fileId & 0xFFFFF)
                if res is None: continue
                resref, resType = res
                files.append(FileSource(path=f'{rel}/{resref}{self.ext(resType)}', offset=offset, fileSize=size, tag=tagPath))
            else: files.append(FileSource(path=f'{i:04d}{self.ext(resType)}', offset=offset, fileSize=size))

    def readPath(self, path: str, offset: int, size: int) -> BytesIO:
        with BinaryReader(open(path, 'rb')) as br:
            magic = br.readUInt32()
            if magic == self.BIFC_MAGIC: return BytesIO(_slice(_inflateBifc(br), offset, size))
            br.seek(offset)
            return BytesIO(br.readBytes(size))

    def readName(self, r: BinaryReader, offset: int, length: int) -> str:
        if length <= 0: return ''
        r.seek(offset)
        return _ascii(r.readBytes(length), True, False).replace('\\', '/')

#endregion
