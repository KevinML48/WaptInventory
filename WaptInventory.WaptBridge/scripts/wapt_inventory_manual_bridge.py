#!/usr/bin/env python3

from __future__ import annotations

import argparse
import json
import sys
from pathlib import Path
from typing import Any, Optional, Sequence


DEFAULT_FIXTURE_PATH = Path(__file__).resolve().parent.parent / "fixtures" / "manual-validation-snapshot.json"


def parse_args(argv: Optional[Sequence[str]] = None) -> argparse.Namespace:
    parser = argparse.ArgumentParser(
        description="Emit a deterministic WaptInventory snapshot for manual end-to-end verification.",
    )
    parser.add_argument(
        "--scenario",
        choices=("success", "error"),
        default="success",
        help="success emits the fixture JSON on stdout; error writes a message on stderr and exits non-zero.",
    )
    parser.add_argument(
        "--fixture",
        default=str(DEFAULT_FIXTURE_PATH),
        help="Path to the JSON fixture emitted by the success scenario.",
    )
    return parser.parse_args(argv)


def load_fixture(path_value: str) -> Any:
    fixture_path = Path(path_value).expanduser().resolve()

    if not fixture_path.is_file():
        raise ValueError(f"Fixture file not found: {fixture_path}")

    with fixture_path.open("r", encoding="utf-8") as handle:
        payload = json.load(handle)

    if not isinstance(payload, dict):
        raise ValueError("The fixture root must be a JSON object.")

    missing_keys = [key for key in ("contractVersion", "generatedAtUtc", "machines") if key not in payload]
    if missing_keys:
        raise ValueError(f"The fixture is missing required keys: {', '.join(missing_keys)}")

    return payload


def main(argv: Optional[Sequence[str]] = None) -> int:
    args = parse_args(argv)

    if args.scenario == "error":
        print(
            "Manual test bridge failure: simulated bridge error for end-to-end verification.",
            file=sys.stderr,
        )
        return 4

    try:
        payload = load_fixture(args.fixture)
    except Exception as exception:
        print(f"Manual test bridge configuration error: {exception}", file=sys.stderr)
        return 2

    json.dump(payload, sys.stdout, ensure_ascii=True)
    sys.stdout.write("\n")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())