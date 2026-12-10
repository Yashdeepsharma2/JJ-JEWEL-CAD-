#!/usr/bin/env python3
"""Read-only PE architecture metadata; never loads code or proves compatibility."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import stat
import struct
import sys

MAX_BYTES = 64 * 1024 * 1024


def parse(data):
    def unpack(fmt, offset):
        if offset < 0 or offset + struct.calcsize(fmt) > len(data):
            raise ValueError('Truncated PE metadata.')
        return struct.unpack_from(fmt, data, offset)
    if data[:2] != b'MZ':
        raise ValueError('DOS header missing.')
    pe, = unpack('<I', 60)
    if pe < 64 or pe > 1024 * 1024 or data[pe:pe + 4] != b'PE\0\0':
        raise ValueError('PE header missing or outside budget.')
    machine, sections = unpack('<HH', pe + 4)
    optional_size, characteristics = unpack('<HH', pe + 20)
    if not 1 <= sections <= 96:
        raise ValueError('Section count outside budget.')
    optional = pe + 24
    magic, = unpack('<H', optional)
    if magic not in (0x10b, 0x20b):
        raise ValueError('Unsupported optional header.')
    directories = 96 if magic == 0x10b else 112
    if optional_size < directories or optional + optional_size + sections * 40 > len(data):
        raise ValueError('Incomplete optional header/section table.')
    count, = unpack('<I', optional + directories - 4)
    if count > (optional_size - directories) // 8:
        raise ValueError('Data directories exceed optional header.')
    table = optional + optional_size
    ranges = []
    for i in range(sections):
        virtual_size, rva, raw_size, raw = unpack('<IIII', table + i * 40 + 8)
        if raw_size and (raw + raw_size > len(data) or raw < table + sections * 40):
            raise ValueError('Invalid section file range.')
        ranges.append((rva, virtual_size, raw, raw_size))
    flags = None
    if count > 14:
        cli_rva, cli_size = unpack('<II', optional + directories + 14 * 8)
        if bool(cli_rva) != bool(cli_size):
            raise ValueError('Incomplete CLI directory.')
        if cli_rva:
            matches = [(raw + cli_rva - rva, size - (cli_rva - rva))
                       for rva, virtual, raw, size in ranges
                       if rva <= cli_rva and cli_rva - rva < size]
            if len(matches) != 1 or cli_size < 72 or matches[0][1] < 72:
                raise ValueError('CLI header not uniquely backed by section bytes.')
            offset = matches[0][0]
            header_size, = unpack('<I', offset)
            if header_size < 72 or header_size > cli_size or header_size > matches[0][1]:
                raise ValueError('Invalid CLI header size.')
            flags, = unpack('<I', offset + 16)
    machine_name = {0x14c: 'x86', 0x8664: 'x64', 0xaa64: 'arm64'}.get(machine, 'unknown')
    il_only = flags is not None and bool(flags & 1)
    requires_32 = flags is not None and bool(flags & 2)
    prefers_32 = flags is not None and bool(flags & 0x20000)
    architecture = 'requires separate platform assessment'
    if machine == 0x8664 and magic == 0x20b and not requires_32:
        architecture = 'x64 PE image'
    elif machine == 0x14c and magic == 0x10b:
        architecture = ('IL-only, no 32-bit-required flag' if il_only and not requires_32
                        else 'x86/native or 32-bit-required image')
    return dict(machine=machine_name, machineCode=hex(machine), pe32Plus=magic == 0x20b,
                isDll=bool(characteristics & 0x2000), managed=flags is not None,
                cliFlags=hex(flags) if flags is not None else None,
                ilOnly=il_only, requires32Bit=requires_32, prefers32Bit=prefers_32,
                architectureObservation=architecture,
                limitation='Header metadata only. Not assembly identity/version, API/ABI, dependencies, trust, licensing, loadability or Rhino compatibility verification.')


def inspect(path):
    path = Path(path)
    if path.suffix.lower() not in ('.dll', '.exe', '.rhp'):
        raise ValueError('Choose a DLL, EXE or RHP.')
    before = path.lstat()
    if not stat.S_ISREG(before.st_mode) or not 0 < before.st_size <= MAX_BYTES:
        raise ValueError('Choose a regular non-symlink file within 64 MiB.')
    with os.fdopen(os.open(path, os.O_RDONLY | getattr(os, 'O_BINARY', 0) | getattr(os, 'O_NOFOLLOW', 0)), 'rb') as stream:
        opened = os.fstat(stream.fileno())
        data = stream.read(MAX_BYTES + 1)
        after = os.fstat(stream.fileno())
    identity = lambda s: (s.st_dev, s.st_ino, s.st_size, s.st_mtime_ns, s.st_ctime_ns)
    if len(data) > MAX_BYTES or any(identity(s) != identity(before) for s in [opened, after, path.lstat()]):
        raise ValueError('File changed during inspection.')
    result = parse(data)
    result['sha256'] = hashlib.sha256(data).hexdigest()
    return result


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('file', type=Path)
    args = parser.parse_args()
    try:
        print(json.dumps(inspect(args.file), indent=2))
    except (ValueError, OSError) as error:
        print(type(error).__name__ + ': PE inspection refused.', file=sys.stderr)
        sys.exit(1)
