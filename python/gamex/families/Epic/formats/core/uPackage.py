from __future__ import annotations
from gamex.families.Epic.formats.core.uPackage_r import tryReadPak

# UPackage. CreateLoader tries an encrypted UnrealPak when Game.Key is set.
# The rest of this file is not ported.
class UPackage:
    def __init__(self, r, path, game):
        self.game = game
        self.exports = None
        self.createLoader(r)

    def createLoader(self, r):
        key = None if self.game is None else getattr(self.game, 'key', None)
        if key:
            exports = tryReadPak(self.game, r)
            if exports is not None:
                self.exports = exports
                return
            r.seek(0)
        raise Exception("UPackage isn't ported")
