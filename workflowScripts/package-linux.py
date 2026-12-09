"""Package the Linux player and preserve Piper's Unix permissions and symlinks."""

import argparse
from pathlib import Path
import tarfile


def package(source, output):
    narration = source / "valkyrie_Data" / "StreamingAssets" / "Narration"
    piper = narration / "piper_linux_x86_64.tar.gz"
    root = source.name
    piper_entry = f"{root}/{piper.relative_to(source).as_posix()}"
    narration_entry = f"{root}/{narration.relative_to(source).as_posix()}"

    def player_entry(entry):
        if entry.name == piper_entry:
            return None
        if entry.name == f"{root}/valkyrie":
            entry.mode |= 0o111
        return entry

    if not (source / "valkyrie").is_file():
        raise FileNotFoundError(source / "valkyrie")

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


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    package(args.source, args.output)
