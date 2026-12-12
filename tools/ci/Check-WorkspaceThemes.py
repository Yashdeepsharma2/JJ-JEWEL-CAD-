#!/usr/bin/env python3
"""Check shipped theme token parity and primary-button normal/hover text contrast.
Static resource regression only; not a replacement for Windows accessibility QA.
"""
from pathlib import Path
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
CUSTOMER = ROOT / "src/Desktop/JJ.JewelCad.Customer"
X = "{http://schemas.microsoft.com/winfx/2006/xaml}Key"
W = "{http://schemas.microsoft.com/winfx/2006/xaml/presentation}"


def luminance(color):
    assert len(color) == 9 and color.startswith("#FF"), color
    rgb = [int(color[i:i + 2], 16) / 255 for i in (3, 5, 7)]
    linear = [v / 12.92 if v <= .04045 else ((v + .055) / 1.055) ** 2.4 for v in rgb]
    return sum(a * b for a, b in zip(linear, (.2126, .7152, .0722)))


def contrast(a, b):
    low, high = sorted((luminance(a), luminance(b)))
    return (high + .05) / (low + .05)


def main():
    app = ET.parse(CUSTOMER / "App.xaml")
    style = next(e for e in app.iter(W + "Style") if e.get(X) == "PrimaryButton")
    assert any(e.get("Property") == "Foreground" and e.get("Value") == "{DynamicResource AppBackgroundBrush}"
               for e in style.findall(W + "Setter")), "Normal foreground changed; update contrast check"
    trigger = next(e for e in style.iter(W + "Trigger") if e.get("Property") == "IsMouseOver")
    assert trigger.get("Value") == "True"
    assert any(e.get("Property") == "Foreground" and e.get("Value") == "{DynamicResource TextBrush}"
               for e in trigger), "Primary hover text must follow selection surface"
    base = next(e for e in app.iter(W + "Style") if e.get("TargetType") == "Button" and e.get(X) is None)
    assert any(t.get("Property") == "IsMouseOver" and any(
        c.get("Property") == "Background" and c.get("Value") == "{DynamicResource SelectionBrush}"
        for c in t) for t in base.iter(W + "Trigger")), "Hover surface changed; update contrast check"
    keys = None
    for name in ("Dark", "Light", "HighContrast"):
        resources = ET.parse(CUSTOMER / "Themes" / (name + ".xaml")).getroot()
        tokens = {e.get(X): e.get("Color") for e in resources}
        assert len(tokens) == len(resources), "Duplicate theme token"
        if keys is None:
            keys = set(tokens)
        assert set(tokens) == keys, "Theme token mismatch"
        normal = contrast(tokens["AppBackgroundBrush"], tokens["AccentBrush"])
        hover = contrast(tokens["TextBrush"], tokens["SelectionBrush"])
        assert normal >= 4.5 and hover >= 4.5, (name, normal, hover)
        print(f"PASS {name}: normal {normal:.2f}:1, hover {hover:.2f}:1; token parity")


if __name__ == "__main__":
    main()
