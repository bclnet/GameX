# Port of Compression.Lzf.Decompress from dotnet/Core/GameX/_LIB/Compression/Lzf.cs

class Lzf:
    @staticmethod
    def decompress(input, output) -> int:
        i = 0
        o = 0
        inputLength = len(input)
        outputLength = len(output)
        while i < inputLength:
            control = input[i]; i += 1
            if control < (1 << 5):
                length = control + 1
                if o + length > outputLength: raise Exception('InvalidOperationException')
                output[o:o + length] = input[i:i + length]
                i += length
                o += length
            else:
                length = control >> 5
                if length == 7:
                    length += input[i]; i += 1
                length += 2
                offset = (control & 0x1F) << 8
                offset |= input[i]; i += 1
                if o + length > outputLength: raise Exception('InvalidOperationException')
                offset = o - 1 - offset
                if offset < 0: raise Exception('InvalidOperationException')
                block = min(length, o - offset)
                output[o:o + block] = output[offset:offset + block]
                o += block
                offset += block
                length -= block
                while length > 0:
                    output[o] = output[offset]
                    o += 1
                    offset += 1
                    length -= 1
        return o
