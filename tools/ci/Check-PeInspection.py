#!/usr/bin/env python3
import hashlib
from pathlib import Path
import struct
import sys
import tempfile
import unittest
sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import inspect_pe as pe


def fixture(machine=0x8664, flags=None):
    data = bytearray(1024)
    data[:2] = b'MZ'
    struct.pack_into('<I', data, 60, 128)
    data[128:132] = b'PE\0\0'
    plus = machine != 0x14c
    size = 240 if plus else 224
    struct.pack_into('<HH', data, 132, machine, 1)
    struct.pack_into('<HH', data, 148, size, 0x2000)
    struct.pack_into('<H', data, 152, 0x20b if plus else 0x10b)
    directories = 112 if plus else 96
    struct.pack_into('<I', data, 152 + directories - 4, 16)
    table = 152 + size
    struct.pack_into('<IIII', data, table + 8, 512, 0x2000, 512, 512)
    if flags is not None:
        struct.pack_into('<II', data, 152 + directories + 14 * 8, 0x2000, 72)
        struct.pack_into('<I', data, 512, 72)
        struct.pack_into('<I', data, 528, flags)
    return data


class PeChecks(unittest.TestCase):
    def test_native_architectures(self):
        for machine, expected in [(0x8664, 'x64'), (0x14c, 'x86'), (0xaa64, 'arm64')]:
            self.assertEqual(pe.parse(fixture(machine))['machine'], expected)
            self.assertFalse(pe.parse(fixture(machine))['managed'])

    def test_managed_flags_not_confused_with_native_x86(self):
        anycpu = pe.parse(fixture(0x14c, 1))
        self.assertTrue(anycpu['managed'] and anycpu['ilOnly'])
        self.assertFalse(anycpu['requires32Bit'])
        self.assertTrue(pe.parse(fixture(0x14c, 3))['requires32Bit'])
        self.assertTrue(pe.parse(fixture(0x14c, 0x20001))['prefers32Bit'])

    def test_truncated_and_malformed(self):
        for data in [b'bad', fixture()[:150], fixture()[:450]]:
            with self.assertRaises(ValueError): pe.parse(data)
        data = fixture(0x14c, 1)
        struct.pack_into('<II', data, 152 + 96 + 14 * 8, 0x999999, 72)
        with self.assertRaises(ValueError): pe.parse(data)

    def test_source_bytes_and_hash_preserved(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / 'synthetic.dll'
            data = fixture()
            path.write_bytes(data)
            result = pe.inspect(path)
            self.assertEqual(result['sha256'], hashlib.sha256(data).hexdigest())
            self.assertEqual(path.read_bytes(), data)
            link = Path(folder) / 'link.dll'
            link.symlink_to(path)
            with self.assertRaises(ValueError): pe.inspect(link)

    def test_cli_size_and_ambiguous_mapping_refused(self):
        data = fixture(0x14c, 1)
        struct.pack_into('<I', data, 512, 16)
        with self.assertRaises(ValueError): pe.parse(data)
        data = fixture(0x14c, 1)
        struct.pack_into('<H', data, 134, 2)
        table = 152 + 224
        data[table + 40:table + 80] = data[table:table + 40]
        with self.assertRaises(ValueError): pe.parse(data)

    def test_budget_and_unknown_machine(self):
        data = fixture()
        struct.pack_into('<H', data, 134, 97)
        with self.assertRaises(ValueError): pe.parse(data)
        self.assertEqual(pe.parse(fixture(0xffff))['machine'], 'unknown')


if __name__ == '__main__': unittest.main()
