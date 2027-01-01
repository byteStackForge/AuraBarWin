#!/usr/bin/env python3
import argparse
import json
import os
import re
import subprocess
import urllib.parse
import urllib.request
from pathlib import Path

GITHUB_REPO = "byteStackForge/AuraBarWin"
GITEE_REPO = "Engineer-Shuaishuai/AuraBarWin"
ASSET_PATTERN = re.compile(r"^AuraBarWin-[^/]+-(?:Portable-win-x64\.zip|Setup-win-x64\.exe)(?:\.sha256)?$")


def version_key(tag):
    parts = tag.lstrip("vV").split("-")[0].split(".")
    values = [int(re.match(r"\d+", part).group()) for part in parts]
    return tuple((values + [0, 0, 0])[:3])


def is_binary_asset(name):
    return bool(ASSET_PATTERN.match(name or ""))


def gitee_json(url, token, method="GET"):
    separator = "&" if "?" in url else "?"
    request = urllib.request.Request(
        f"https://gitee.com/api/v5/repos/{GITEE_REPO}{url}{separator}access_token={urllib.parse.quote(token)}",
        method=method,
    )
    with urllib.request.urlopen(request, timeout=45) as response:
        if response.status == 204:
            return None
        return json.load(response)


def github_oldest(current_version):
    releases = json.loads(subprocess.check_output(
        ["gh", "api", "--paginate", f"repos/{GITHUB_REPO}/releases?per_page=100"],
        text=True,
    ))
    candidates = []
    for release in releases:
        tag = release.get("tag_name", "")
        if tag == current_version:
            continue
        assets = [asset for asset in release.get("assets", []) if is_binary_asset(asset.get("name"))]
        if assets:
            candidates.append((version_key(tag), tag, assets))
    return min(candidates, default=None, key=lambda item: item[0])


def gitee_oldest(current_version, token):
    releases = gitee_json("/releases?per_page=100", token)
    candidates = []
    for release in releases:
        tag = release.get("tag_name", "")
        if tag == current_version:
            continue
        assets = [asset for asset in release.get("assets", []) if is_binary_asset(asset.get("name"))]
        if assets:
            candidates.append((version_key(tag), tag, release))
    return min(candidates, default=None, key=lambda item: item[0])


def main():
    parser = argparse.ArgumentParser(description="Delete binary assets from the single oldest GitHub/Gitee release.")
    parser.add_argument("version", help="Newly published version to preserve")
    parser.add_argument("--apply", action="store_true", help="Actually delete the assets; otherwise only preview")
    args = parser.parse_args()

    github = github_oldest(args.version)
    token_file = Path(os.environ.get("GITEE_TOKEN_FILE", Path.home() / ".config/status-trio/gitee_token"))
    token = token_file.read_text().strip()
    gitee = gitee_oldest(args.version, token)
    if github is None and gitee is None:
        print("No older binary assets found; nothing to clean.")
        return
    if github is None or gitee is None or github[1] != gitee[1]:
        raise SystemExit("GitHub/Gitee oldest asset versions differ; refusing to clean asymmetrically.")
    if version_key(args.version) <= github[0]:
        raise SystemExit(f"{args.version} is not newer than {github[1]}; refusing to clean.")

    tag = github[1]
    print(f"Oldest release with binary assets: {tag}")
    print(f"GitHub: {len(github[2])} assets marked for deletion")
    gitee_asset_count = sum(is_binary_asset(asset.get("name")) for asset in gitee[2]["assets"])
    print(f"Gitee: {gitee_asset_count} assets marked for deletion")
    if not args.apply:
        print("Preview only. Re-run with --apply to delete these assets.")
        return

    for asset in github[2]:
        subprocess.run(
            ["gh", "api", "-X", "DELETE", f"repos/{GITHUB_REPO}/releases/assets/{asset['id']}"],
            check=True,
        )
        print(f"GitHub deleted: {asset['name']}")

    release_id = gitee[2]["id"]
    attachments = gitee_json(f"/releases/{release_id}/attach_files", token)
    for attachment in attachments:
        if not is_binary_asset(attachment.get("name")):
            continue
        gitee_json(f"/releases/{release_id}/attach_files/{attachment['id']}", token, method="DELETE")
        print(f"Gitee deleted: {attachment['name']}")

    print(f"Cleanup complete. Release, tag, and source archives for {tag} were preserved.")


if __name__ == "__main__":
    main()
