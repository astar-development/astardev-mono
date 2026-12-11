# Makes full-exif.jpg, no-exif.png and header.heic: python3 -I make_fixtures.py <folder> (needs Pillow).
# header.heic is a hand-built HEIF container (ftyp, meta with ispe and an Exif item, mdat) with no coded image: enough for metadata.
# The other fixtures came from ImageMagick:
#   magick -size 8x8 xc:red -size 8x8 xc:blue -set delay 10 -loop 0 animated.gif
#   magick -size 8x8 xc:green still.gif
#   magick -size 8x8 xc:blue icon.ico
# vector.svg is a one-line empty SVG.
import struct, sys, io, os
from PIL import Image
out = sys.argv[1]

def apple_makernote(burst):
    value = burst.encode() + b"\0"
    header = b"Apple iOS\0\0\x01MM"
    ifd = struct.pack(">H", 1) + struct.pack(">HHII", 0x000B, 2, len(value), len(header) + 2 + 12 + 4) + struct.pack(">I", 0)
    return header + ifd + value

exif = Image.Exif()
exif[0x010F] = "Apple"
exif[0x0110] = "iPhone 15 Pro"
exif[0x0112] = 6
sub = exif.get_ifd(0x8769)
sub[0x9003] = "2024:07:14 18:30:05"
sub[0x9011] = "+01:00"
sub[0x9291] = "042"
sub[0x927C] = apple_makernote("5A4E2D8C-1F3B-4C6D-9E7A-0B1C2D3E4F50")
gps = exif.get_ifd(0x8825)
gps[1] = "N"; gps[2] = (51.0, 30.0, 2.52)
gps[3] = "W"; gps[4] = (0.0, 7.0, 28.56)
Image.new("RGB", (16, 8), (200, 40, 40)).save(os.path.join(out, "full-exif.jpg"), quality=50, exif=exif)
Image.new("RGB", (12, 10), (40, 200, 40)).save(os.path.join(out, "no-exif.png"), optimize=True)

# A minimal HEIF container: primary hvc1 item (no coded data needed for metadata) with ispe 64x48 and an Exif item.
def box(kind, payload): return struct.pack(">I", 8 + len(payload)) + kind + payload
def full(kind, version, flags, payload): return box(kind, bytes([version]) + flags.to_bytes(3, "big") + payload)
e = Image.Exif(); e[0x010F] = "Apple"; e[0x0110] = "iPhone 12"
e.get_ifd(0x8769)[0x9003] = "2023:01:02 03:04:05"
tiff = e.tobytes()
if tiff.startswith(b"Exif\0\0"): tiff = tiff[6:]
exif_payload = struct.pack(">I", 6) + b"Exif\0\0" + tiff
ftyp = box(b"ftyp", b"heic" + struct.pack(">I", 0) + b"mif1heic")
hdlr = full(b"hdlr", 0, 0, struct.pack(">I", 0) + b"pict" + b"\0" * 12 + b"\0")
pitm = full(b"pitm", 0, 0, struct.pack(">H", 1))
infe1 = full(b"infe", 2, 0, struct.pack(">HH", 1, 0) + b"hvc1" + b"\0")
infe2 = full(b"infe", 2, 0, struct.pack(">HH", 2, 0) + b"Exif" + b"\0")
iinf = full(b"iinf", 0, 0, struct.pack(">H", 2) + infe1 + infe2)
ispe = full(b"ispe", 0, 0, struct.pack(">II", 64, 48))
iref = full(b"iref", 0, 0, box(b"cdsc", struct.pack(">HHH", 2, 1, 1)))
iprp = box(b"iprp", box(b"ipco", ispe) + full(b"ipma", 0, 0, struct.pack(">I", 1) + struct.pack(">HB", 1, 1) + bytes([0x81])))
def build(exif_offset):
    # iloc v0, offset_size 4, length_size 4, base_offset_size 0
    iloc = full(b"iloc", 0, 0, bytes([0x44, 0x00]) + struct.pack(">H", 1) + struct.pack(">HHH", 2, 0, 1) + struct.pack(">II", exif_offset, len(exif_payload)))
    meta = full(b"meta", 0, 0, hdlr + pitm + iloc + iinf + iref + iprp)
    return ftyp + meta
head = build(0)
data = build(len(head) + 8) + box(b"mdat", exif_payload)
open(os.path.join(out, "header.heic"), "wb").write(data)
