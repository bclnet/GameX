from __future__ import annotations
from io import BytesIO
from gamex import ArcBinaryT, BinaryArchive, FileSource

#region Binary_U9

# Binary_U9
class Binary_U9(ArcBinaryT):
    #region Factories

    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> (object, callable):
        match source.path.lower():
            case _: pass
            # case 'animdata.mul': return (0, Binary_Animdata.factory)
            # case _:
            #     match _pathExtension(source.path).lower():
            #         case '.anim': return (0, Binary_Anim.factory)
            #         case '.tex': return (0, Binary_Gump.factory)
            #         case _: (0, None)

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
