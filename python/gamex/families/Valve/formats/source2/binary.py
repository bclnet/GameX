from __future__ import annotations
import os, numpy as np
from io import BytesIO
from enum import Enum, Flag
from openx.core import _throw, _pathExtension, unsafe, BinaryReader
from openx.gfx import Raster, TextureAsBytes, ITexture, ITextureSelect, ITextureFrames, TextureFlags, TextureFormat, TexturePixel
from gamex import Archive, BinaryArchive, ArcBinary, ArcBinaryT, FileSource, MetaInfo, MetaManager, MetaContent, IHaveMetaInfo
from gamex.families.Uncore.formats.compression import decompressBlast
from hashlib import md5
from zlib import crc32

#region Binary_Src - tag::Binary_Src[]

# Binary_Src
class Binary_Src(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive):
        pass
        
    def __init__(self, r: BinaryReader):
        pass

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        # MetaInfo(None, MetaContent(type = 'Text', name = os.path.basename(file.path), value = self.data))
        ]

#endregion - tag::Binary_Src[]
