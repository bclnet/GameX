from __future__ import annotations
from io import BytesIO
from openx.core import BinaryReader
from gamex import ArcBinaryT, BinaryArchive, FileSource

#region Binary_Nexon

# Binary_Nexon
class Binary_Nexon(ArcBinaryT):
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        source.files = []

    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        raise NotImplementedError()

#endregion
