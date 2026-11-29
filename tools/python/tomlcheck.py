import pathlib
import sys
import tomllib

root = pathlib.Path(__file__).resolve().parents[2]
failed = False

for name in ("SelfTest", "SelfTestUnknown", "SelfTestSmooth"):
    path = root / "tests" / name / "User" / "S3SS" / "S3SS.toml"
    try:
        with path.open("rb") as f:
            data = tomllib.load(f)
        print("OK", path.relative_to(root), len(data["patches"]), "patches")
    except Exception as exc:
        failed = True
        print("FAIL", path.relative_to(root), type(exc).__name__, exc)

sys.exit(1 if failed else 0)
