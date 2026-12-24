# Implementation of Bob Jenkins' hash function (96 bit internal state)
class Jenkins96:
    def __init__(self):
        self.hashValue = 0

    def ComputeHash(self, str: str, fix: bool = True) -> int:
        tempstr = str.replace('/', '\\').upper() if fix else str
        data = tempstr.encode('ascii')
        self.HashCore(data)
        return self.hashValue

    def HashCore(self, array: bytes) -> None:
        def Rot(x, k): return ((x << k) | (x >> (32 - k))) & 0xFFFFFFFF
        length = len(array)
        a = (0xdeadbeef + length) & 0xFFFFFFFF
        b = a
        c = a
        if length == 0:
            self.hashValue = ((c << 32) | b) & 0xFFFFFFFFFFFFFFFF
            return
        buf = bytearray(array)
        newLen = length + ((12 - length % 12) % 12)
        if length != newLen:
            buf.extend(b'\x00' * (newLen - length))
            length = newLen
        def u32(i):
            return int.from_bytes(buf[i:i+4], 'little')
        j = 0
        while j < length - 12:
            a = (a + u32(j)) & 0xFFFFFFFF
            b = (b + u32(j + 4)) & 0xFFFFFFFF
            c = (c + u32(j + 8)) & 0xFFFFFFFF
            a = (a - c) & 0xFFFFFFFF; a ^= Rot(c, 4); c = (c + b) & 0xFFFFFFFF
            b = (b - a) & 0xFFFFFFFF; b ^= Rot(a, 6); a = (a + c) & 0xFFFFFFFF
            c = (c - b) & 0xFFFFFFFF; c ^= Rot(b, 8); b = (b + a) & 0xFFFFFFFF
            a = (a - c) & 0xFFFFFFFF; a ^= Rot(c, 16); c = (c + b) & 0xFFFFFFFF
            b = (b - a) & 0xFFFFFFFF; b ^= Rot(a, 19); a = (a + c) & 0xFFFFFFFF
            c = (c - b) & 0xFFFFFFFF; c ^= Rot(b, 4); b = (b + a) & 0xFFFFFFFF
            j += 12
        i = length - 12
        a = (a + u32(i)) & 0xFFFFFFFF
        b = (b + u32(i + 4)) & 0xFFFFFFFF
        c = (c + u32(i + 8)) & 0xFFFFFFFF
        c ^= b; c = (c - Rot(b, 14)) & 0xFFFFFFFF
        a ^= c; a = (a - Rot(c, 11)) & 0xFFFFFFFF
        b ^= a; b = (b - Rot(a, 25)) & 0xFFFFFFFF
        c ^= b; c = (c - Rot(b, 16)) & 0xFFFFFFFF
        a ^= c; a = (a - Rot(c, 4)) & 0xFFFFFFFF
        b ^= a; b = (b - Rot(a, 14)) & 0xFFFFFFFF
        c ^= b; c = (c - Rot(b, 24)) & 0xFFFFFFFF
        self.hashValue = ((c << 32) | b) & 0xFFFFFFFFFFFFFFFF
