#!/usr/bin/env python3
"""Remap ripped UnityEngine.UI.dll / Unity.TextMeshPro.dll script refs to the
com.unity.ugui package source-script GUIDs across scenes/prefabs/assets."""
import os, re, struct, subprocess, sys

RIPPED_UI = "d3e719b59ab71ba3f6b398058c866280"
RIPPED_TMP = "67dfb1fdfb2b407222eda8e23ac8b724"
UGUI = "/home/user/Unity/Hub/Editor/6000.5.10f1/Editor/Data/Resources/PackageManager/BuiltInPackages/com.unity.ugui/Runtime"

def md4(msg: bytes) -> bytes:
    def lrot(x, n): return ((x << n) | (x >> (32 - n))) & 0xffffffff
    A, B, C, D = 0x67452301, 0xefcdab89, 0x98badcfe, 0x10325476
    ml = len(msg) * 8
    msg = bytearray(msg); msg.append(0x80)
    while len(msg) % 64 != 56: msg.append(0)
    msg += struct.pack('<Q', ml)
    for off in range(0, len(msg), 64):
        X = list(struct.unpack('<16I', msg[off:off+64]))
        a, b, c, d = A, B, C, D
        F = lambda x, y, z: (x & y) | (~x & z)
        G = lambda x, y, z: (x & y) | (x & z) | (y & z)
        H = lambda x, y, z: x ^ y ^ z
        for i in (0, 4, 8, 12):
            a = lrot((a + F(b, c, d) + X[i]) & 0xffffffff, 3)
            d = lrot((d + F(a, b, c) + X[i+1]) & 0xffffffff, 7)
            c = lrot((c + F(d, a, b) + X[i+2]) & 0xffffffff, 11)
            b = lrot((b + F(c, d, a) + X[i+3]) & 0xffffffff, 19)
        for i in (0, 1, 2, 3):
            a = lrot((a + G(b, c, d) + X[i] + 0x5a827999) & 0xffffffff, 3)
            d = lrot((d + G(a, b, c) + X[i+4] + 0x5a827999) & 0xffffffff, 5)
            c = lrot((c + G(d, a, b) + X[i+8] + 0x5a827999) & 0xffffffff, 9)
            b = lrot((b + G(c, d, a) + X[i+12] + 0x5a827999) & 0xffffffff, 13)
        for i in (0, 2, 1, 3):
            a = lrot((a + H(b, c, d) + X[i] + 0x6ed9eba1) & 0xffffffff, 3)
            d = lrot((d + H(a, b, c) + X[i+8] + 0x6ed9eba1) & 0xffffffff, 9)
            c = lrot((c + H(d, a, b) + X[i+4] + 0x6ed9eba1) & 0xffffffff, 11)
            b = lrot((b + H(c, d, a) + X[i+12] + 0x6ed9eba1) & 0xffffffff, 15)
        A = (A + a) & 0xffffffff; B = (B + b) & 0xffffffff
        C = (C + c) & 0xffffffff; D = (D + d) & 0xffffffff
    return struct.pack('<4I', A, B, C, D)

def file_id(ns: str, cls: str) -> int:
    return struct.unpack('<i', md4(('s\x00\x00\x00' + ns + cls).encode('utf-8'))[:4])[0]

def guid_of(subdir: str, cls: str):
    for root, _, files in os.walk(os.path.join(UGUI, subdir)):
        if cls + ".cs.meta" in files:
            with open(os.path.join(root, cls + ".cs.meta")) as f:
                m = re.search(r'guid:\s*(\w+)', f.read())
                if m: return m.group(1)
    return None

# Enumerate every public class name from package source per namespace
def classes(subdir):
    out = set()
    for root, _, files in os.walk(os.path.join(UGUI, subdir)):
        for fn in files:
            if fn.endswith('.cs.meta'):
                out.add(fn[:-8])
    return out

def build_map(ns, ripped_guid, subdir):
    # fileID(int) -> (11500000, package_guid)
    m = {}
    collisions = {}
    for cls in classes(subdir):
        fid = file_id(ns, cls)
        g = guid_of(subdir, cls)
        if g is None:
            continue
        if fid in m and m[fid][1] != g:
            collisions.setdefault(fid, [m[fid]]).append((cls, g))
        m[fid] = (cls, g)
    return m, collisions

ui_map, ui_col = build_map("UnityEngine.UI", RIPPED_UI, "UGUI")
tmp_map, tmp_col = build_map("TMPro", RIPPED_TMP, "TMP")

if ui_col or tmp_col:
    print("WARNING fileID collisions:", ui_col, tmp_col)

def collect_files():
    res = subprocess.run(
        ["grep", "-rlE", f"{RIPPED_UI}|{RIPPED_TMP}", "Assets",
         "--include=*.unity", "--include=*.prefab", "--include=*.asset"],
        capture_output=True, text=True)
    return [l for l in res.stdout.splitlines() if l.strip()]

pat_ui = re.compile(r'fileID:\s*(-?\d+),\s*guid:\s*' + RIPPED_UI + r',\s*type:\s*3')
pat_tmp = re.compile(r'fileID:\s*(-?\d+),\s*guid:\s*' + RIPPED_TMP + r',\s*type:\s*3')

unmapped = {}
changed_files = 0
total_sub = 0
for path in collect_files():
    with open(path, 'r', encoding='utf-8', errors='surrogateescape') as f:
        text = f.read()
    orig = text

    def repl_ui(mo):
        global total_sub
        fid = int(mo.group(1))
        if fid in ui_map:
            total_sub += 1
            return f"fileID: 11500000, guid: {ui_map[fid][1]}, type: 3"
        unmapped.setdefault(('UI', fid), 0)
        unmapped[('UI', fid)] += 1
        return mo.group(0)

    def repl_tmp(mo):
        global total_sub
        fid = int(mo.group(1))
        if fid in tmp_map:
            total_sub += 1
            return f"fileID: 11500000, guid: {tmp_map[fid][1]}, type: 3"
        unmapped.setdefault(('TMP', fid), 0)
        unmapped[('TMP', fid)] += 1
        return mo.group(0)

    text = pat_ui.sub(repl_ui, text)
    text = pat_tmp.sub(repl_tmp, text)
    if text != orig:
        with open(path, 'w', encoding='utf-8', errors='surrogateescape') as f:
            f.write(text)
        changed_files += 1

print(f"changed_files={changed_files} substitutions={total_sub}")
if unmapped:
    print("UNMAPPED fileIDs (left untouched):")
    for (kind, fid), n in sorted(unmapped.items(), key=lambda x: -x[1]):
        print(f"  {kind} {fid} x{n}")
else:
    print("All UI/TMP refs mapped.")
