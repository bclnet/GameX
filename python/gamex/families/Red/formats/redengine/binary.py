from __future__ import annotations
import os
import struct
from io import BytesIO
from openx.core import BinaryReader
from openx.gfx import DDS_HEADER, DDSD, DDSCAPS, DDSCAPS2, DDPF, FourCC
from gamex import ArcBinaryT, BinaryArchive, FileSource
from gamex.families.Uncore.formats.compression import decompressDoboz, decompressLz4, decompressLzf, decompressOodle, decompressSnappy, decompressZlib, decompressZlib2

# https://witcher.fandom.com/wiki/File_format
# https://witcher.fandom.com/wiki/Extracting_the_original_files
# https://witcher.fandom.com/wiki/Extracting_The_Witcher_2_files
# https://github.com/JLouis-B/RedTools
# https://github.com/yole/Gibbed.RED
# https://forums.cdprojektred.com/index.php?threads/tw2-tw3-redkit-tool-3d-models-converter.1043/page-2

def _fixedAString(data) -> str:
    raw = bytes(data)
    n = len(raw)
    while n > 0 and raw[n - 1] == 0: n -= 1
    return ''.join(chr(c) if c < 128 else '?' for c in raw[:n])

def _u64(v: int) -> int: return v & 0xFFFFFFFFFFFFFFFF

def _exists(source: BinaryArchive, path: str) -> bool:
    p = path.replace('\\', '/')
    if source.vfx is not None and source.vfx.fileExists(p): return True
    return os.path.isfile(path)

def _cp77Hashes() -> dict[int, str]:
    if _cp77Hashes.cache is not None: return _cp77Hashes.cache
    hashes: dict[int, str] = {}
    try:
        from zipfile import ZipFile
        from importlib import resources
        with resources.files('gamex.resources.Red').joinpath('CP77.zip').open('rb') as f:
            with ZipFile(f, 'r') as arc:
                text = arc.read('CP77/hashes.csv').decode('utf-8')
        for i, line in enumerate(text.splitlines()):
            if i == 0 or not line: continue
            name, hash_ = line.rsplit(',', 1)
            hashes[int(hash_)] = name
    except Exception:
        hashes = {}
    _cp77Hashes.cache = hashes
    return hashes
_cp77Hashes.cache = None

def _flag(v) -> int: return int(v) if not isinstance(v, int) else v

def _writeDdsHeader(s: BytesIO, dwFlags, dwHeight, dwWidth, dwPitchOrLinearSize, dwDepth, dwMipMapCount, ddspfFlags, ddspfFourCC, ddspfRGBBitCount, ddspfR, ddspfG, ddspfB, ddspfA, dwCaps, dwCaps2) -> None:
    s.write(struct.pack('<I', DDS_HEADER.MAGIC))
    s.write(struct.pack('<7I', 124, _flag(dwFlags), dwHeight, dwWidth, dwPitchOrLinearSize, dwDepth, dwMipMapCount))
    s.write(b'\x00' * 44)
    s.write(struct.pack('<8I', 32, _flag(ddspfFlags), _flag(ddspfFourCC), ddspfRGBBitCount, ddspfR, ddspfG, ddspfB, ddspfA))
    s.write(struct.pack('<5I', _flag(dwCaps), _flag(dwCaps2), 0, 0, 0))

#region Binary_Red

