#!/usr/bin/env python3
"""Decode actual rasterized C# outputs with the separate zxing-cpp reader.

This does not generate fixtures or substitute a Python encoding for the C# implementation.
Rasterize exported SVG files without cropping quiet zones, then supply PNG images here.
Requires Pillow and zxing-cpp. Passing is not a hardware scanner/physical print test.
"""
import argparse
import hashlib
import re
from pathlib import Path


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--barcode', type=Path, required=True, help='Actual Code 128 output rasterized to PNG')
    parser.add_argument('--qr', type=Path, required=True, help='Actual QR output rasterized to PNG')
    parser.add_argument('--expected', required=True, help='Original internal payload, not a URL')
    args = parser.parse_args()
    if not re.fullmatch(r'JJ1:(PRODUCT|INVENTORY|ORDER|PACKAGE|DISPATCH|PRODUCTDOCUMENT):[0-9A-F]{32}', args.expected):
        parser.error('Expected value must be a canonical opaque JJ1 identifier.')
    if args.expected.endswith('0' * 32):
        parser.error('Empty record identity is not allowed.')
    try:
        import zxingcpp
        from PIL import Image
    except ImportError:
        parser.exit(2, 'Install Pillow and zxing-cpp in a separate verification environment. No images were verified.\n')
    Image.MAX_IMAGE_PIXELS = 40_000_000
    for path, expected_format in ((args.barcode, zxingcpp.BarcodeFormat.Code128), (args.qr, zxingcpp.BarcodeFormat.QRCode)):
        if path.suffix.lower() != '.png' or not path.is_file() or path.stat().st_size > 25 * 1024 * 1024:
            parser.exit(1, 'Expected an existing PNG no larger than 25 MiB.\n')
        with Image.open(path) as image:
            if image.format != 'PNG' or image.width * image.height > 40_000_000:
                parser.exit(1, 'Unsupported or oversized verification image.\n')
            results = zxingcpp.read_barcodes(image.convert('RGB'))
        if len(results) != 1 or results[0].format != expected_format or results[0].text != args.expected:
            parser.exit(1, f'FAIL: exact format/payload match not established for {path.name}\n')
        digest = hashlib.sha256(path.read_bytes()).hexdigest()
        print(f'PASS: {path.name} decoded as {expected_format}; SHA256={digest}')
    print('Both supplied images decoded. C# build, source provenance, retail registration and print compatibility are separate checks.')


if __name__ == '__main__':
    main()
