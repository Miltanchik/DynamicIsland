#!/usr/bin/env python3
# Language: Python 3.10+ (Standard Library Only)
# File: tools/publish_release.py
# Purpose: Automated version bump, x64 C# build, SHA-256 & release/version.json generator, and GitHub publisher

from __future__ import annotations

import argparse
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys
import urllib.error
import urllib.parse
import urllib.request
import zipfile
from datetime import datetime, timezone
from pathlib import Path
from typing import List, Optional, Tuple

DEFAULT_REPO = "Miltanchik/DynamicIsland"


def find_git() -> str:
    direct = shutil.which("git")
    if direct:
        return direct
    for cand in [
        r"C:\Program Files\Git\cmd\git.exe",
        r"C:\Program Files\Git\bin\git.exe",
        os.path.expandvars(r"%LOCALAPPDATA%\Programs\Git\cmd\git.exe"),
    ]:
        if os.path.isfile(cand):
            return cand
    raise RuntimeError("git.exe not found in PATH or standard locations.")


def find_csc_and_winrt_refs() -> Tuple[str, str, List[str]]:
    fw_dir = r"C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
    csc = os.path.join(fw_dir, "csc.exe")
    if not os.path.isfile(csc):
        raise RuntimeError(f"csc.exe not found at {csc}")

    winrt_refs: List[str] = [
        os.path.join(fw_dir, "System.Runtime.dll"),
        os.path.join(fw_dir, "System.Runtime.WindowsRuntime.dll"),
        os.path.join(fw_dir, "System.Runtime.InteropServices.WindowsRuntime.dll"),
    ]

    union_root = Path(r"C:\Program Files (x86)\Windows Kits\10\UnionMetadata")
    winmd_found: Optional[str] = None
    if union_root.exists():
        candidates = sorted(union_root.glob("10.*/Windows.winmd"), reverse=True)
        if not candidates:
            candidates = list(union_root.rglob("Windows.winmd"))
        if candidates:
            winmd_found = str(candidates[0])

    if winmd_found:
        winrt_refs.append(winmd_found)
    else:
        sys_winmd = Path(r"C:\Windows\System32\WinMetadata")
        for nm in ("Windows.Foundation.winmd", "Windows.Media.winmd", "Windows.Storage.winmd"):
            p = sys_winmd / nm
            if p.is_file():
                winrt_refs.append(str(p))

    return csc, fw_dir, winrt_refs


def parse_semver(ver: str) -> Tuple[int, int, int]:
    m = re.match(r"^v?(\d+)\.(\d+)(?:\.(\d+))?", ver.strip(), re.IGNORECASE)
    if not m:
        raise ValueError(f"Invalid version string: {ver!r}")
    return int(m.group(1)), int(m.group(2)), int(m.group(3) or 0)


def read_current_version(cs_path: Path) -> str:
    txt = cs_path.read_text(encoding="utf-8")
    m = re.search(r'public\s+const\s+string\s+CurrentVersionStr\s*=\s*"([^"]+)"\s*;', txt)
    if not m:
        raise RuntimeError("CurrentVersionStr not found in NativeDynamicIsland.cs")
    return m.group(1).strip()


def compute_next_version(cur_ver: str, target: str) -> str:
    a, b, c = parse_semver(cur_ver)
    low = target.strip().lower()
    if low in ("sync", "current", "auto-if-changed"):
        return f"{a}.{b}.{c}"
    if low == "patch":
        if c >= 9:
            return f"{a}.{b + 1}.0"
        return f"{a}.{b}.{c + 1}"
    if low == "minor":
        return f"{a}.{b + 1}.0"
    if low == "major":
        return f"{a + 1}.0.0"
    pa, pb, pc = parse_semver(target)
    return f"{pa}.{pb}.{pc}"


