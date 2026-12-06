from io import BytesIO
from openx.core import _pathExtension, BinaryReader
from gamex import FileSource, ArcBinaryT, BinaryArchive
from gamex.families.Uncore.formats.compression import decompressZlib

# Binary_Void
class Binary_Void(ArcBinaryT):
    #region Headers

    class V_File:
        _struct = ('>Q4IH', 26)
        def __init__(self, t):
            (self.offset,
            self.fileSize,
            self.packedSize,
            self.unknown1,
            self.flags,
            self.flags2) = t

    #endregion

    # read
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        # must be .index file
        if _pathExtension(source.filePath) != '.index': raise Exception('must be a .index file')

        files = source.files = []

        # master.index file
        if source.filePath == 'master.index':
            MAGIC = 0x04534552
            SubMarker = 0x18000000
            EndMarker = 0x01000000
            
            magic = r.readUInt32E()
            if magic != MAGIC: raise Exception('BAD MAGIC')
            r.skip(4)
            first = True
            while True:
                pathSize = r.readUInt32()
                if pathSize == SubMarker: first = False; pathSize = r.readUInt32()
                elif pathSize == EndMarker: break
                path = r.readFAString(pathSize).replace('\\', '/')
                packId = 0 if first else r.readUInt16()
                if not path.endswith('.index'): continue
                files.append(FileSource(
                    path = path,
                    arc = self.SubArchive(source, None, path)))
            return

        # find files
        fileSystem = source.fileSystem
        resourcePath = f'{source.filePath[:-6]}.resources'
        if not fileSystem.fileExists(resourcePath): raise Exception('Unable to find resources extension')
        sharedResourcePath = next((x for x in ['shared_2_3.sharedrsc',
            'shared_2_3_4.sharedrsc',
            'shared_1_2_3.sharedrsc',
            'shared_1_2_3_4.sharedrsc'] if fileSystem.fileExists(x)), None)

        # read
        r.seek(4)
        mainFileSize = r.readUInt32E()
        r.skip(24)
        numFiles = r.readUInt32E()
        files = source.files = []
        for _ in range(numFiles):
            id = r.readUInt32E()
            tag1 = r.readL32Encoding()
            tag2 = r.readL32Encoding()
            path = (r.readL32Encoding() or '').replace('\\', '/')
            file = r.readS(self.V_File)
            useSharedResources = (file.flags & 0x20) != 0 and file.flags2 == 0x8000
            if useSharedResources and not sharedResourcePath: raise Exception('sharedResourcePath not available')
            newPath = sharedResourcePath if useSharedResources else resourcePath
            files.append(FileSource(
                id = id,
                path = path,
                compressed = 1 if file.fileSize != file.packedSize else 0,
                fileSize = file.fileSize,
                packedSize = file.packedSize,
                offset = file.offset,
                tag = (newPath, tag1, tag2)))

    # readData
    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        if file.fileSize == 0 or file.offset in self._badPositions: return BytesIO()
        (path, tag1, tag2) = file.tag
        def _read(r2: BinaryReader) -> BytesIO:
            r2.seek(file.offset)
            return BytesIO(
                decompressZlib(r2, file.packedSize, file.fileSize) if file.compressed != 0 else                 r2.readBytes(file.packedSize))
        return source.readerT(_read, path)

    # Bad Positions - Dishonored2
    _badPositions = {
        293, #: generated/decls/renderparm/atm/worldfog/artistscatteringcolor.decl
        917004, #: generated/decls/renderparm/ocean/patchtransform.decl
        9923823, #: generated/decls/soundevent/sound_events/bsp/bsp_physmat/bsp_foosteps/bsp_fs_player/emily/fs_e_metal_chandelier/fs_e_metal_chandelier_w.decl
        9924002, #: generated/decls/fx/contactsystem/w.emily_env.metal.chandelier.fx.decl
        32872162, #: generated/image/models/effects/textures/gameplay/blood/blood_leads_05_fl.bimage7
        32966564, #: generated/decls/material/models/effects/materials/gameplay/blood/blood_leads_05_bf.material.decl
        45704814, #: generated/decls/fx/contactsystem/pr.ar.venom_env.tile.fx.decl
        }
