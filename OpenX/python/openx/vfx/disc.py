from __future__ import annotations

# C# DiscUser.User2048. Mode 1 user bytes start at 16. Mode 2 Form 1 starts at 24.

def user2048(sector: bytes, mode: int) -> bytes:
    if mode == 1: at = 16
    elif mode == 2: at = 24
    else: raise Exception('Unsupported scenario: reading 2048 bytes from an unhandled sector type')
    return bytes(sector[at:at + 2048])
