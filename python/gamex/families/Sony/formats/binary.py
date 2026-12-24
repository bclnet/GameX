from __future__ import annotations
from io import BytesIO
from openx.core import BinaryReader
from gamex import ArcBinaryT, BinaryArchive, FileSource

#region Binary_Sony

# Binary_Sony
class Binary_Sony(ArcBinaryT):
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        source.files = []

    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        raise NotImplementedError()

#endregion
