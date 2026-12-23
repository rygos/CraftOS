"""QA-only architecture selector for the unchanged product bundle checker."""
from pathlib import Path
import sys

if sys.argv[1:] != ["iphonesimulator"]:
    raise SystemExit("Expected the pinned arm64 iOS simulator target")
source = Path("../../tests/integration/mobile_sqlcipher_bundle.py").read_text()
intel = '("x86_64" if simulator else "arm64") in archs'
arm = '"arm64" in archs'
if source.count(intel) != 1:
    raise SystemExit("Unexpected product checker; do not silently adapt")
# Keep notices, cipher evidence, every actual slice and pinned hash checks.
# Only select the architecture of this physically different standard runner.
exec(compile(source.replace(intel, arm), "product-arm64-simulator-check", "exec"),
     {"__name__": "__main__"})
