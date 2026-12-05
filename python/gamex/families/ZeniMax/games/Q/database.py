from __future__ import annotations
from openx.core import runSync
from gamex.families.ZeniMax.formats.idtech.binary import Binary_Lmp

# Database
class Database:
    archive = None

    @staticmethod
    def loaded(game) -> None:
        Database.archive = game.family.getArchive('game:/#Q')
        runSync(Database.archive.getAsset(Binary_Lmp, 'PAK0.PAK:gfx/palette.lmp'))
        runSync(Database.archive.getAsset(Binary_Lmp, 'PAK0.PAK:gfx/colormap.lmp'))