def update_source_versions(repo_root: Path, ver3: str) -> bool:
    ver4 = f"{ver3}.0"
    changed = False

    app_cs = repo_root / "NativeDynamicIsland.cs"
    txt = app_cs.read_text(encoding="utf-8")
    new_txt = re.sub(
        r'(public\s+const\s+string\s+CurrentVersionStr\s*=\s*")[^"]+("\s*;)',
        rf'\g<1>{ver3}\2',
        txt,
        count=1,
    )
    new_txt = re.sub(r'(\[assembly:\s*AssemblyVersion\(")[^"]+("\)\])', rf'\g<1>{ver4}\2', new_txt)
    new_txt = re.sub(r'(\[assembly:\s*AssemblyFileVersion\(")[^"]+("\)\])', rf'\g<1>{ver4}\2', new_txt)
    new_txt = re.sub(r'(\[assembly:\s*AssemblyInformationalVersion\(")[^"]+("\)\])', rf'\g<1>{ver3}\2', new_txt)
    if new_txt != txt:
        app_cs.write_text(new_txt, encoding="utf-8")
        changed = True

    inst_cs = repo_root / "NativeInstaller.cs"
    if inst_cs.is_file():
        itxt = inst_cs.read_text(encoding="utf-8")
        new_itxt = re.sub(r'(\[assembly:\s*AssemblyVersion\(")[^"]+("\)\])', rf'\g<1>{ver4}\2', itxt)
        new_itxt = re.sub(r'(\[assembly:\s*AssemblyFileVersion\(")[^"]+("\)\])', rf'\g<1>{ver4}\2', new_itxt)
        new_itxt = re.sub(r'(\[assembly:\s*AssemblyInformationalVersion\(")[^"]+("\)\])', rf'\g<1>{ver3}\2', new_itxt)
        if new_itxt != itxt:
            inst_cs.write_text(new_itxt, encoding="utf-8")
            changed = True

    manifest_path = repo_root / "app.manifest"
    if manifest_path.is_file():
        mtxt = manifest_path.read_text(encoding="utf-8")
        new_mtxt = re.sub(r'(<assemblyIdentity\s+version=")[^"]+(")', rf'\g<1>{ver4}\2', mtxt, count=1)
        if new_mtxt != mtxt:
            manifest_path.write_text(new_mtxt, encoding="utf-8")
            changed = True

    return changed


def sha256_file(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(65536), b""):
            h.update(chunk)
    return h.hexdigest().lower()