# Binary_Red
class Binary_Red(ArcBinaryT):
    # Headers : KEY/BIF (Witcher)
    #region Headers : KEY/BIF

    # https://witcher.fandom.com/wiki/KEY_BIF_V1.1_format

    KEY_MAGIC = 0x2059454b
    KEY_VERSION = 0x312e3156

    BIFF_MAGIC = 0x46464942
    BIFF_VERSION = 0x312e3156

    class KEY_Header:
        _struct = ('<8i32s', 64)
        def __init__(self, t):
            (self.version,            # Version ("V1.1")
            self.numFiles,            # Number of entries in FILETABLE
            self.numKeys,             # Number of entries in KEYTABLE.
            self.notUsed01,           # Not used
            self.filesOffset,         # Offset to FILETABLE (0x440000).
            self.keysOffset,          # Offset to KEYTABLE.
            self.buildYear,           # Build year (less 1900).
            self.buildDay,            # Build day
            self.notUsed02) = t       # Not used

    class KEY_HeaderFile:
        _struct = ('<3i', 12)
        def __init__(self, t):
            (self.fileSize,           # BIF Filesize
            self.fileNameOffset,      # Offset To BIF name
            self.fileNameSize) = t    # Size of BIF name

    class KEY_HeaderKey:
        _struct = ('<16sH2I', 26)
        def __init__(self, t):
            (self.name,               # Null-padded string Resource Name (sans extension).
            self.resourceType,        # Resource Type
            self.resourceId,          # Resource ID
            self.flags) = t           # Flags (BIF index is in this value, (flags & 0xFFF00000) >> 20). The rest appears to define 'fixed' index.
        def id(self) -> int: return (self.flags & 0xFFF00000) >> 20  # BIF index

    class BIFF_Header:
        _struct = ('<4I', 16)
        def __init__(self, t):
            (self.version,            # Version ("V1.1")
            self.numFiles,            # Resource Count
            self.notUsed01,           # Not used
            self.filesOffset) = t     # Offset to RESOURCETABLE (0x14000000).

    class BIFF_HeaderFile:
        _struct = ('<4I2H', 20)
        def __init__(self, t):
            (self.fileId,             # File ID
            self.flags,               # Flags (BIF index is now in this value, (flags & 0xFFF00000) >> 20). The rest appears to define 'fixed' index.
            self.fileOffset,          # Offset to File Data.
            self.fileSize,            # Size of File Data.
            self.fileType,            # File Type
            self.notUsed01) = t       # Not used
        def id(self) -> int: return (self.flags & 0xFFF00000) >> 20  # BIF index

    BIFF_FileTypes = {
        0x0000: 'res', # Misc. GFF resources
        0x0001: 'bmp', # Microsoft Windows Bitmap
        0x0002: 'mve',
        0x0003: 'tga', # Targa Graphics Format
        0x0004: 'wav', # Wave

        0x0006: 'plt', # Bioware Packed Layer Texture
        0x0007: 'ini', # Windows INI
        0x0008: 'mp3', # MP3
        0x0009: 'mpg', # MPEG
        0x000A: 'txt', # Text file
        0x000B: 'xml',

        0x07D0: 'plh',
        0x07D1: 'tex',
        0x07D2: 'mdl', # Model
        0x07D3: 'thg',

        0x07D5: 'fnt', # Font

        0x07D7: 'lua', # Lua script source code
        0x07D8: 'slt',
        0x07D9: 'nss', # NWScript source code
        0x07DA: 'ncs', # NWScript bytecode
        0x07DB: 'mod', # Module
        0x07DC: 'are', # Area (GFF)
        0x07DD: 'set', # Tileset (unused in KOTOR?)
        0x07DE: 'ifo', # Module information
        0x07DF: 'bic', # Character sheet (unused)
        0x07E0: 'wok', # Walk-mesh
        0x07E1: '2da', # 2-dimensional array
        0x07E2: 'tlk', # conversation file

        0x07E6: 'txi', # Texture information
        0x07E7: 'git', # Dynamic area information, game instance file, all area and objects that are scriptable
        0x07E8: 'bti',
        0x07E9: 'uti', # item blueprint
        0x07EA: 'btc',
        0x07EB: 'utc', # Creature blueprint

        0x07ED: 'dlg', # Dialogue
        0x07EE: 'itp', # tile blueprint pallet file
        0x07EF: 'btt',
        0x07F0: 'utt', # trigger blueprint
        0x07F1: 'dds', # compressed texture file
        0x07F2: 'bts',
        0x07F3: 'uts', # sound blueprint
        0x07F4: 'ltr', # letter combo probability info
        0x07F5: 'gff', # Generic File Format
        0x07F6: 'fac', # faction file
        0x07F7: 'bte',
        0x07F8: 'ute', # encounter blueprint
        0x07F9: 'btd',
        0x07FA: 'utd', # door blueprint
        0x07FB: 'btp',
        0x07FC: 'utp', # placeable object blueprint
        0x07FD: 'dft', # default values file (text-ini)
        0x07FE: 'gic', # game instance comments
        0x07FF: 'gui', # GUI definition (GFF)
        0x0800: 'css',
        0x0801: 'ccs',
        0x0802: 'btm',
        0x0803: 'utm', # store merchant blueprint
        0x0804: 'dwk', # door walkmesh
        0x0805: 'pwk', # placeable object walkmesh
        0x0806: 'btg',

        0x0808: 'jrl', # Journal
        0x0809: 'sav', # Saved game (ERF)
        0x080A: 'utw', # waypoint blueprint
        0x080B: '4pc',
        0x080C: 'ssf', # sound set file

        0x080F: 'bik', # movie file (bik format)
        0x0810: 'ndb', # script debugger file
        0x0811: 'ptm', # plot manager/plot instance
        0x0812: 'ptt', # plot wizard blueprint
        0x0813: 'ncm',
        0x0814: 'mfx',
        0x0815: 'mat',
        0x0816: 'mdb', # not the standard MDB, multiple file formats present despite same type
        0x0817: 'say',
        0x0818: 'ttf', # standard .ttf font files
        0x0819: 'ttc',
        0x081A: 'cut', # cutscene? (GFF)
        0x081B: 'ka',  # karma file (XML)
        0x081C: 'jpg', # jpg image
        0x081D: 'ico', # standard windows .ico files
        0x081E: 'ogg', # ogg vorbis sound file
        0x081F: 'spt',
        0x0820: 'spw',
        0x0821: 'wfx', # woot effect class (XML)
        0x0822: 'ugm', # 2082 ?? [textures00.bif]
        0x0823: 'qdb', # quest database (GFF v3.38)
        0x0824: 'qst', # quest (GFF)
        0x0825: 'npc', # spawn point? (GFF)
        0x0826: 'spn',
        0x0827: 'utx',
        0x0828: 'mmd',
        0x0829: 'smm',
        0x082A: 'uta', # uta (GFF)
        0x082B: 'mde',
        0x082C: 'mdv',
        0x082D: 'mda',
        0x082E: 'mba',
        0x082F: 'oct',
        0x0830: 'bfx',
        0x0831: 'pdb',
        0x0832: 'TheWitcherSave',
        0x0833: 'pvs',
        0x0834: 'cfx',
        0x0835: 'luc', # compiled lua script

        0x0837: 'prb',
        0x0838: 'cam',
        0x0839: 'vds',
        0x083A: 'bin',
        0x083B: 'wob',
        0x083C: 'api',
        0x083D: 'properties',
        0x083E: 'png',

        0x270B: 'big',

        0x270D: 'erf', # Encapsulated Resource Format
        0x270E: 'bif',
        0x270F: 'key',
    }

    #endregion

    # Headers : DZIP (Witcher 2)
    #region Headers : DZIP

    DZIP_MAGIC = 0x50495a44
    DZIP_VERSION = 0x50495a44

    class DZIP_Header:
        _struct = ('<3I2Q', 28)
        def __init__(self, t):
            (self.version,
            self.numFiles,
            self.unk02,
            self.filesPosition,
            self.hash) = t

    class DZIP_HeaderFile:
        _struct = ('<4Q', 32)
        def __init__(self, t):
            (self.timestamp,
            self.fileSize,
            self.position,
            self.packedSize) = t

    #endregion

    # Headers : BUNDLE (Witcher 3)
    #region Headers : BUNDLE

    BUNDLE_MAGIC = 0x41544f50; BUNDLE_MAGIC2 = 0x30374f54  # POTATO70

    class BUNDLE_Header:
        _struct = ('<3I', 12)
        def __init__(self, t):
            (self.fileSize,
            self.notUsed01,
            self.dataPosition) = t
        def numFiles(self) -> int: return int(self.dataPosition / 320)

    class BUNDLE_HeaderFile:
        _struct = ('<256s16s4IQ16s2I', 320)
        def __init__(self, t):
            (self.name,
            self.hash,
            self.notUsed01,
            self.fileSize,
            self.packedSize,
            self.filePosition,
            self.timestamp,
            self.notUsed02,
            self.notUsed03,
            self.compressed) = t

    #endregion

    # Headers : CACHE:Texture (Witcher 3)
    #region Headers : CACHE:Texture
    # https://github.com/hhrhhr/Lua-utils-for-Witcher-3

    class CACHE_TEX_Header:
        _struct = ('<5I', 20)
        def __init__(self, t):
            (self.numFiles,           # number of textures
            self.namesSize,           # names
            self.chunksSize,          # relative offsets of packed chunks (* 4 bytes)
            self.unk1,                # const 1415070536
            self.unk2) = t            # const 6

    class CACHE_TEX_HeaderFile:
        _struct = ('<6I4H4I2cH', 52)
        def __init__(self, t):
            (self.id,                 # 01:crc or id??
            self.fileNameOffset,      # 02:filename, start offset in block2
            self.startOffset,         # 03:* 4096 = start offset, first chunk
            self.packedSize,          # 04:packed size (all cunks)
            self.fileSize,            # 05:unpacked size
            self.bpp,                 # 06:Bpp // bpp? always 16
            self.width,               # 07:width
            self.height,              # 08:height
            self.numMips,             # 09:mips
            self.caps,                # 10:1/6/N, single, cubemaps, arrays
            self.chunkStartIndex,     # 11:offset in block1, second packed chunk
            self.t12,                 # 12:the number of remaining packed chunks
            self.t13,                 # 13:????
            self.t14,                 # 14:????
            format_,                  # 15:0-????, 7-DXT1, 8-DXT5, 10-????, 13-DXT3, 14-ATI1, 15-????, 253-RGBA
            t16,                      # 16:3-cubemaps, 4-texture, 0-???
            self.t17) = t             # 17:0/1 ???
            self.format = format_[0] if isinstance(format_, (bytes, bytearray)) else format_
            self.t16 = t16[0] if isinstance(t16, (bytes, bytearray)) else t16
        def hasSkip(self) -> bool: return self.caps == 6 and (self.format == 253 or self.format == 0)
        def hasCubemap(self) -> bool: return (self.t16 == 3 or self.t16 == 0) and self.caps == 6

    #endregion

    # Headers : CACHE:CS3W (Witcher 3)
    #region Headers : CACHE:CS3W

    CS3W_MAGIC = 0x57335343

    class CACHE_CS3W_Header:
        _struct = ('<5Q', 40)
        def __init__(self, t):
            (self.notUsed01,          # Not used
            self.infoPosition,        # Offset to Info
            self.numFiles,            # Number of entries in FILETABLE
            self.nameOffset,          # Offset to Names
            self.nameSize) = t        # Size of to Names

    class CACHE_CS3W_HeaderV1:
        _struct = ('<Q4I', 24)
        def __init__(self, t):
            (self.notUsed01,          # Not used
            self.infoPosition,        # Offset to Info
            self.numFiles,            # Number of entries in FILETABLE
            self.nameOffset,          # Offset to Names
            self.nameSize) = t        # Size of to Names

        def toHeader(self):
            z = Binary_Red.CACHE_CS3W_Header.__new__(Binary_Red.CACHE_CS3W_Header)
            z.notUsed01 = self.notUsed01
            z.infoPosition = self.infoPosition
            z.numFiles = self.numFiles
            z.nameOffset = self.nameOffset
            z.nameSize = self.nameSize
            return z

    class CS3W_HeaderFileV1:
        _struct = ('<3I', 12)
        def __init__(self, t):
            (self.namePosition,
            self.position,
            self.size) = t

    class CS3W_HeaderFileV2:
        _struct = ('<3Q', 24)
        def __init__(self, t):
            (self.namePosition,
            self.position,
            self.size) = t

    #endregion

    # Headers : RDAR (Cyberpunk 2077)
    #region Headers : RDAR

    RDAR_MAGIC = 0x52414452  # RDAR

    class RDAR_Header:
        _struct = ('<I4Q', 36)
        def __init__(self, t):
            (self.version,
            self.tableOffset,
            self.tableSize,
            self.unk3,
            self.fileSize) = t

    class RDAR_HeaderTable:
        _struct = ('<2IQ3I', 28)
        def __init__(self, t):
            (self.num,
            self.size,
            self.checksum,
            self.table1Count,
            self.table2Count,
            self.table3Count) = t

    class RDAR_HeaderFile:
        _struct = ('<Qq5I20s', 56)
        def __init__(self, t):
            (self.nameHash64,
            self.dateTime,
            self.fileFlags,
            self.firstDataSector,
            self.nextDataSector,
            self.firstUnkIndex,
            self.nextUnkIndex,
            self.sha1Hash) = t

    class RDAR_HeaderOffset:
        _struct = ('<Q2I', 16)
        def __init__(self, t):
            (self.offset,
            self.physicalSize,
            self.virtualSize) = t

    #endregion

    class FORMAT:
        RGB = 0
        RGBA = RGB

        # DX9 formats
        DXT1 = 1
        DXT1a = 2       # DXT1 with binary alpha.
        DXT3 = 3
        DXT5 = 4
        DXT5n = 5       # Compressed HILO: R = 1, G = y, B = 0, A = x

        # DX10 formats
        BC1 = DXT1
        BC1a = DXT1a
        BC2 = DXT3
        BC3 = DXT5
        BC3n = DXT5n
        BC4 = 6         # ATI1
        BC5 = 7         # 3DC, ATI2

    # https://zenhax.com/viewtopic.php?t=3954
    # https://forums.cdprojektred.com/index.php?threads/modding-the-witcher-3-a-collection-of-tools-you-need.64557/
    # https://github.com/rfuzzo/CP77Tools
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        files = None; files2 = None
        fileNameWithoutExtension = os.path.splitext(os.path.basename(source.binPath or ''))[0]
        extension = os.path.splitext(source.binPath or '')[1]
        magic = source.magic = r.readUInt32()
        # KEY
        match magic:
            case self.KEY_MAGIC:  # Signature("KEY ")
                header = r.readS(self.KEY_Header)
                if header.version != self.KEY_VERSION: raise Exception('BAD MAGIC')
                source.version = header.version
                files = [None] * header.numFiles

                # parts
                r.seek(header.filesOffset)
                headerFiles = []
                for s in r.readSArray(self.KEY_HeaderFile, header.numFiles):
                    r.seek(s.fileNameOffset); headerFiles.append((s, r.readFAString(s.fileNameSize)))
                r.seek(header.keysOffset)
                headerKeys = {}
                for s in r.readSArray(self.KEY_HeaderKey, header.numKeys):
                    headerKeys[(s.id(), s.resourceId)] = _fixedAString(s.name)

                # combine
                sourceName = source.name or ''
                voiceKey = len(sourceName) > 1 and sourceName[0] == 'M' and sourceName[1].isdigit()
                dir_ = os.path.dirname(source.binPath or '')
                for i in range(header.numFiles):
                    file, path = headerFiles[i]
                    leaf = path if not voiceKey else os.path.join('voices', path)
                    subPath = os.path.join(dir_, leaf) if dir_ else leaf
                    if not _exists(source, subPath): continue
                    files[i] = FileSource(
                        path = path,
                        fileSize = file.fileSize,
                        arc = self.SubArchive(source, None, subPath, (headerKeys, i)),
                    )
                source.files = [s for s in files if s]
                return
            # BIFF
            case self.BIFF_MAGIC:  # Signature("BIFF")
                if source.tag is None: raise Exception('BIFF files can only be processed through KEY files')
                keys, bifId = source.tag
                header = r.readS(self.BIFF_Header)
                if header.version != self.BIFF_VERSION: raise Exception('BAD MAGIC')
                source.version = header.version
                files2 = []

                # files
                r.seek(header.filesOffset)
                headerFiles = r.readSArray(self.BIFF_HeaderFile, header.numFiles)
                for i in range(header.numFiles):
                    headerFile = headerFiles[i]
                    # Curiously the last resource entry of djinni.bif seem to be missing
                    if headerFile.fileId > i: continue
                    key = keys[(bifId, headerFile.fileId)] if (bifId, headerFile.fileId) in keys else f'{i}'
                    z = self.BIFF_FileTypes.get(headerFile.fileType)
                    path = f'{key}{("." + z) if z else ""}'.replace('\\', '/')
                    files2.append(FileSource(
                        path = path,
                        fileSize = headerFile.fileSize,
                        offset = headerFile.fileOffset,
                    ))
                source.files = files2
                return
            # DZIP
            case self.DZIP_MAGIC:  # Signature("DZIP")
                header = r.readS(self.DZIP_Header)
                if header.version < 2: raise Exception('unsupported version')
                source.version = self.DZIP_VERSION
                files = [None] * header.numFiles
                cryptKey = source.tag if isinstance(source.tag, int) else None
                r.seek(header.filesPosition)
                hash_ = 0x00000000FFFFFFFF
                for i in range(header.numFiles):
                    if cryptKey is None: path = r.readL16UString()
                    else:
                        pathBytes = bytearray(r.readBytes(r.readUInt16()))
                        for j in range(len(pathBytes)):
                            pathBytes[j] ^= (cryptKey >> (j % 8)) & 0xFF
                            cryptKey = _u64(cryptKey * 0x00000100000001B3)
                        nameBytesLength = len(pathBytes) - 1
                        path = bytes(pathBytes[:nameBytesLength] if pathBytes[nameBytesLength] == 0 else pathBytes).decode('ascii')
                    path = path or ''
                    headerFile = r.readS(self.DZIP_HeaderFile)
                    files[i] = FileSource(
                        path = path.replace('\\', '/'),
                        compressed = 1,
                        packedSize = headerFile.packedSize,
                        fileSize = headerFile.fileSize,
                        offset = headerFile.position,
                    )
                    # build digest
                    if path:
                        for j in range(len(path)): hash_ = _u64((hash_ ^ (ord(path[j]) & 0xFF)) * 0x00000100000001B3)
                        hash_ = _u64((hash_ ^ len(path)) * 0x00000100000001B3)
                    hash_ = _u64((hash_ ^ headerFile.timestamp) * 0x00000100000001B3)
                    hash_ = _u64((hash_ ^ headerFile.fileSize) * 0x00000100000001B3)
                    hash_ = _u64((hash_ ^ headerFile.position) * 0x00000100000001B3)
                    hash_ = _u64((hash_ ^ headerFile.packedSize) * 0x00000100000001B3)
                if hash_ != header.hash: raise Exception('bad entry table hash (wrong cdkey for DLC archives?)')
                source.files = files
                return
            # BUNDLE
            case self.BUNDLE_MAGIC:  # Signature("POTATO70")
                if r.readUInt32() != self.BUNDLE_MAGIC2: raise Exception('BAD MAGIC')
                header = r.readS(self.BUNDLE_Header)
                source.version = self.BUNDLE_MAGIC
                files = [None] * header.numFiles()

                # files
                r.seek(0x20)
                headerFiles = r.readSArray(self.BUNDLE_HeaderFile, header.numFiles())
                for i in range(header.numFiles()):
                    headerFile = headerFiles[i]
                    files[i] = FileSource(
                        path = _fixedAString(headerFile.name).replace('\\', '/'),
                        compressed = headerFile.compressed,
                        fileSize = headerFile.fileSize,
                        packedSize = headerFile.packedSize,
                        offset = headerFile.filePosition,
                    )
                source.files = files
                return
            # RDAR (.archive)
            case self.RDAR_MAGIC:  # Signature("RDAR")
                hashLookup = _cp77Hashes()
                header = r.readS(self.RDAR_Header)
                if header.version != 12: raise Exception('unsupported version')
                source.version = self.RDAR_MAGIC
                r.seek(header.tableOffset)
                headerTable = r.readS(self.RDAR_HeaderTable)
                headerFiles = r.readSArray(self.RDAR_HeaderFile, headerTable.table1Count)
                headerOffsets = r.readSArray(self.RDAR_HeaderOffset, headerTable.table2Count)
                #headerHashs = r.readPArray(None, 'Q', headerTable.table3Count)
                files2 = []
                nameHashs = set()
                for i in range(len(headerFiles)):
                    headerFile = headerFiles[i]
                    hash_ = headerFile.nameHash64
                    if hash_ in nameHashs: print(f'File already added in Query {source.binPath}: hash {hash_}, idx {i}'); continue
                    nameHashs.add(hash_)
                    files2.append(FileSource(
                        path = hashLookup[hash_].replace('\\', '/') if hash_ in hashLookup else f'{hash_:02X}.bin',
                        tag = (headerFile.firstDataSector, headerFile.nextDataSector, headerOffsets),
                    ))
                source.files = files2
                return
            case _:
                # CACHE
                if extension == '.cache':
                    if fileNameWithoutExtension == 'texture':
                        source.version = ord('T')
                        r.seek(r.length - 20)
                        header = r.readS(self.CACHE_TEX_Header)
                        assert header.unk1 == 1415070536
                        assert header.unk2 == 6
                        files = [None] * header.numFiles
                        offset = 20 + 12 + (header.numFiles * 52) + header.namesSize + (header.chunksSize * 4)
                        r.seek(r.length - offset)

                        # check block
                        headerChunks = r.readPArray(None, 'I', header.chunksSize)
                        source.tag = headerChunks

                        # name block
                        filePaths = [r.readVAString(1000) for _ in range(header.numFiles)]

                        # file block
                        headerFiles = r.readSArray(self.CACHE_TEX_HeaderFile, header.numFiles)
                        for i in range(header.numFiles):
                            files[i] = FileSource(
                                path = filePaths[i].replace('\\', '/'),
                                offset = headerFiles[i].startOffset,
                                packedSize = headerFiles[i].packedSize,
                                fileSize = headerFiles[i].fileSize,
                                tag = headerFiles[i],
                            )
                        source.files = files
                    elif magic == self.CS3W_MAGIC:
                        version = r.readUInt32()
                        header = r.readS(self.CACHE_CS3W_Header) if version >= 2 else r.readS(self.CACHE_CS3W_HeaderV1).toHeader()
                        r.seek(header.nameOffset)
                        name = r.readFAString(header.nameSize)
                    else:
                        r.seek(0)
                        packedSize = r.readUInt32()
                        if packedSize == 0: packedSize = r.readUInt32() << 4
                        fileSize = r.readUInt32()
                        type_ = r.readByte()
                else: raise Exception(f'Unknown File Type {magic}')
                return

    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None):
        fileData = None
        r.seek(file.offset)
        match source.version:
            case self.BIFF_VERSION:
                fileData = BytesIO(r.readBytes(file.fileSize))
                return fileData
            case self.DZIP_VERSION:
                blocks = (file.fileSize + 0xFFFF) >> 16
                positions = [0] * (blocks + 1)
                for i in range(len(positions)): positions[i] = file.offset + r.readUInt32()
                positions[blocks] = file.offset + file.packedSize
                buffer = bytearray(0x10000)
                bytesLeft = file.packedSize
                s = BytesIO()
                for i in range(blocks):
                    r.seek(positions[i])
                    bytesRead = decompressLzf(r, positions[i + 1] - positions[i + 0], buffer)
                    if i + 1 < blocks and bytesRead != len(buffer): raise Exception('FormatException')
                    s.write(buffer[:bytesRead])
                    bytesLeft -= bytesRead
                if s.tell() != file.fileSize: raise Exception('FormatException')
                s.seek(0)
                fileData = s
                return fileData
            case self.BUNDLE_MAGIC:
                newFileSize = file.fileSize
                match file.compressed:
                    case 0: pass  # no compression
                    case 1: fileData = BytesIO(decompressZlib2(r, file.packedSize, newFileSize))
                    case 2: fileData = BytesIO(decompressSnappy(r, file.packedSize, newFileSize))
                    case 3: fileData = BytesIO(decompressDoboz(r, file.packedSize, newFileSize))
                    case 4 | 5: fileData = BytesIO(decompressLz4(r, file.packedSize, newFileSize))
                    case _: raise Exception(f'ArgumentOutOfRangeException: file.Compressed {file.compressed}')
                return fileData
            case self.RDAR_MAGIC:
                startIndex, nextIndex, offsets = file.tag
                fileData = BytesIO()
                for i in range(startIndex, nextIndex):
                    offset = offsets[i]
                    r.seek(offset.offset)
                    buf = r.readBytes(offset.physicalSize) if offset.physicalSize == offset.virtualSize else decompressOodle(r, offset.physicalSize, offset.virtualSize)
                    fileData.write(buf)
                return fileData
            case v if v == ord('T'):
                headerChunks = source.tag
                tex = file.tag
                match tex.format:
                    case 7: fmt = self.FORMAT.DXT1
                    case 8: fmt = self.FORMAT.DXT5
                    case 10: fmt = self.FORMAT.DXT5
                    case 13: fmt = self.FORMAT.DXT3
                    case 14: fmt = self.FORMAT.BC4
                    case 15: fmt = self.FORMAT.DXT5
                    case 253: fmt = self.FORMAT.RGB
                    case 0: fmt = self.FORMAT.RGB
                    case _: raise Exception(f'ArgumentOutOfRangeException: tex.Format {tex.format}')

                # skip tons of env probes??
                if tex.hasSkip(): raise Exception('SKIP')

                cubemap = tex.hasCubemap()

                # mark as texture arrays
                depth = tex.caps if tex.caps > 1 and tex.t16 == 4 else 0

                # TODO: check this
                if tex.t16 == 3 and tex.format == 253: tex.bpp = 32  # 32 bit

                #if tex.t16 == 0 and tex.format == 0: tex.bpp = 16  # 16 bit

                s = BytesIO()
                dwFlags = DDSD.HEADER_FLAGS_TEXTURE | (DDSD.MIPMAPCOUNT if tex.numMips > 1 else 0)
                dwDepth = 0
                dwCaps = DDSCAPS.TEXTURE
                dwCaps2 = 0
                ddspfFlags = 0
                ddspfFourCC = 0
                ddspfRGBBitCount = 0
                ddspfR = ddspfG = ddspfB = ddspfA = 0
                dwPitchOrLinearSize = 0

                # depth
                if depth > 0:
                    dwFlags |= DDSD.DEPTH
                    dwDepth = depth
                    dwCaps2 |= DDSCAPS2.VOLUME

                # cubemap
                if cubemap:
                    dwCaps |= DDSCAPS.COMPLEX
                    dwCaps2 |= DDSCAPS2.CUBEMAP | DDSCAPS2.CUBEMAP_ALLFACES

                # ddspf
                if fmt == self.FORMAT.RGBA:
                    dwFlags |= DDSD.PITCH
                    pitch = (tex.bpp + 7) // 8 * tex.width
                    dwPitchOrLinearSize = (pitch + 3) // 4 * 4
                    if tex.bpp == 8:
                        ddspfFlags = DDPF.RGB | DDPF.ALPHAPIXELS
                        ddspfRGBBitCount = 8
                        ddspfR = 0x0f00
                        ddspfG = 0x00f0
                        ddspfB = 0x000f
                        ddspfA = 0xf000
                    elif tex.bpp == 16:
                        ddspfFlags = DDPF.RGB | DDPF.ALPHAPIXELS
                        ddspfRGBBitCount = 16
                        ddspfR = 0x03f000
                        ddspfG = 0x000fc0
                        ddspfB = 0x00003f
                        ddspfA = 0xfc0000
                    elif tex.bpp == 32:
                        ddspfFlags = DDPF.RGB | DDPF.ALPHAPIXELS
                        ddspfRGBBitCount = 32
                        ddspfR = 0x00ff0000
                        ddspfG = 0x0000ff00
                        ddspfB = 0x000000ff
                        ddspfA = 0xff000000
                else:
                    bs = [8, 8, 16, 16, 16, 8, 16]
                    dwPitchOrLinearSize = bs[fmt] * ((tex.width + 3) // 4) * ((tex.height + 3) // 4)
                    dwFlags = DDSD.LINEARSIZE
                    ddspfFlags = DDPF.FOURCC
                    if fmt == self.FORMAT.DXT1 or fmt == self.FORMAT.DXT1a: ddspfFourCC = FourCC.DXT1
                    elif fmt == self.FORMAT.DXT3: ddspfFourCC = FourCC.DXT3
                    elif fmt == self.FORMAT.DXT5: ddspfFourCC = FourCC.DXT5
                    elif fmt == self.FORMAT.DXT5n: ddspfFourCC = FourCC.DXT5
                    elif fmt == self.FORMAT.BC4: ddspfFourCC = FourCC.ATI1
                    elif fmt == self.FORMAT.DXT3: ddspfFourCC = FourCC.ATI2
                _writeDdsHeader(s, dwFlags, tex.height, tex.width, dwPitchOrLinearSize, dwDepth, tex.numMips, ddspfFlags, ddspfFourCC, ddspfRGBBitCount, ddspfR, ddspfG, ddspfB, ddspfA, dwCaps, dwCaps2)

                def Read(position: int) -> None:
                    r.seek(position)
                    packedSize = r.readUInt32()
                    fileSize = r.readUInt32()
                    part = r.readByte()
                    s.write(decompressZlib(r, packedSize, -1))

                # write primary
                offset = tex.startOffset * 4096
                Read(offset)

                # write mips
                for i in range(tex.numMips): Read(offset + headerChunks[tex.chunkStartIndex + i])
                s.seek(0)
                fileData = s
                return fileData
            case _: raise Exception(f'ArgumentOutOfRangeException: source.Version {source.version}')

#endregion
