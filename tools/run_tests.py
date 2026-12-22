#!/usr/bin/env python3
"""Compile and run Dynamic Island automated specification tests (zero external deps)."""
import os
import subprocess
import sys
from pathlib import Path


def find_csc() -> Path:
    windir = Path(os.environ.get("WINDIR", r"C:\Windows"))
    for p in (
        windir / "Microsoft.NET" / "Framework64" / "v4.0.30319" / "csc.exe",
        windir / "Microsoft.NET" / "Framework" / "v4.0.30319" / "csc.exe",
    ):
        if p.is_file():
            return p
    raise RuntimeError("csc.exe (.NET Framework 4.x) not found")


def main() -> int:
    repo = Path(__file__).resolve().parent.parent
    app_exe = repo / "release" / "DynamicIslandWin.exe"
    test_src = repo / "tests" / "DynamicIslandTests.cs"
    out_dir = repo / "tests" / "bin"
    out_dir.mkdir(parents=True, exist_ok=True)
    test_exe = out_dir / "DynamicIslandTests.exe"

    if not app_exe.is_file():
        print(f"[Tests] Missing target binary: {app_exe}", file=sys.stderr)
        return 2

    csc = find_csc()
    compile_cmd = [
        str(csc),
        "/nologo",
        "/target:exe",
        "/platform:x64",
        "/optimize+",
        f"/out:{test_exe}",
        "/r:System.dll",
        "/r:System.Core.dll",
        "/r:System.Web.Extensions.dll",
        str(test_src),
    ]
    c_res = subprocess.run(compile_cmd, cwd=str(repo), capture_output=True, text=True, encoding="utf-8", errors="replace")
    if c_res.returncode != 0:
        print(f"[Tests] Compile failed:\n{c_res.stdout}\n{c_res.stderr}", file=sys.stderr)
        return c_res.returncode

    r_res = subprocess.run([str(test_exe), str(app_exe)], cwd=str(repo))
    return r_res.returncode


if __name__ == "__main__":
    sys.exit(main())