def compile_release_binaries(repo_root: Path) -> Tuple[Path, Path]:
    csc, fw_dir, winrt_refs = find_csc_and_winrt_refs()
    rel_dir = repo_root / "release"
    rel_dir.mkdir(parents=True, exist_ok=True)

    ico_path = repo_root / "DynamicIslandWin.ico"
    manifest_path = repo_root / "app.manifest"
    out_app = rel_dir / "DynamicIslandWin.exe"
    out_setup = rel_dir / "DynamicIslandWin_Setup.exe"
    out_legacy_setup = rel_dir / "DinamicIsland-Setup.exe"
    out_portable_zip = rel_dir / "DynamicIslandWin_Portable.zip"

    manifest_flag = [f"/win32manifest:{manifest_path}"] if manifest_path.is_file() else []

    app_cmd = [
        csc,
        "/nologo",
        "/optimize+",
        "/platform:x64",
        "/target:winexe",
        f"/win32icon:{ico_path}",
        *manifest_flag,
        f"/out:{out_app}",
        *[f"/r:{r}" for r in winrt_refs],
        f"/r:{os.path.join(fw_dir, 'System.Web.Extensions.dll')}",
        f"/r:{os.path.join(fw_dir, 'System.Windows.Forms.dll')}",
        f"/r:{os.path.join(fw_dir, 'System.Drawing.dll')}",
        str(repo_root / "NativeDynamicIsland.cs"),
    ]
    res1 = subprocess.run(app_cmd, cwd=str(repo_root), stdin=subprocess.DEVNULL, capture_output=True, text=True, errors="replace", creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
    if res1.returncode != 0:
        raise RuntimeError(f"DynamicIslandWin.exe build failed:\n{res1.stdout}\n{res1.stderr}")

    setup_cmd = [
        csc,
        "/nologo",
        "/optimize+",
        "/platform:x64",
        "/target:winexe",
        f"/win32icon:{ico_path}",
        *manifest_flag,
        f"/out:{out_setup}",
        f"/resource:{out_app},DynamicIslandWin.App.bin",
        f"/resource:{ico_path},DynamicIslandWin.App.ico",
        f"/r:{os.path.join(fw_dir, 'System.Windows.Forms.dll')}",
        f"/r:{os.path.join(fw_dir, 'System.Drawing.dll')}",
        str(repo_root / "NativeInstaller.cs"),
    ]
    res2 = subprocess.run(setup_cmd, cwd=str(repo_root), stdin=subprocess.DEVNULL, capture_output=True, text=True, errors="replace", creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
    if res2.returncode != 0:
        raise RuntimeError(f"DynamicIslandWin_Setup.exe build failed:\n{res2.stdout}\n{res2.stderr}")

    shutil.copy2(out_setup, out_legacy_setup)
    shutil.copy2(ico_path, rel_dir / "DynamicIslandWin.ico")

    with zipfile.ZipFile(out_portable_zip, "w", compression=zipfile.ZIP_DEFLATED) as zf:
        zf.write(out_app, arcname="DynamicIslandWin.exe")
        if ico_path.is_file():
            zf.write(ico_path, arcname="DynamicIslandWin.ico")

    # Best-effort copy to root workspace copies (ignore if currently locked by running exe)
    for src_f, dst_f in ((out_app, repo_root / "DynamicIslandWin.exe"), (out_setup, repo_root / "DynamicIslandWin_Setup.exe")):
        try:
            shutil.copy2(src_f, dst_f)
        except OSError:
            pass

    return out_app, out_setup


def collect_auto_changelog(repo_root: Path, version_str: str, existing_changelog: str, version_changed: bool) -> str:
    if not version_changed and existing_changelog.strip():
        return existing_changelog.strip()
    try:
        git = find_git()
        res = subprocess.run(
            [git, "log", "-n", "25", "--pretty=%s"],
            stdin=subprocess.DEVNULL,
            creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0),
            cwd=str(repo_root),
            capture_output=True,
            text=True,
            encoding="utf-8",
            errors="replace",
            timeout=15,
        )
        bullets: List[str] = []
        for raw in res.stdout.splitlines():
            s = raw.strip()
            if not s or s.startswith("chore(autosync):") or s.startswith("chore(release):"):
                continue
            bullets.append(f"- {s}")
            if len(bullets) >= 8:
                break
        if bullets:
            return f"Dynamic Island v{version_str}:\n" + "\n".join(bullets)
    except Exception:
        pass
    return existing_changelog.strip() or f"Dynamic Island v{version_str}: обновления стабильности и функционала."


def write_manifest_and_sums(
    repo_root: Path,
    repo_slug: str,
    version_str: str,
    changelog: str,
    out_app: Path,
    out_setup: Path,
) -> dict:
    rel_dir = repo_root / "release"
    sha_app = sha256_file(out_app)
    sha_setup = sha256_file(out_setup)
    out_zip = rel_dir / "DynamicIslandWin_Portable.zip"
    sha_zip = sha256_file(out_zip) if out_zip.is_file() else ""

    sums_text = (
        f"{sha_app}  DynamicIslandWin.exe\n"
        f"{sha_setup}  DynamicIslandWin_Setup.exe\n"
        f"{sha_setup}  DinamicIsland-Setup.exe\n"
    )
    if sha_zip:
        sums_text += f"{sha_zip}  DynamicIslandWin_Portable.zip\n"
    (rel_dir / "SHA256SUMS.txt").write_text(sums_text, encoding="utf-8")

    manifest = {
        "version": version_str,
        "download_url": f"https://raw.githubusercontent.com/{repo_slug}/main/release/DynamicIslandWin_Setup.exe",
        "sha256": sha_setup,
        "release_url": f"https://github.com/{repo_slug}/tree/main/release",
        "published_at": datetime.now(timezone.utc).astimezone().isoformat(timespec="seconds"),
        "changelog": changelog,
    }
    (rel_dir / "version.json").write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    return manifest


def update_readme_for_release(repo_root: Path, repo_slug: str, version_str: str, changelog: str) -> bool:
    readme_path = repo_root / "README.md"
    if not readme_path.is_file():
        return False
    txt = readme_path.read_text(encoding="utf-8")
    new_txt = txt

    # 1) Update top link text "Релиз vX.Y.Z"
    new_txt = re.sub(
        r'(<a href="https://github\.com/[^"]+/releases/latest">Релиз v)[^<]+(</a>)',
        rf'\g<1>{version_str}\2',
        new_txt,
    )

    # 2) Update version badge between markers
    badge_block = (
        f"<!-- VERSION_BADGE_START -->\n"
        f"  <img src=\"https://img.shields.io/badge/Version-{version_str}-22D3EE?style=flat\" alt=\"Version {version_str}\" />\n"
        f"  <!-- VERSION_BADGE_END -->"
    )
    new_txt = re.sub(
        r"<!-- VERSION_BADGE_START -->.*?<!-- VERSION_BADGE_END -->",
        badge_block,
        new_txt,
        flags=re.DOTALL,
    )

    # 3) Update "Последнее обновление" section between markers
    lines = [ln.strip() for ln in changelog.splitlines() if ln.strip()]
    if lines and (lines[0].lower().startswith("dynamic island") or lines[0].lower().startswith("v" + version_str.lower())):
        lines = lines[1:]
    bullets = []
    for ln in lines:
        if ln.startswith("- ") or ln.startswith("* "):
            bullets.append(ln)
        else:
            bullets.append(f"- {ln}")
    if not bullets:
        bullets = [f"- Обновления стабильности, производительности и функционала версии v{version_str}."]
    body_md = "\n".join(bullets)
    latest_block = (
        f"<!-- LATEST_UPDATE_START -->\n"
        f"## 🆕 Последнее обновление — v{version_str}\n\n"
        f"{body_md}\n\n"
        f"📦 [Скачать релиз v{version_str} в GitHub Releases](https://github.com/{repo_slug}/releases/tag/v{version_str}) · "
        f"[SHA256SUMS.txt](https://github.com/{repo_slug}/releases/latest/download/SHA256SUMS.txt)\n"
        f"<!-- LATEST_UPDATE_END -->"
    )
    new_txt = re.sub(
        r"<!-- LATEST_UPDATE_START -->.*?<!-- LATEST_UPDATE_END -->",
        lambda _m: latest_block,
        new_txt,
        flags=re.DOTALL,
    )

    if new_txt != txt:
        readme_path.write_text(new_txt, encoding="utf-8")
        return True
    return False


def get_github_token(repo_root: Path) -> Optional[str]:
    for env_key in ("GITHUB_TOKEN", "GH_TOKEN"):
        val = os.environ.get(env_key, "").strip()
        if val:
            return val
    try:
        git = find_git()
        env = os.environ.copy()
        env["GIT_TERMINAL_PROMPT"] = "0"
        res = subprocess.run(
            [git, "credential", "fill"],
            input="protocol=https\nhost=github.com\n\n",
            cwd=str(repo_root),
            capture_output=True,
            text=True,
            encoding="utf-8",
            errors="replace",
            env=env,
            timeout=10,
            creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0),
        )
        if res.returncode == 0:
            for line in res.stdout.splitlines():
                if line.startswith("password="):
                    tok = line.split("=", 1)[1].strip()
                    if tok:
                        return tok
    except Exception:
        pass
    return None


