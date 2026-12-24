# Raw LZ4 block decode matching K4os.Compression.LZ4 LZ4Codec.Decode.
# The input is one LZ4 block, not an LZ4 frame.

class LZ4Codec:
    @staticmethod
    def decode(source, target) -> int:
        src = source if isinstance(source, (bytes, bytearray, memoryview)) else bytes(source)
        if not isinstance(target, bytearray): raise Exception('LZ4')
        ip = 0
        op = 0
        srcLen = len(src)
        dstLen = len(target)
        while ip < srcLen:
            token = src[ip]; ip += 1
            litLen = token >> 4
            if litLen == 15:
                while True:
                    if ip >= srcLen: raise Exception('LZ4')
                    extra = src[ip]; ip += 1
                    litLen += extra
                    if extra != 255: break
            if ip + litLen > srcLen or op + litLen > dstLen: raise Exception('LZ4')
            target[op:op + litLen] = src[ip:ip + litLen]
            ip += litLen
            op += litLen
            if ip == srcLen: break
            if ip + 2 > srcLen: raise Exception('LZ4')
            offset = src[ip] | (src[ip + 1] << 8); ip += 2
            if offset == 0 or offset > op: raise Exception('LZ4')
            matchLen = (token & 15) + 4
            if (token & 15) == 15:
                while True:
                    if ip >= srcLen: raise Exception('LZ4')
                    extra = src[ip]; ip += 1
                    matchLen += extra
                    if extra != 255: break
            if op + matchLen > dstLen: raise Exception('LZ4')
            match = op - offset
            if offset >= matchLen:
                target[op:op + matchLen] = target[match:match + matchLen]
                op += matchLen
            else:
                end = op + matchLen
                while op < end:
                    target[op] = target[match]
                    op += 1
                    match += 1
        return op
