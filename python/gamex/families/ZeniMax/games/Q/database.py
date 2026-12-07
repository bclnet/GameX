from __future__ import annotations
import importlib
from openx.core import runSync
_idtech = importlib.import_module("gamex.families.ZeniMax_IDTech.formats.id+idtech.binary")
Binary_Lmp = _idtech.Binary_Lmp

# Database
class Database:
    archive = None

    @staticmethod
    def loaded(game) -> None:
        Database.archive = game.family.getArchive('game:/#Q')
        runSync(Database.archive.getAsset(Binary_Lmp, 'PAK0.PAK:gfx/palette.lmp'))
        runSync(Database.archive.getAsset(Binary_Lmp, 'PAK0.PAK:gfx/colormap.lmp'))