def publish_github_release(repo_root: Path, repo_slug: str, version_str: str, changelog: str) -> Optional[str]:
    token = get_github_token(repo_root)
    if not token:
        print("[Release] Warning: GitHub token unavailable for direct API release; GitHub Actions tag workflow will publish it.")
        return None

    tag_name = f"v{version_str}"
    sums_path = repo_root / "release" / "SHA256SUMS.txt"
    sums_txt = sums_path.read_text(encoding="utf-8").strip() if sums_path.is_file() else ""
    body = changelog.strip()
    if sums_txt:
        body += f"\n\n### SHA-256\n```text\n{sums_txt}\n```"

    headers = {
        "Authorization": f"Bearer {token}",
        "Accept": "application/vnd.github+json",
        "User-Agent": "DynamicIsland-ReleasePublisher",
        "X-GitHub-Api-Version": "2022-11-28",
    }

    def api_json(method: str, url: str, payload: Optional[dict] = None) -> Tuple[int, dict]:
        data = json.dumps(payload).encode("utf-8") if payload is not None else None
        req = urllib.request.Request(url, data=data, method=method, headers=headers)
        if data is not None:
            req.add_header("Content-Type", "application/json")
        try:
            with urllib.request.urlopen(req, timeout=30) as resp:
                raw = resp.read().decode("utf-8", errors="replace")
                return resp.status, (json.loads(raw) if raw.strip() else {})
        except urllib.error.HTTPError as e:
            raw = e.read().decode("utf-8", errors="replace")
            try:
                return e.code, json.loads(raw)
            except Exception:
                return e.code, {"message": raw}

    # Check if release for tag already exists; create or update it
    st_code, rel_data = api_json("GET", f"https://api.github.com/repos/{repo_slug}/releases/tags/{tag_name}")
    payload = {
        "tag_name": tag_name,
        "target_commitish": "main",
        "name": f"Dynamic Island {tag_name}",
        "body": body,
        "draft": False,
        "prerelease": False,
        "make_latest": "true",
    }
    if st_code == 200 and rel_data.get("id"):
        rel_id = rel_data["id"]
        st_code, rel_data = api_json("PATCH", f"https://api.github.com/repos/{repo_slug}/releases/{rel_id}", payload)
    else:
        st_code, rel_data = api_json("POST", f"https://api.github.com/repos/{repo_slug}/releases", payload)

    if st_code not in (200, 201) or not rel_data.get("id"):
        print(f"[Release] Warning: GitHub Release API returned HTTP {st_code}: {rel_data.get('message', '')}")
        return None

    rel_id = rel_data["id"]
    html_url = rel_data.get("html_url", f"https://github.com/{repo_slug}/releases/tag/{tag_name}")

    # Delete existing assets with same name before uploading fresh ones
    existing_assets = {a.get("name"): a.get("id") for a in rel_data.get("assets", []) if isinstance(a, dict)}
    rel_dir = repo_root / "release"
    asset_names = [
        "DynamicIslandWin_Setup.exe",
        "DynamicIslandWin_Portable.zip",
        "DynamicIslandWin.exe",
        "DinamicIsland-Setup.exe",
        "SHA256SUMS.txt",
        "version.json",
    ]
    for name in asset_names:
        fpath = rel_dir / name
        if not fpath.is_file():
            continue
        if name in existing_assets:
            api_json("DELETE", f"https://api.github.com/repos/{repo_slug}/releases/assets/{existing_assets[name]}")
        upload_url = f"https://uploads.github.com/repos/{repo_slug}/releases/{rel_id}/assets?name={urllib.parse.quote(name)}"
        raw_bytes = fpath.read_bytes()
        ctype = "application/zip" if name.endswith(".zip") else (
            "application/json" if name.endswith(".json") else (
                "text/plain" if name.endswith(".txt") else "application/octet-stream"
            )
        )
        req = urllib.request.Request(upload_url, data=raw_bytes, method="POST", headers=headers)
        req.add_header("Content-Type", ctype)
        req.add_header("Content-Length", str(len(raw_bytes)))
        try:
            with urllib.request.urlopen(req, timeout=90) as resp:
                _ = resp.read()
        except urllib.error.HTTPError as e:
            print(f"[Release] Warning: failed uploading asset {name}: HTTP {e.code}")

    return html_url


