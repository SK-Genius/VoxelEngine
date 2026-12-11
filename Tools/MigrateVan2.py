"""Migrate VAN2 files from the original 41-byte header to the 35-byte header."""

import argparse
import math
import os
from pathlib import Path
import struct
import sys
import tempfile


OLD_HEADER_SIZE = 41
HEADER_SIZE = 35
FRAME = struct.Struct("<Bi")


def has_frames(data, start, count):
    """Check frame boundaries and references without decoding any voxel data."""
    if not 0 < count <= (len(data) - start) // (FRAME.size + 1):
        return False
    for index in range(count):
        if start + FRAME.size >= len(data):
            return False
        reference, length = FRAME.unpack_from(data, start)
        if reference > index or length <= 0:
            return False
        start += FRAME.size + length
    return start == len(data)


def convert(data):
    if len(data) < HEADER_SIZE or data[:4] != b"VAN2":
        raise ValueError("Expected VAN2")
    x, y, z, fps, mode, count, first, second, smooth = struct.unpack_from("<3HfBi3B", data, 4)
    if (x != y or y != z or x < 1 or x > 256 or x & (x - 1)
            or not math.isfinite(fps) or fps <= 0 or mode > 3
            or not (1 <= first <= 125 and 1 <= second <= 125) or smooth > 5):
        raise ValueError("Invalid cube or playback metadata")
    sizes = struct.unpack_from("<3H", data, 22)
    box = struct.unpack_from("<3h", data, 28)
    empty = sizes == (0, 0, 0)
    if data[34] > 1 or (not empty and not all(0 < size <= x for size in sizes)):
        raise ValueError("Invalid box size or origin flag")

    old_box_valid = box == (0, 0, 0) if empty else all(
        0 <= minimum + x // 2 <= x - size for minimum, size in zip(box, sizes)
    )
    old_layout = old_box_valid and has_frames(data, OLD_HEADER_SIZE, count)
    new_layout = has_frames(data, HEADER_SIZE, count)
    if old_layout and new_layout:
        raise ValueError("Ambiguous header length")
    if new_layout:
        return None
    if not old_layout:
        raise ValueError("Invalid 41-byte VAN2 header or frame lengths")

    origin = struct.unpack_from("<3h", data, HEADER_SIZE)
    offset = tuple(minimum - anchor for minimum, anchor in zip(box, origin))
    if any(not -32768 <= value <= 32767 for value in offset):
        raise ValueError("Bounding box offset exceeds Int16")
    return data[:28] + struct.pack("<3h", *offset) + data[34:35] + data[OLD_HEADER_SIZE:]


def replace(path, original, converted, backup):
    if backup is not None:
        backup.parent.mkdir(parents=True, exist_ok=True)
        try:
            with backup.open("xb") as stream:
                stream.write(original)
        except FileExistsError:
            if backup.read_bytes() != original:
                raise ValueError(f"Different backup already exists at {backup}")

    with tempfile.NamedTemporaryFile(dir=path.parent, suffix=".tmp", delete=False) as stream:
        temporary = Path(stream.name)
    try:
        temporary.write_bytes(converted)
        if path.read_bytes() != original:
            raise ValueError("File changed during migration")
        os.replace(temporary, path)
    finally:
        temporary.unlink(missing_ok=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("path", type=Path, help="a .van file or the directory to migrate recursively")
    parser.add_argument("--backup", type=Path, help="keep originals in this separate directory")
    arguments = parser.parse_args()
    path = arguments.path.resolve()
    if path.is_file() and path.suffix.lower() == ".van":
        root = path.parent
        files = [path]
    elif path.is_dir():
        root = path
        files = (item for item in path.rglob("*") if item.suffix.lower() == ".van" and item.is_file())
    else:
        parser.error("Expected an existing .van file or directory")
    backup_root = arguments.backup.resolve() if arguments.backup else None
    if path.is_dir() and backup_root is not None and backup_root.is_relative_to(root):
        parser.error("--backup must be outside the directory being migrated")

    migrated = current = failed = 0
    for file in files:
        try:
            original = file.read_bytes()
            converted = convert(original)
            if converted is None:
                current += 1
                continue
            backup = backup_root / file.relative_to(root) if backup_root else None
            if backup == file:
                raise ValueError("Backup and source paths must differ")
            replace(file, original, converted, backup)
            migrated += 1
        except (OSError, ValueError) as error:
            print(f"{file}: {error}", file=sys.stderr)
            failed += 1
    print(f"Migrated: {migrated}, already current: {current}, errors: {failed}")
    return int(failed != 0)


if __name__ == "__main__":
    sys.exit(main())
