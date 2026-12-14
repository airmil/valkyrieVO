"""Package a Unix desktop player with its executable permissions."""

import argparse
import io
from pathlib import Path
import plistlib
import tarfile


def package_linux(source, output):
    narration = source / "valkyrievo_Data" / "StreamingAssets" / "Narration"
    piper = narration / "piper_linux_x86_64.tar.gz"
    root = source.name
    piper_entry = f"{root}/{piper.relative_to(source).as_posix()}"
    narration_entry = f"{root}/{narration.relative_to(source).as_posix()}"

    def player_entry(entry):
        if entry.name == piper_entry:
            return None
        # The Linux Firebase library requires AES-NI and Crashlytics runs only on Android.
        if entry.name.startswith(f"{root}/valkyrievo_Data/Plugins/FirebaseCppApp-") and entry.name.endswith(".so"):
            return None
        if entry.name == f"{root}/valkyrievo":
            entry.mode |= 0o111
        return entry

    if not (source / "valkyrievo").is_file():
        raise FileNotFoundError(source / "valkyrievo")

    temporary = output.with_name(output.name + ".tmp")
    try:
        with tarfile.open(piper, "r:gz") as runtime, tarfile.open(temporary, "w:gz") as archive:
            archive.add(source, arcname=root, filter=player_entry)
            for entry in runtime:
                content = runtime.extractfile(entry) if entry.isfile() else None
                entry.name = f"{narration_entry}/{entry.name}"
                archive.addfile(entry, content)
        temporary.replace(output)
    finally:
        temporary.unlink(missing_ok=True)


def package_mac(source, output):
    info_path = source / "Contents" / "Info.plist"
    info_data = info_path.read_bytes()
    info = plistlib.loads(info_data)
    executable = info["CFBundleExecutable"]
    player = source / "Contents" / "MacOS" / executable
    if not player.is_file():
        raise FileNotFoundError(player)

    entry_prefix = f"{source.name}/Contents"
    info_entry = f"{entry_prefix}/Info.plist"
    player_entry = f"{entry_prefix}/MacOS/{executable}"
    info["CFBundleExecutable"] = source.stem
    plist_format = plistlib.FMT_BINARY if info_data.startswith(b"bplist00") else plistlib.FMT_XML
    updated_info = plistlib.dumps(info, fmt=plist_format)

    def app_entry(entry):
        if entry.name == info_entry:
            return None
        if entry.name == player_entry:
            entry.name = f"{entry_prefix}/MacOS/{source.stem}"
            entry.mode |= 0o111
        return entry

    temporary = output.with_name(output.name + ".tmp")
    try:
        with tarfile.open(temporary, "w:gz") as archive:
            archive.add(source, arcname=source.name, filter=app_entry)
            info_member = archive.gettarinfo(info_path, arcname=info_entry)
            info_member.size = len(updated_info)
            archive.addfile(info_member, io.BytesIO(updated_info))
        temporary.replace(output)
    finally:
        temporary.unlink(missing_ok=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("platform", choices=("linux", "mac"))
    parser.add_argument("source", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    package = package_linux if args.platform == "linux" else package_mac
    package(args.source, args.output)
