#region License

# Doboz Data Compression Library
# Copyright (C) 2010-2011 Attila T. Afra <attila.afra@gmail.com>
#
# This software is provided 'as-is', without any express or implied warranty. In no event will
# the authors be held liable for any damages arising from the use of this software.
#
# Permission is granted to anyone to use this software for any purpose, including commercial
# applications, and to alter it and redistribute it freely, subject to the following restrictions:
#
# 1. The origin of this software must not be misrepresented; you must not claim that you wrote the
#    original software. If you use this software in a product, an acknowledgment in the product
#    documentation would be appreciated but is not required.
# 2. Altered source versions must be plainly marked as such, and must not be misrepresented as
#    being the original software.
# 3. This notice may not be removed or altered from any source distribution.
#
# Python decode port of Compression.Doboz.DobozDecoder. Dictionary.cs and DobozCodec.Encode are
# encoder-only; stored-block header layout follows DobozCodec.Store / EncodeHeader.

#endregion

RESULT_OK = 0
RESULT_ERROR_BUFFER_TOO_SMALL = 1
RESULT_ERROR_CORRUPTED_DATA = 2
RESULT_ERROR_UNSUPPORTED_VERSION = 3

VERSION = 0
WORD_SIZE = 4
MIN_MATCH_LENGTH = 3
TAIL_LENGTH = 2 * WORD_SIZE

LITERAL_RUN_LENGTH_TABLE = [4, 0, 1, 0, 2, 0, 1, 0, 3, 0, 1, 0, 2, 0, 1, 0]

# mask, offsetShift, lengthMask, lengthShift, size
LUT = [
    (0xff, 2, 0, 0, 1),
    (0xffff, 2, 0, 0, 2),
    (0xffff, 6, 15, 2, 2),
    (0xffffff, 8, 31, 3, 3),
    (0xff, 2, 0, 0, 1),
    (0xffff, 2, 0, 0, 2),
    (0xffff, 6, 15, 2, 2),
    (0xffffffff, 11, 255, 3, 4),
]

def _peek2(buffer, offset) -> int:
    return buffer[offset] | (buffer[offset + 1] << 8)

def _peek4(buffer, offset) -> int:
    return buffer[offset] | (buffer[offset + 1] << 8) | (buffer[offset + 2] << 16) | (buffer[offset + 3] << 24)

def _checkArguments(input, inputOffset, inputLength, output=None, outputOffset=0, outputLength=0):
    if input is None: raise Exception('ArgumentNullException: input')
    if inputLength < 0: inputLength = len(input) - inputOffset
    if inputOffset < 0 or inputOffset + inputLength > len(input):
        raise Exception('inputOffset and inputLength are invalid for given input')
    if output is None: return inputLength, outputLength
    if outputLength < 0: outputLength = len(output) - outputOffset
    if outputOffset < 0 or outputOffset + outputLength > len(output):
        raise Exception('outputOffset and outputLength are invalid for given output')
    return inputLength, outputLength

def _decodeHeader(source, sourceOffset, sourceSize):
    src_p = sourceOffset
    if sourceSize < 1: return RESULT_ERROR_BUFFER_TOO_SMALL, None, 0
    attributes = source[src_p]; src_p += 1
    version = attributes & 7
    sizeCodedSize = ((attributes >> 3) & 7) + 1
    headerSize = 1 + 2 * sizeCodedSize
    if sourceSize < headerSize: return RESULT_ERROR_BUFFER_TOO_SMALL, None, 0
    isStored = (attributes & 128) != 0
    if sizeCodedSize == 1:
        uncompressedSize = source[src_p]
        compressedSize = source[src_p + sizeCodedSize]
    elif sizeCodedSize == 2:
        uncompressedSize = _peek2(source, src_p)
        compressedSize = _peek2(source, src_p + sizeCodedSize)
    elif sizeCodedSize == 4:
        uncompressedSize = _peek4(source, src_p)
        compressedSize = _peek4(source, src_p + sizeCodedSize)
    else:
        return RESULT_ERROR_CORRUPTED_DATA, None, 0
    header = {
        'uncompressedSize': uncompressedSize,
        'compressedSize': compressedSize,
        'version': version,
        'isStored': isStored,
    }
    return RESULT_OK, header, headerSize

def _getCompressionInfo(source, sourceOffset, sourceSize):
    result, header, headerSize = _decodeHeader(source, sourceOffset, sourceSize)
    if result != RESULT_OK: return result, None
    return RESULT_OK, {
        'uncompressedSize': header['uncompressedSize'],
        'compressedSize': header['compressedSize'],
        'version': header['version'],
    }