def update_local_installed_app(repo_root: Path) -> bool:
    src_exe = repo_root / "release" / "DynamicIslandWin.exe"
    if not src_exe.is_file():
        return False
    local_app = os.environ.get("LOCALAPPDATA", "").strip()
    if not local_app:
        return False
    install_dir = Path(local_app) / "Programs" / "DynamicIslandWin"
    install_dir.mkdir(parents=True, exist_ok=True)
    dst_exe = install_dir / "DynamicIslandWin.exe"
    subprocess.run(
        ["powershell", "-NoProfile", "-Command", "Get-Process -Name DynamicIslandWin -ErrorAction SilentlyContinue | Stop-Process -Force"],
        stdin=subprocess.DEVNULL,
        capture_output=True,
        creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0),
    )
    import time
    time.sleep(0.5)
    shutil.copy2(src_exe, dst_exe)
    ico_src = repo_root / "DynamicIslandWin.ico"
    if ico_src.is_file():
        try:
            shutil.copy2(ico_src, install_dir / "DynamicIslandWin.ico")
        except OSError:
            pass
    subprocess.run(
        [
            "powershell",
            "-NoProfile",
            "-Command",
            f"Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{{ CommandLine = '\"{dst_exe}\"' }} | Out-Null",
        ],
        stdin=subprocess.DEVNULL,
        capture_output=True,
        creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0),
    )
    return True


