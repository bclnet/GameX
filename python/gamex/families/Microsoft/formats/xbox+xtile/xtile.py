from __future__ import annotations
import importlib
import os
from openx.sys.typex import *
TypeReader = importlib.import_module("gamex.families.Microsoft.formats.xbox+xna.xna").TypeReader

class Map:
    pass

@RType('xTile.Pipeline.TideReader')
@RAssembly('xTile')
class TideReader(TypeReader[Map]):
    def __init__(self, t: type): super().__init__(Map)
    def read(self, r: ContentReader, o: Map) -> Map:
        data = r.readL32Bytes()
        return Map()