def _decompress(source, sourceOffset, sourceSize, destination, destinationOffset, destinationSize) -> int:
    src_0 = sourceOffset
    dst_0 = destinationOffset
    src_p = src_0
    dst_p = dst_0
    result, header, headerSize = _decodeHeader(source, sourceOffset, sourceSize)
    if result != RESULT_OK: return result
    src_p += headerSize
    if header['version'] != VERSION: return RESULT_ERROR_UNSUPPORTED_VERSION
    if sourceSize < header['compressedSize'] or destinationSize < header['uncompressedSize']:
        return RESULT_ERROR_BUFFER_TOO_SMALL
    uncompressedSize = header['uncompressedSize']
    if header['isStored']:
        destination[dst_0:dst_0 + uncompressedSize] = source[src_p:src_p + uncompressedSize]
        return RESULT_OK
    src_end = src_0 + header['compressedSize']
    dst_end = dst_0 + uncompressedSize
    outputTail = (dst_end - TAIL_LENGTH) if uncompressedSize > TAIL_LENGTH else dst_0
    controlWord = 1
    while True:
        if src_p + 2 * WORD_SIZE > src_end: return RESULT_ERROR_CORRUPTED_DATA
        if controlWord == 1:
            controlWord = _peek4(source, src_p)
            src_p += WORD_SIZE
        if (controlWord & 1) == 0:
            if dst_p < outputTail:
                destination[dst_p:dst_p + WORD_SIZE] = source[src_p:src_p + WORD_SIZE]
                runLength = LITERAL_RUN_LENGTH_TABLE[controlWord & 0xf]
                src_p += runLength
                dst_p += runLength
                controlWord >>= runLength
            else:
                while dst_p < dst_end:
                    if src_p + WORD_SIZE + 1 > src_end: return RESULT_ERROR_CORRUPTED_DATA
                    if controlWord == 1:
                        controlWord = _peek4(source, src_p)
                        src_p += WORD_SIZE
                    destination[dst_p] = source[src_p]
                    dst_p += 1
                    src_p += 1
                    controlWord >>= 1
                return RESULT_OK
        else:
            w = _peek4(source, src_p)
            u = w & 7
            mask, offsetShift, lengthMask, lengthShift, size = LUT[u]
            matchOffset = (w & mask) >> offsetShift
            matchLength = ((w >> lengthShift) & lengthMask) + MIN_MATCH_LENGTH
            src_p += size
            matchString = dst_p - matchOffset
            if matchString < dst_0 or dst_p + matchLength > outputTail:
                return RESULT_ERROR_CORRUPTED_DATA
            i = 0
            if matchOffset < WORD_SIZE:
                while True:
                    destination[dst_p + i] = destination[matchString + i]
                    i += 1
                    if i >= 3: break
                matchString -= 2 + (matchOffset & 1)
            while True:
                destination[dst_p + i:dst_p + i + WORD_SIZE] = destination[matchString + i:matchString + i + WORD_SIZE]
                i += WORD_SIZE
                if i >= matchLength: break
            dst_p += matchLength
            controlWord >>= 1

class DobozDecoder:
    VERSION = VERSION
    WORD_SIZE = WORD_SIZE
    MIN_MATCH_LENGTH = MIN_MATCH_LENGTH
    TAIL_LENGTH = TAIL_LENGTH

    @staticmethod
    def uncompressedLength(input, inputOffset, inputLength) -> int:
        inputLength, _ = _checkArguments(input, inputOffset, inputLength)
        result, info = _getCompressionInfo(input, inputOffset, inputLength)
        if result != RESULT_OK: raise Exception('Corrupted input data')
        return info['uncompressedSize']

    @staticmethod
    def decode(input, inputOffset, inputLength, output=None, outputOffset=0, outputLength=-1):
        if output is None:
            inputLength, _ = _checkArguments(input, inputOffset, inputLength)
            result, info = _getCompressionInfo(input, inputOffset, inputLength)
            if result != RESULT_OK: raise Exception('Corrupted input data')
            outputLength = info['uncompressedSize']
            decoded = bytearray(outputLength)
            if _decompress(input, inputOffset, inputLength, decoded, 0, outputLength) != RESULT_OK:
                raise Exception('Corrupted data')
            return bytes(decoded)
        if output is None: raise Exception('ArgumentNullException: output')
        inputLength, outputLength = _checkArguments(input, inputOffset, inputLength, output, outputOffset, outputLength)
        result, info = _getCompressionInfo(input, inputOffset, inputLength)
        if result != RESULT_OK: raise Exception('Corrupted input data')
        if outputLength < info['uncompressedSize']: raise Exception('Output buffer is too small')
        outputLength = info['uncompressedSize']
        if _decompress(input, inputOffset, inputLength, output, outputOffset, outputLength) != RESULT_OK:
            raise Exception('Corrupted data')
        return outputLength
