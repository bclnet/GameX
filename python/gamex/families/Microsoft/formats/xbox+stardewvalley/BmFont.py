from __future__ import annotations
import importlib
import os
from openx.sys.typex import *
TypeReader = importlib.import_module("gamex.families.Microsoft.formats.xbox+xna.xna").TypeReader

@RType('BmFont.XmlSourceReader')
@RAssembly('BmFont')
class XmlSourceReader(TypeReader[str]):
    def __init__(self, t: type): super().__init__(t)
    def read(self, r: ContentReader, o: str) -> str: return r.readString()