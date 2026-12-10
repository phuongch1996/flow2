"""Pack the original RGB swatches and pixel indices alongside the space silhouettes."""
import base64
from pathlib import Path
import struct
import zlib

RES = Path(__file__).resolve().parents[1] / 'Assets/Resources'


def main():
    records = []
    for page in range(8):
        name = 'spaceAtlas' + (str(page) if page else '') + '.png'
        png = (RES/'PantryUI'/name).read_bytes()
        off = 8
        stream = bytearray()
        while off < len(png):
            n, tag = struct.unpack_from('>I4s', png, off)
            data = png[off+8:off+8+n]
            if tag == b'IHDR':
                assert struct.unpack('>IIBBBBB', data) == (1024, 1024, 8, 6, 0, 0, 0)
            if tag == b'IDAT':
                stream.extend(data)
            off += n+12
        raw = zlib.decompress(stream)
        stride = 4097
        assert not any(raw[::stride]), 'Expected unfiltered RGBA from make-space-art.py'
        for slot in range(min(256, 2033 - page*256)):
            x, y = slot % 16 * 256 + 1, slot // 16 * 64
            pixels = b''.join(raw[j*stride+x:j*stride+x+256] for j in range(y, y+64))
            colors = {}
            indices = bytearray()
            for i in range(0, len(pixels), 4):
                color = pixels[i:i+3]
                indices.append(colors.setdefault(color,len(colors)) if pixels[i+3] else 255)
            records.append(','.join(c.hex() for c in colors) + '|' +
                           base64.b64encode(zlib.compress(indices,9)[2:-4]).decode())
    (RES/'PantrySpacePigments.txt').write_text('\n'.join(records)+'\n')


if __name__ == '__main__':
    main()
