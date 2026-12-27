"""Run the app's own native-window integration check with a bounded lifetime."""
from pathlib import Path
import subprocess

root = Path(__file__).resolve().parents[2]
output = root / "macos" / "build"
app = output / "package" / "VariSketch.app" / "Contents" / "MacOS" / "VariSketch"
subprocess.run([str(app), "--smoke-test", str(output / "verification")], check=True, timeout=60)
