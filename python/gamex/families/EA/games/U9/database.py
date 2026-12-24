from __future__ import annotations
from openx.core import runSync
from gamex.families.Uncore.formats.binary import Binary_Pal

# Database
class Database:
    archive = None
    palette = None

    @staticmethod
    def ensure(game):
        Database.archive = game.family.getArchive('game:/#U9')
        Database.palette = runSync(Database.archive.getAsset(Binary_Pal, 'static/ankh.pal'))
        return game
