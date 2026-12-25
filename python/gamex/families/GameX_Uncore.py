from __future__ import annotations
import os
from openx.core import _pathExtension
from gamex import Family, Archive, FileSource, MetaManager, MetaInfo, MetaContent, IHaveMetaInfo
from gamex.families.Uncore.formats.binary import Binary_Bik, Binary_Dds, Binary_Img, Binary_Pcx, Binary_Snd, Binary_Tga, Binary_Txt, Binary_Engine, Binary_TestTri

# UncoreFamily
class UncoreFamily(Family):
    def __init__(self, elem: dict[str, object]):
        super().__init__(elem)

# UncoreArchive
class UncoreArchive(Archive):
    def __init__(self, parent: Archive, state: BinaryState):
        super().__init__(parent, state)
        self.name = 'Uncore'
        self.assetFactoryFunc = lambda source, game: UncoreArchive.assetFactory(source, game, None)

    #region Factories

    # add: extra extension -> the type it joins. None adds nothing.
    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame, add: dict[str, str] | None) -> tuple[object, callable]:
        ext = _pathExtension(source.path).lower()
        if add is not None and ext in add: ext = add[ext]
        match ext:
            case '.txt' | '.ini' | '.cfg' | '.csv' | '.xml': return (0, Binary_Txt.factory)
            case '.lua': return (0, Binary_Txt.factory)
            case '.wav' | '.mp3' | '.ogg': return (0, Binary_Snd.factory)
            case '.bmp' | '.jpg' | '.png' | '.gif' | '.tiff': return (0, Binary_Img.factory)
            case '.pcx': return (0, Binary_Pcx.factory)
            case '.tga': return (0, Binary_Tga.factory)
            case '.dds': return (0, Binary_Dds.factory)
            case '.bik' | '.ogv' | '.avi' | '.wmv' | '.mp4' | '.mpg' | '.mpeg' | '.webm' | '.mov' | '.m4v' | '.mkv': return (0, Binary_Bik.factory)
            case '.start': return (0, Binary_Engine.factory)
            case _:
                match source.path:
                    case 'testtri.gfx': return (0, Binary_TestTri.factory)
                    case _: return (0, None)

    #endregion

 
