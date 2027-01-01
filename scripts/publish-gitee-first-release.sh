#!/usr/bin/env bash
set -euo pipefail

VERSION="${1:?Usage: bash scripts/publish-gitee-first-release.sh <version-tag> [run-id] [notes-file]}"
RUN_ID="${2:-}"
NOTES_FILE="${3:-}"
GITHUB_REPO="byteStackForge/AuraBarWin"
GITEE_REPO="Engineer-Shuaishuai/AuraBarWin"
GITEE_TOKEN_FILE="${GITEE_TOKEN_FILE:-$HOME/.config/status-trio/gitee_token}"

if [[ ! -f "$GITEE_TOKEN_FILE" ]]; then
  echo "Missing Gitee token file: $GITEE_TOKEN_FILE" >&2
  exit 1
fi

if [[ -z "$RUN_ID" ]]; then
  RUN_ID="$(gh run list -R "$GITHUB_REPO" --branch "$VERSION" --workflow "Build AuraBarWin (Windows)" --limit 1 --json databaseId --jq '.[0].databaseId')"
fi

if [[ -z "$RUN_ID" ]]; then
  echo "No build run found for $VERSION" >&2
  exit 1
fi

NOTES_BODY="AuraBarWin ${VERSION}"
if [[ -n "$NOTES_FILE" ]]; then
  NOTES_BODY="$(cat "$NOTES_FILE")"
fi

GITEE_TOKEN="$(cat "$GITEE_TOKEN_FILE")"
TMP_DIR="$(mktemp -d)"
trap 'rm -rf "$TMP_DIR"' EXIT

echo "==> Waiting for Windows build run ${RUN_ID}..."
gh run watch "$RUN_ID" -R "$GITHUB_REPO" --exit-status --interval 10

echo "==> Downloading assets from Draft GitHub Release ${VERSION}..."
gh release download "$VERSION" -R "$GITHUB_REPO" -D "$TMP_DIR"

ZIP_NAME="AuraBarWin-${VERSION}-Portable-win-x64.zip"
SETUP_NAME="AuraBarWin-${VERSION}-Setup-win-x64.exe"
ASSETS=(
  "$TMP_DIR/$ZIP_NAME"
  "$TMP_DIR/$ZIP_NAME.sha256"
  "$TMP_DIR/$SETUP_NAME"
  "$TMP_DIR/$SETUP_NAME.sha256"
)
for asset in "${ASSETS[@]}"; do
  if [[ ! -f "$asset" ]]; then
    echo "Missing build artifact: $asset" >&2
    exit 1
  fi
done

ASKPASS="${TMP_DIR}/gitee-askpass.sh"
cat > "$ASKPASS" <<EOF
#!/usr/bin/env sh
case "\$1" in
  *Username*) echo "Engineer-Shuaishuai" ;;
  *Password*) cat "${GITEE_TOKEN_FILE}" ;;
esac
EOF
chmod +x "$ASKPASS"
GIT_TERMINAL_PROMPT=0 GIT_ASKPASS="$ASKPASS" git push gitee main
GIT_TERMINAL_PROMPT=0 GIT_ASKPASS="$ASKPASS" git push gitee "refs/tags/${VERSION}"

echo "==> Publishing Gitee Release ${VERSION} first..."
RELEASE_ID="$(python3 - "$GITEE_REPO" "$VERSION" "$NOTES_BODY" "$GITEE_TOKEN" <<'PY'
import json, sys, urllib.request, urllib.error, urllib.parse
repo, tag, body, token = sys.argv[1:5]
base = f"https://gitee.com/api/v5/repos/{repo}/releases"
try:
    with urllib.request.urlopen(f"{base}/tags/{urllib.parse.quote(tag)}?access_token={urllib.parse.quote(token)}") as resp:
        existing = json.load(resp)
        if isinstance(existing, dict) and existing.get("id"):
            print(existing["id"])
            sys.exit(0)
except urllib.error.HTTPError as e:
    if e.code != 404:
        raise
payload = urllib.parse.urlencode({
    "access_token": token,
    "tag_name": tag,
    "name": f"AuraBarWin {tag}",
    "body": body,
    "target_commitish": "main",
}).encode()
req = urllib.request.Request(base, data=payload, method="POST")
with urllib.request.urlopen(req) as resp:
    print(json.load(resp)["id"])
PY
)"

EXISTING_NAMES="$(python3 - "$GITEE_REPO" "$RELEASE_ID" "$GITEE_TOKEN" <<'PY'
import json, sys, urllib.request, urllib.parse
repo, release_id, token = sys.argv[1:4]
url = f"https://gitee.com/api/v5/repos/{repo}/releases/{release_id}/attach_files?access_token={urllib.parse.quote(token)}"
with urllib.request.urlopen(url) as resp:
    for attachment in json.load(resp):
        print(attachment["name"])
PY
)"

for asset in "${ASSETS[@]}"; do
  name="$(basename "$asset")"
  if printf '%s\n' "$EXISTING_NAMES" | grep -Fxq "$name"; then
    echo "Gitee asset already exists, skipping: $name"
    continue
  fi

  echo "    Uploading to Gitee: $name..."
  curl -fsS -X POST "https://gitee.com/api/v5/repos/${GITEE_REPO}/releases/${RELEASE_ID}/attach_files" \
    -F "access_token=${GITEE_TOKEN}" \
    -F "file=@${asset}" >/dev/null
done

echo "==> Gitee Release ready: https://gitee.com/${GITEE_REPO}/releases/tag/${VERSION}"

echo "==> Publishing GitHub Release ${VERSION} (un-drafting)..."
gh release edit "$VERSION" -R "$GITHUB_REPO" --draft=false --title "AuraBarWin ${VERSION}" --notes "$NOTES_BODY"

echo "==> Dual-platform release complete: ${VERSION}"
