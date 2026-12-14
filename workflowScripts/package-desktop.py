"""Package a Unix desktop player with its executable permissions."""

import argparse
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
    with (source / "Contents" / "Info.plist").open("rb") as info:
        executable = plistlib.load(info)["CFBundleExecutable"]

    player = source / "Contents" / "MacOS" / executable
    if not player.is_file():
        raise FileNotFoundError(player)

    def app_entry(entry):
        if entry.name == f"{source.name}/Contents/MacOS/{executable}":
            entry.mode |= 0o111
        return entry

    temporary = output.with_name(output.name + ".tmp")
    try:
        with tarfile.open(temporary, "w:gz") as archive:
            archive.add(source, arcname=source.name, filter=app_entry)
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