def git_commit_and_push(repo_root: Path, version_str: str, create_tag: bool) -> str:
    git = find_git()
    env = os.environ.copy()
    env["GIT_TERMINAL_PROMPT"] = "0"

    def run_g(args: List[str], check: bool = True) -> subprocess.CompletedProcess:
        r = subprocess.run([git, *args], cwd=str(repo_root), capture_output=True, text=True, encoding="utf-8", errors="replace", env=env)
        if check and r.returncode != 0:
            raise RuntimeError(f"git {' '.join(args)} failed:\n{r.stdout}\n{r.stderr}")
        return r

    st = run_g(["status", "--porcelain"])
    if st.stdout.strip():
        run_g(["add", "NativeDynamicIsland.cs", "NativeInstaller.cs", "app.manifest", "README.md", "AGENTS.md", "SPEC.md", "PLAN.md", "PROGRESS.md", ".cursorrules", "CLAUDE.md", "GEMINI.md", ".github/workflows/release.yml", "tools/publish_release.py", "tools/run_tests.py", "tests/DynamicIslandTests.cs", "release/"], check=False)
        run_g(["add", "-u"], check=False)
        staged = run_g(["diff", "--cached", "--name-only"])
        if staged.stdout.strip():
            run_g(["commit", "-m", f"chore(release): publish Dynamic Island v{version_str}"])

    if create_tag:
        run_g(["tag", "-f", f"v{version_str}"])

    br = run_g(["rev-parse", "--abbrev-ref", "HEAD"]).stdout.strip() or "main"
    if br == "HEAD":
        br = "main"

    push_r = run_g(["push", "origin", f"HEAD:{br}"], check=False)
    if push_r.returncode != 0:
        run_g(["pull", "--rebase", "origin", br])
        run_g(["push", "origin", f"HEAD:{br}"])

    if create_tag:
        run_g(["push", "origin", f"v{version_str}", "--force"], check=False)

    return run_g(["rev-parse", "--short", "HEAD"]).stdout.strip()


def print_status(repo_root: Path) -> int:
    cs_ver = read_current_version(repo_root / "NativeDynamicIsland.cs")
    ver_json_path = repo_root / "release" / "version.json"
    setup_path = repo_root / "release" / "DynamicIslandWin_Setup.exe"
    print(f"[Release] CurrentVersionStr in C#: v{cs_ver}")
    if ver_json_path.is_file():
        data = json.loads(ver_json_path.read_text(encoding="utf-8"))
        print(f"[Release] release/version.json:    v{data.get('version')} | sha256={str(data.get('sha256', ''))[:16]}...")
        print(f"[Release] download_url:            {data.get('download_url')}")
    else:
        print("[Release] release/version.json:    MISSING")
    if setup_path.is_file():
        print(f"[Release] Setup actual sha256:     {sha256_file(setup_path)[:16]}... ({setup_path.stat().st_size} bytes)")
    return 0


