import io
from openx.core import BinaryReader
from gamex import FileSource, ArcBinaryT
from gamex.families.Uncore._lib.compression import ZipFileX, ZipKind

# typedefs
class BinaryArchive: pass

# Binary_Cry3
class Binary_Cry3(ArcBinaryT):
    def __init__(self, key: bytes):
        self.key = key

    # read - tag::Binary_Cry3.read[]
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        source.useReader = False
        files = source.files = []
        r.leaveOpen = True

        arc = source.tag = ZipFileX(r.f, path=source.binPath, key=self.key, kind=ZipKind.Cry3)
        parentByPath: dict[str, FileSource] = {}
        partsByPath: dict[str, list[FileSource]] = {}

        for s in arc.infolist():
            if s.is_dir(): continue
            metadata = FileSource(
                path = s.filename.replace('\\', '/'),
                #flags = s.flags,
                packedSize = s.compress_size,
                fileSize = s.file_size,
                tag = s)
            metadataPath = metadata.path.lower()
            if metadataPath.endswith('.dds'): parentByPath[metadataPath] = metadata
            elif len(metadataPath) > 8 and '.dds.' in metadataPath[-8:]:
                parentPath = metadataPath[:(metadataPath.index('.dds') + 4)]
                if metadataPath.endswith('a'): parentPath += '.a'
                parts = partsByPath.get(parentPath)
                if not parts: parts = {}; partsByPath[parentPath] = parts
                parts[metadataPath] = metadata
                continue
            files.append(metadata)

        # process links
        if len(partsByPath) > 0:
            for kv in partsByPath.items():
                if parent := parentByPath.get(kv[0]): parent.parts = list(kv[1].values())
    # end::Binary_Cry3.read[]

    # readData - tag::Binary_Cry3.readData[]
    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> io.BytesIO:
        arc: ZipFileX = source.tag
        entry = file.tag
        with arc.open(entry) as input:
            return io.BytesIO(input.read())
    # end::Binary_Cry3.readData[]
