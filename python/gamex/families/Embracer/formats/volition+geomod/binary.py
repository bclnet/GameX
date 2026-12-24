from __future__ import annotations
from gamex import ArcBinaryT, BinaryArchive, FileSource
from openx.core import BinaryReader

#region Binary_GeoMod

class Binary_GeoMod(ArcBinaryT):
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        source.files = []

    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None):
        raise NotImplementedError()

#endregion
