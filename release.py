#!/usr/bin/env python3
"""
Công cụ đóng gói & phát hành tất cả-trong-một cho Tools LKPCGS:
1. Nhập phiên bản mới & nội dung thay đổi (Changelog).
2. Tự động cập nhật <Version> trong Directory.Build.props.
3. Tự động ghi thêm mục mới vào CHANGELOG.md.
4. Chạy dotnet test (Release) để đảm bảo không lỗi.
5. Commit, tạo tag vX.Y.Z và đẩy lên GitHub để GitHub Actions tự build & phát hành Release.
"""

from __future__ import annotations

import datetime
import re
import shutil
import subprocess
import sys
from pathlib import Path

ROOT_DIR = Path(__file__).resolve().parent
PROPS_FILE = ROOT_DIR / "LinhKienPCGiaSi.WindowsInstaller" / "Directory.Build.props"
SLN_FILE = ROOT_DIR / "LinhKienPCGiaSi.WindowsInstaller" / "LinhKienPCGiaSi.WindowsInstaller.sln"
CHANGELOG_FILE = ROOT_DIR / "CHANGELOG.md"
DIST_DIR = ROOT_DIR / "dist"
SRC_DIR = ROOT_DIR / "LinhKienPCGiaSi.WindowsInstaller"


def run(cmd: list[str], check: bool = True) -> subprocess.CompletedProcess[str]:
    print(f"\n> {' '.join(cmd)}")
    return subprocess.run(cmd, cwd=ROOT_DIR, text=True, check=check)


def get_current_version() -> str:
    content = PROPS_FILE.read_text(encoding="utf-8")
    m = re.search(r"<Version>\s*([^<\s]+)\s*</Version>", content)
    return m.group(1) if m else "0.1.0"


def update_props_version(new_version: str) -> None:
    content = PROPS_FILE.read_text(encoding="utf-8")
    updated = re.sub(
        r"<Version>\s*[^<]+\s*</Version>",
        f"<Version>{new_version}</Version>",
        content,
        count=1,
    )
    PROPS_FILE.write_text(updated, encoding="utf-8")


def suggest_next_patch(ver: str) -> str:
    parts = ver.split(".")
    if len(parts) == 3 and all(p.isdigit() for p in parts):
        return f"{parts[0]}.{parts[1]}.{int(parts[2]) + 1}"
    return "0.1.1"


def update_changelog(new_version: str, notes: list[str]) -> None:
    today = datetime.date.today().isoformat()
    bullets = "\n".join(f"- {line}" for line in notes)
    entry = f"## [{new_version}] - {today}\n{bullets}\n"

    if not CHANGELOG_FILE.exists():
        CHANGELOG_FILE.write_text(f"# Changelog\n\n{entry}", encoding="utf-8")
        return

    existing = CHANGELOG_FILE.read_text(encoding="utf-8")
    marker = "## ["
    idx = existing.find(marker)
    if idx != -1:
        updated = existing[:idx] + entry + "\n" + existing[idx:]
    else:
        updated = existing.rstrip() + "\n\n" + entry
    CHANGELOG_FILE.write_text(updated, encoding="utf-8")


def main() -> int:
    print("=== TOOLS LKPCGS - DONG GOI & PHAT HANH GITHUB ===")
    current_ver = get_current_version()
    suggested = suggest_next_patch(current_ver)
    print(f"Phien ban hien tai: v{current_ver}")

    raw_ver = input(f"Nhap phien ban moi (Enter de chon {suggested}): ").strip().lstrip("vV")
    new_ver = raw_ver or suggested

    if not re.fullmatch(r"\d+\.\d+\.\d+", new_ver):
        print("Loi: Phien ban phai co dang X.Y.Z (vi du: 0.1.1)")
        return 1

    print("\nNhap cac thay doi cho ban nay (moi dong 1 y, nhan Enter 2 lan de ket thuc):")
    notes: list[str] = []
    while True:
        line = input("  - ").strip()
        if not line:
            if notes:
                break
            print("  (Vui long nhap it nhat 1 noi dung thay doi)")
            continue
        notes.append(line.lstrip("- ").strip())

    print(f"\n[1/5] Cap nhat phien ban -> {new_ver} trong Directory.Build.props...")
    update_props_version(new_ver)

    print("[2/5] Cap nhat CHANGELOG.md...")
    update_changelog(new_ver, notes)

    print("[3/5] Chay kiem thu Unit Tests (Release)...")
    res = run(["dotnet", "test", str(SLN_FILE), "-c", "Release", "-nologo"], check=False)
    if res.returncode != 0:
        print("\nLoi: Unit test that bai! Huy day len GitHub.")
        return res.returncode

    print("[4/5] Commit, gan tag & day len GitHub...")
    run(["git", "add", "."])
    run(["git", "commit", "-m", f"Release v{new_ver}"])
    run(["git", "tag", "-f", f"v{new_ver}"])
    run(["git", "push", "origin", "main"])
    run(["git", "push", "-f", "origin", f"v{new_ver}"])

    print("[5/5] Don dep cac thu muc build local (dist, bin, obj) cho nhe may...")
    cleanup_local_builds()

    print(f"\nHOAN TAT! GitHub Actions dang tu dong build & phat hanh ban v{new_ver}.")
    return 0


def cleanup_local_builds() -> None:
    if DIST_DIR.exists():
        shutil.rmtree(DIST_DIR, ignore_errors=True)
        print(f"  - Da xoa: {DIST_DIR}")

    for folder_name in ("bin", "obj"):
        for path in SRC_DIR.rglob(folder_name):
            if path.is_dir():
                shutil.rmtree(path, ignore_errors=True)
                print(f"  - Da xoa: {path}")


if __name__ == "__main__":
    sys.exit(main())