def main() -> int:
    parser = argparse.ArgumentParser(description="Automated Dynamic Island Release Builder & version.json Publisher")
    parser.add_argument(
        "target",
        nargs="?",
        default="status",
        help="Version target: status | sync | patch | minor | major | X.Y.Z | auto-if-changed",
    )
    parser.add_argument("-m", "--changelog", default="", help="Changelog text for version.json (use \\n for new lines)")
    parser.add_argument("--changelog-file", default="", help="Read changelog text from UTF-8 file")
    parser.add_argument("--repo", default=DEFAULT_REPO, help="GitHub owner/repo slug")
    parser.add_argument("--no-build", action="store_true", help="Skip csc.exe build and use existing binaries in release/")
    parser.add_argument("--no-push", action="store_true", help="Do not run git commit / git push")
    parser.add_argument("--install", action="store_true", help="Silently install built Setup locally after build")
    parser.add_argument("--update-local", action="store_true", help="Stop running app, copy fresh binary to LocalAppData without touching config.json, and relaunch")
    parser.add_argument("--tag", action="store_true", help="Create & push git tag vX.Y.Z (enabled by default)")
    parser.add_argument("--no-tag", action="store_true", help="Do not create/push git tag vX.Y.Z")
    parser.add_argument("--no-gh-release", action="store_true", help="Skip direct GitHub Releases API publication")
    parser.add_argument("--skip-readme", action="store_true", help="Do not auto-update README.md")
    args = parser.parse_args()

    repo_root = Path(__file__).resolve().parent.parent
    if args.target.strip().lower() == "status":
        return print_status(repo_root)

    cur_ver = read_current_version(repo_root / "NativeDynamicIsland.cs")
    ver_json_path = repo_root / "release" / "version.json"
    old_manifest = {}
    if ver_json_path.is_file():
        try:
            old_manifest = json.loads(ver_json_path.read_text(encoding="utf-8"))
        except Exception:
            old_manifest = {}

    old_json_ver = str(old_manifest.get("version", "")).strip()
    old_json_sha = str(old_manifest.get("sha256", "")).strip().lower()

    if args.target.strip().lower() == "auto-if-changed":
        setup_p = repo_root / "release" / "DynamicIslandWin_Setup.exe"
        actual_sha = sha256_file(setup_p) if setup_p.is_file() else ""
        if old_json_ver == cur_ver and actual_sha and old_json_sha == actual_sha:
            return 0
        next_ver = compute_next_version(cur_ver, "sync")
    else:
        next_ver = compute_next_version(cur_ver, args.target)
    version_changed = (next_ver != old_json_ver) or (next_ver != cur_ver)

    update_source_versions(repo_root, next_ver)

    if args.no_build:
        out_app = repo_root / "release" / "DynamicIslandWin.exe"
        out_setup = repo_root / "release" / "DynamicIslandWin_Setup.exe"
        if not out_setup.is_file():
            raise RuntimeError("release/DynamicIslandWin_Setup.exe does not exist; remove --no-build.")
    else:
        print(f"[Release] Compiling x64 binaries for v{next_ver}...")
        out_app, out_setup = compile_release_binaries(repo_root)

    manual_notes = args.changelog.replace("\\n", "\n").strip()
    if args.changelog_file and os.path.isfile(args.changelog_file):
        manual_notes = Path(args.changelog_file).read_text(encoding="utf-8").strip()

    if manual_notes:
        if not manual_notes.lower().startswith("dynamic island") and not manual_notes.lower().startswith("v"):
            final_notes = f"Dynamic Island v{next_ver}:\n{manual_notes}"
        else:
            final_notes = manual_notes
    else:
        final_notes = collect_auto_changelog(repo_root, next_ver, str(old_manifest.get("changelog", "")), version_changed)

    manifest = write_manifest_and_sums(repo_root, args.repo, next_ver, final_notes, out_app, out_setup)
    print(f"[Release] Updated release/version.json -> v{manifest['version']} (sha256={manifest['sha256'][:16]}...)")

    if not args.skip_readme:
        if update_readme_for_release(repo_root, args.repo, next_ver, final_notes):
            print(f"[Release] Updated README.md -> v{next_ver}")

    if args.install:
        print("[Release] Installing updated DynamicIslandWin_Setup.exe (--silent)...")
        subprocess.run([str(out_setup), "--silent"], cwd=str(repo_root), check=False)
    elif args.update_local:
        if update_local_installed_app(repo_root):
            print(f"[Release] Updated local installed app to v{next_ver} (config preserved)")

    if not args.no_push:
        do_tag = not args.no_tag
        sha = git_commit_and_push(repo_root, next_ver, do_tag)
        print(f"[Release] Published to GitHub main: [{sha}] v{next_ver}")
        if do_tag and not args.no_gh_release:
            rel_url = publish_github_release(repo_root, args.repo, next_ver, final_notes)
            if rel_url:
                print(f"[Release] Published GitHub Release: {rel_url}")

    return 0


if __name__ == "__main__":
    sys.exit(main())
