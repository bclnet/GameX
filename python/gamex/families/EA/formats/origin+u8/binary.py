from __future__ import annotations
from io import BytesIO
from gamex import ArcBinaryT, BinaryArchive, FileSource

#region Binary_U8

# Binary_U8
class Binary_U8(ArcBinaryT):

    #region Factories

    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> (object, callable):
        match source.path.lower():
            case _: pass

    #endregion

    #region Headers

    #endregion

    # read
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        pass
        
    # readData
    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        pass

#endregion
