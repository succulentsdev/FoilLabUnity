"""Test helper: generate the synthetic fixture quietly into a directory."""
import contextlib, io
from pathlib import Path

import venue_capture as V


def fixture_dir(parent):
    out = Path(parent) / "fx"
    with contextlib.redirect_stdout(io.StringIO()):
        V.fixture(out)
    return out
