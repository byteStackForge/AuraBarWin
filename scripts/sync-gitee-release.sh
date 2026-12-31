#!/usr/bin/env bash
set -euo pipefail

VERSION="${1:?Usage: bash scripts/sync-gitee-release.sh <version-tag>}"
GITHUB_REPO="byteStackForge/AuraBarWin"
GITEE_REPO="Engineer-Shuaishuai/AuraBarWin"
GITEE_TOKEN_FILE="${GITEE_TOKEN_FILE:-$HOME/.config/status-trio/gitee_token}"

if [[ ! -f "$GITEE_TOKEN_FILE" ]]; then
  echo "Missing Gitee token file: $GITEE_TOKEN_FILE" >&2
  exit 1
fi

GITEE_TOKEN="$(cat "$GITEE_TOKEN_FILE")"
TMP_DIR="$(mktemp -d)"
trap 'rm -rf "$TMP_DIR"' EXIT

echo "==> Downloading GitHub Release assets for ${VERSION}..."
gh release download "$VERSION" -R "$GITHUB_REPO" -D "$TMP_DIR"
NOTES_BODY="$(gh release view "$VERSION" -R "$GITHUB_REPO" --json body --jq '.body')"
if [[ -z "$NOTES_BODY" ]]; then
  NOTES_BODY="AuraBarWin ${VERSION}"
fi

echo "==> Pushing branch and tag to Gitee..."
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

echo "==> Creating or fetching Gitee Release ${VERSION}..."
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

echo "==> Uploading assets to Gitee Release #${RELEASE_ID}..."
for asset in "$TMP_DIR"/*; do
  [[ -f "$asset" ]] || continue
  name="$(basename "$asset")"
  [[ "$name" == "gitee-askpass.sh" ]] && continue
  echo "    Uploading $name..."
  curl -fsS -X POST "https://gitee.com/api/v5/repos/${GITEE_REPO}/releases/${RELEASE_ID}/attach_files" \
    -F "access_token=${GITEE_TOKEN}" \
    -F "file=@${asset}" >/dev/null
done

echo "==> Gitee Release synced: https://gitee.com/${GITEE_REPO}/releases/tag/${VERSION}"
