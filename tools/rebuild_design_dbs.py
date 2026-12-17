#!/usr/bin/env python3
"""Reconstruye las bases de diseño (design_dbs) de BrownDust II a partir de
common-dbdata.bin.

Formato descubierto en el cliente 2.40.16 (Assembly-CSharp.dll):
  - common-dbdata.bin es un ZIP con entradas cuyo nombre es SHA1("<db>_v1").
  - Cada entrada descomprimida es una base SQLite cifrada página a página.
  - clave AES: PBKDF2-HMAC-SHA1(password=SHA1("spdhdnlwmrpavmtm") en hex
    mayúsculas, salt=b"SQLite format 3\\0", iterations=2010, dkLen=32)
  - AES-256-CBC, IV=b"SQLite format 3\\0", una página de 4096 bytes por
    operación.

Uso:
    python tools/rebuild_design_dbs.py <common-dbdata.bin> <salida>
"""
import hashlib
import json
import os
import sqlite3
import sys
import zipfile

from cryptography.hazmat.primitives.ciphers import Cipher, algorithms, modes

PAGE_SIZE = 4096
SQLITE_HEADER = b"SQLite format 3\x00"
PASSWORD = b"spdhdnlwmrpavmtm"
ZIP_PASSWORD = hashlib.sha1(PASSWORD).hexdigest().upper().encode()
KEY = hashlib.pbkdf2_hmac("sha1", ZIP_PASSWORD, SQLITE_HEADER, 2010, 32)
IV = SQLITE_HEADER

# Bases que no siguen el patrón pack<N>_v1.
SPECIAL_NAMES = ("common", "block", "FieldObjectSceneData")
MAX_PACK_ID = 1_000_000


def entry_hash(name: str) -> str:
    return hashlib.sha1((name + "_v1").encode("utf-8")).hexdigest().upper()


def build_name_map(entry_names):
    candidates = {entry_hash(n): n + "_v1" for n in SPECIAL_NAMES}
    for n in range(MAX_PACK_ID + 1):
        candidates[entry_hash(f"pack{n}")] = f"pack{n}_v1"
    mapping = {}
    for h in entry_names:
        if h not in candidates:
            raise SystemExit(f"No se pudo resolver el nombre de la entrada {h}")
        mapping[h] = candidates[h]
    if len(mapping) != len(entry_names):
        raise SystemExit("Entradas duplicadas en el paquete")
    return mapping


def decrypt_entry(data: bytes) -> bytes:
    if len(data) % PAGE_SIZE:
        raise ValueError(f"Tamaño no alineado a {PAGE_SIZE}: {len(data)}")
    out = bytearray(len(data))
    for off in range(0, len(data), PAGE_SIZE):
        dec = Cipher(algorithms.AES(KEY), modes.CBC(IV)).decryptor()
        out[off:off + PAGE_SIZE] = dec.update(data[off:off + PAGE_SIZE]) + dec.finalize()
    return bytes(out)


def main():
    if len(sys.argv) != 3:
        raise SystemExit(__doc__)
    package, out_dir = sys.argv[1], sys.argv[2]
    os.makedirs(out_dir, exist_ok=True)
    with zipfile.ZipFile(package) as z:
        infos = {i.filename: i for i in z.infolist()}
        names = build_name_map(infos)
        manifest = {}
        for n, (h, info) in enumerate(sorted(infos.items()), 1):
            plain = decrypt_entry(z.read(info))
            name = names[h]
            out_path = os.path.join(out_dir, name + ".db")
            with open(out_path, "wb") as f:
                f.write(plain)
            con = sqlite3.connect("file:" + out_path + "?mode=ro", uri=True)
            try:
                result = con.execute("PRAGMA integrity_check").fetchone()[0]
            finally:
                con.close()
            if result != "ok":
                raise SystemExit(f"SQLite inválida: {name}: {result}")
            manifest[name] = {
                "zip_entry": h,
                "uncompressed_size": len(plain),
                "sha256": hashlib.sha256(plain).hexdigest(),
            }
            print(f"[{n}/{len(infos)}] {name}.db ({len(plain)} bytes) OK", flush=True)
    with open(os.path.join(out_dir, "manifest.json"), "w", encoding="utf-8") as f:
        json.dump(
            {
                "package": os.path.abspath(package),
                "package_size": os.path.getsize(package),
                "password_sha1": ZIP_PASSWORD.decode(),
                "aes_key_hex": KEY.hex(),
                "databases": manifest,
            },
            f,
            indent=2,
            sort_keys=True,
        )
    print(f"Listo: {len(manifest)} bases en {out_dir}")


if __name__ == "__main__":
    main()
