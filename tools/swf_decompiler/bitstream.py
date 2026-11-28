"""SWF bit-level and byte-level stream reader (SWF + AVM2 primitives)."""

from __future__ import annotations

import struct
from dataclasses import dataclass


@dataclass
class SwfRect:
    xmin: float
    xmax: float
    ymin: float
    ymax: float

    @property
    def width(self) -> float:
        return self.xmax - self.xmin

    @property
    def height(self) -> float:
        return self.ymax - self.ymin


@dataclass
class SwfMatrix:
    scale_x: float = 1.0
    scale_y: float = 1.0
    rotate_skew0: float = 0.0
    rotate_skew1: float = 0.0
    translate_x: float = 0.0
    translate_y: float = 0.0


class BitReader:
    """Bit/byte stream cursor supporting SWF bit-packed structures and AVM2 varints."""

    def __init__(self, data: bytes, pos: int = 0) -> None:
        self.data = data
        self.pos = pos
        self._bit_buf = 0
        self._bit_pos = 0

    @property
    def remaining(self) -> int:
        return max(0, len(self.data) - self.pos)

    def align(self) -> None:
        self._bit_buf = 0
        self._bit_pos = 0

    def read_bytes(self, n: int) -> bytes:
        self.align()
        end = min(len(self.data), self.pos + n)
        chunk = self.data[self.pos:end]
        self.pos = end
        return chunk

    def read_u8(self) -> int:
        self.align()
        if self.pos >= len(self.data):
            raise EOFError("Unexpected EOF reading u8")
        v = self.data[self.pos]
        self.pos += 1
        return v

    def read_s8(self) -> int:
        v = self.read_u8()
        return v - 256 if v >= 128 else v

    def read_u16(self) -> int:
        self.align()
        if self.pos + 2 > len(self.data):
            raise EOFError("Unexpected EOF reading u16")
        v = struct.unpack_from("<H", self.data, self.pos)[0]
        self.pos += 2
        return v

    def read_s16(self) -> int:
        self.align()
        if self.pos + 2 > len(self.data):
            raise EOFError("Unexpected EOF reading s16")
        v = struct.unpack_from("<h", self.data, self.pos)[0]
        self.pos += 2
        return v

    def read_u32(self) -> int:
        self.align()
        if self.pos + 4 > len(self.data):
            raise EOFError("Unexpected EOF reading u32")
        v = struct.unpack_from("<I", self.data, self.pos)[0]
        self.pos += 4
        return v

    def read_f64(self) -> float:
        self.align()
        if self.pos + 8 > len(self.data):
            raise EOFError("Unexpected EOF reading f64")
        v = struct.unpack_from("<d", self.data, self.pos)[0]
        self.pos += 8
        return v

    def read_cstr(self, encoding: str = "utf-8") -> str:
        self.align()
        nul = self.data.find(b"\x00", self.pos)
        if nul == -1:
            raw = self.data[self.pos:]
            self.pos = len(self.data)
        else:
            raw = self.data[self.pos:nul]
            self.pos = nul + 1
        return raw.decode(encoding, errors="replace")

    def read_ub(self, nbits: int) -> int:
        if nbits <= 0:
            return 0
        val = 0
        bits_needed = nbits
        while bits_needed > 0:
            if self._bit_pos == 0:
                if self.pos >= len(self.data):
                    raise EOFError("Unexpected EOF reading bitfield")
                self._bit_buf = self.data[self.pos]
                self.pos += 1
                self._bit_pos = 8
            take = min(bits_needed, self._bit_pos)
            shift = self._bit_pos - take
            chunk = (self._bit_buf >> shift) & ((1 << take) - 1)
            val = (val << take) | chunk
            self._bit_pos -= take
            bits_needed -= take
        return val

    def read_sb(self, nbits: int) -> int:
        if nbits <= 0:
            return 0
        u = self.read_ub(nbits)
        sign_bit = 1 << (nbits - 1)
        if u & sign_bit:
            u -= 1 << nbits
        return u

    def read_fb(self, nbits: int) -> float:
        return self.read_sb(nbits) / 65536.0

    def read_rect(self) -> SwfRect:
        self.align()
        nbits = self.read_ub(5)
        xmin = self.read_sb(nbits) / 20.0
        xmax = self.read_sb(nbits) / 20.0
        ymin = self.read_sb(nbits) / 20.0
        ymax = self.read_sb(nbits) / 20.0
        self.align()
        return SwfRect(xmin=xmin, xmax=xmax, ymin=ymin, ymax=ymax)

    def read_matrix(self) -> SwfMatrix:
        self.align()
        m = SwfMatrix()
        if self.read_ub(1):
            nb = self.read_ub(5)
            m.scale_x = self.read_fb(nb)
            m.scale_y = self.read_fb(nb)
        if self.read_ub(1):
            nb = self.read_ub(5)
            m.rotate_skew0 = self.read_fb(nb)
            m.rotate_skew1 = self.read_fb(nb)
        tb = self.read_ub(5)
        m.translate_x = self.read_sb(tb) / 20.0
        m.translate_y = self.read_sb(tb) / 20.0
        self.align()
        return m

    def read_cxform_with_alpha(self) -> dict[str, int]:
        self.align()
        has_add = self.read_ub(1)
        has_mul = self.read_ub(1)
        nbits = self.read_ub(4)
        res = {
            "rmul": 256, "gmul": 256, "bmul": 256, "amul": 256,
            "radd": 0, "gadd": 0, "badd": 0, "aadd": 0,
        }
        if has_mul:
            res["rmul"] = self.read_sb(nbits)
            res["gmul"] = self.read_sb(nbits)
            res["bmul"] = self.read_sb(nbits)
            res["amul"] = self.read_sb(nbits)
        if has_add:
            res["radd"] = self.read_sb(nbits)
            res["gadd"] = self.read_sb(nbits)
            res["badd"] = self.read_sb(nbits)
            res["aadd"] = self.read_sb(nbits)
        self.align()
        return res

    # AVM2 variable-length integer encodings
    def read_u30(self) -> int:
        res = 0
        for shift in (0, 7, 14, 21, 28):
            b = self.read_u8()
            res |= (b & 0x7F) << shift
            if not (b & 0x80):
                break
        return res & 0x3FFFFFFF

    def read_u32_var(self) -> int:
        res = 0
        for shift in (0, 7, 14, 21, 28):
            b = self.read_u8()
            res |= (b & 0x7F) << shift
            if not (b & 0x80):
                break
        return res & 0xFFFFFFFF

    def read_s32_var(self) -> int:
        u = self.read_u32_var()
        if u & 0x80000000:
            return u - 0x100000000
        return u

    def read_s24(self) -> int:
        b = self.read_bytes(3)
        if len(b) < 3:
            raise EOFError("Unexpected EOF reading s24")
        v = b[0] | (b[1] << 8) | (b[2] << 16)
        if v & 0x800000:
            v -= 0x1000000
        return v
