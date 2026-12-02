#!/usr/bin/env bash
# A product's Asset Store release in CI: its tests, its .unitypackage (PackagePublisher's release profile), then that file
# into its Asset Store draft (AssetStorePublisher). Run by .github/workflows/asset-store.yml in each product's repository,
# on the studio's own Mac (a self-hosted runner labelled "unity"): its Unity is signed in through Unity Hub, so there is
# no licence to activate, and its ssh key reaches the private repositories.
#
# Everything happens in a throwaway project: the product's packages from the checkout (the checkout itself when it is
# the package, Packages/<name> when it is a project), the toolkit from TOOLKIT_DIR, the Asset Store Publishing Tools
# at a fixed commit (their API is internal), and, for a project repository, its own registry dependencies and the
# folders its profile ships ("assets").
#
# Environment:
#   PROFILE                 the release profile, relative to the checkout (required)
#   PRODUCT_DIR             the checkout; default GITHUB_WORKSPACE, else the current folder
#   TOOLKIT_DIR             a checkout of io.glitchr.toolkit; default this script's package
#   UNITY_EDITOR            default Unity Hub's 6000.3.28f1
#   RUN_TESTS               1 (default): the packages' EditMode tests must pass before anything is built
#   STORE_MODE              none | list (default: show the draft, upload nothing) | upload
#   ASSET_STORE_PACKAGE_ID  the package's id on publisher.unity.com (list and upload)
#   ASSET_STORE_USER, ASSET_STORE_PASSWORD
#                           the publisher account; when unset, the login Keychain's item "Forge Asset Store" (account
#                           = the user name, password = the password) on the runner's Mac
#   OUT                     where the .unitypackage, its rename map and the logs go; default $RUNNER_TEMP/asset-store (never inside the checkout: a package would ship it)
set -euo pipefail

HERE="$(cd "$(dirname "$0")" && pwd)"
PRODUCT_DIR="$(cd "${PRODUCT_DIR:-${GITHUB_WORKSPACE:-$PWD}}" && pwd)"
TOOLKIT_DIR="$(cd "${TOOLKIT_DIR:-$HERE/../..}" && pwd)"
UNITY_EDITOR="${UNITY_EDITOR:-/Applications/Unity/Hub/Editor/6000.3.28f1/Unity.app/Contents/MacOS/Unity}"
RUN_TESTS="${RUN_TESTS:-1}"
STORE_MODE="${STORE_MODE:-list}"
OUT="${OUT:-${RUNNER_TEMP:-${TMPDIR:-/tmp}}/asset-store}"
: "${PROFILE:?PROFILE names the release profile, relative to the checkout}"
PROFILE_PATH="$PRODUCT_DIR/$PROFILE"
[ -f "$PROFILE_PATH" ] || { echo "No release profile at $PROFILE_PATH"; exit 1; }
[ -x "$UNITY_EDITOR" ] || { echo "No Unity at $UNITY_EDITOR"; exit 1; }
# The Asset Store Publishing Tools 12.0.0 (AssetStorePublisher compiles against 12.0.x only).
TOOLS_URL="https://github.com/Unity-Technologies/com.unity.asset-store-tools.git?path=/com.unity.asset-store-tools#944773fcec4d9e1551bc8058523e5ccb649ab87e"

rm -rf "$OUT"; mkdir -p "$OUT/logs"
LOG="$OUT/logs"
WORK="$(mktemp -d "${RUNNER_TEMP:-${TMPDIR:-/tmp}}/forge-release.XXXXXX")"
trap 'rm -rf "$WORK"' EXIT
PROJECT="$WORK/Project"
summary() { [ -n "${GITHUB_STEP_SUMMARY:-}" ] && echo "$*" >> "$GITHUB_STEP_SUMMARY" || true; }
unity() { "$UNITY_EDITOR" -batchmode -nographics -projectPath "$PROJECT" "$@"; }
compile_errors() { grep -E 'error CS[0-9]{4}' "$1" | sort -u | head -20; }

# What the profile ships, and where each package is in the checkout.
eval "$(python3 - "$PROFILE_PATH" "$PRODUCT_DIR" <<'PY'
import json, os, sys, shlex
profile, root = json.load(open(sys.argv[1])), sys.argv[2]
def where(name):
    for d in (root, os.path.join(root, "Packages", name)):
        p = os.path.join(d, "package.json")
        if os.path.isfile(p) and not os.path.islink(d) and json.load(open(p)).get("name") == name: return d
    print(f"echo 'The checkout holds no package {name} (neither its root nor Packages/{name})'; exit 1"); sys.exit(0)
pkgs = [p["name"] for p in profile.get("packages", []) if p.get("name")]
dirs = [where(n) for n in pkgs]
version = profile.get("version") or json.load(open(os.path.join(dirs[0], "package.json")))["version"]
print("PRODUCT=" + shlex.quote(profile.get("name", "")))
print("VERSION=" + shlex.quote(version))
print("PACKAGES=(" + " ".join(shlex.quote(n) for n in pkgs) + ")")
print("PACKAGE_DIRS=(" + " ".join(shlex.quote(d) for d in dirs) + ")")
print("ASSETS=(" + " ".join(shlex.quote(a) for a in profile.get("assets", [])) + ")")
PY
)"
echo "== $PRODUCT $VERSION: ${PACKAGES[*]}"
summary "### $PRODUCT $VERSION"

# A tag says which version it releases: it must be the one built.
# (v1.2.3, or v1.2.3-suffix: a fork's own build of 1.2.3)
TAGV="${GITHUB_REF_NAME#v}"
if [ "${GITHUB_REF_TYPE:-}" = tag ] && [ "$TAGV" != "$VERSION" ] && [ "${TAGV#"$VERSION"-}" = "$TAGV" ]; then
  echo "The tag $GITHUB_REF_NAME does not match the version $VERSION"; summary "- FAIL tag $GITHUB_REF_NAME, version $VERSION"; exit 1
fi

echo "== the project ($("$UNITY_EDITOR" -version 2>/dev/null || true))"
"$UNITY_EDITOR" -batchmode -nographics -quit -createProject "$PROJECT" -logFile "$LOG/create.log"
python3 - "$PROJECT/Packages/manifest.json" "$PRODUCT_DIR/Packages/manifest.json" "$TOOLKIT_DIR" "$TOOLS_URL" \
         "$PROFILE_PATH" "${#PACKAGES[@]}" "${PACKAGES[@]}" "${PACKAGE_DIRS[@]}" <<'PY'
import json, os, sys
path, product_manifest, toolkit, tools, profile_path, n = sys.argv[1:7]
n = int(n); names, dirs = sys.argv[7:7 + n], sys.argv[7 + n:7 + 2 * n]
m = json.load(open(path)); deps = m["dependencies"]
# A project repository's own dependencies from registries and Git; its local packages are the ones named below.
if os.path.isfile(product_manifest):
    pm = json.load(open(product_manifest))
    for k, v in pm.get("dependencies", {}).items():
        if not k.startswith("io.glitchr.") and not str(v).startswith("file:") and k != "com.unity.asset-store-tools": deps[k] = v
    if pm.get("scopedRegistries"): m["scopedRegistries"] = pm["scopedRegistries"]
deps["com.unity.asset-store-tools"] = tools
deps["io.glitchr.toolkit"] = "file:" + toolkit
for k, d in zip(names, dirs): deps[k] = "file:" + d
for need in json.load(open(profile_path)).get("assetsNeed", []):
    k, _, v = need.partition("@"); deps.setdefault(k, v)
# what the release installs from Git on the customer's side resolves the same way here (the toolkit stays this one)
for src in json.load(open(profile_path)).get("installFrom", []):
    k, _, v = src.partition("@"); deps.setdefault(k, v)
deps.setdefault("com.unity.test-framework", "1.5.1")
m["testables"] = names
json.dump(m, open(path, "w"), indent=2)
PY
for a in ${ASSETS[@]+"${ASSETS[@]}"}; do
  mkdir -p "$PROJECT/$(dirname "$a")"
  cp -R "$PRODUCT_DIR/$a" "$PROJECT/$a"
  [ -f "$PRODUCT_DIR/$a.meta" ] && cp "$PRODUCT_DIR/$a.meta" "$PROJECT/$a.meta"
done

echo "== compile"
unity -quit -logFile "$LOG/compile.log" || true
if [ -n "$(compile_errors "$LOG/compile.log")" ]; then
  compile_errors "$LOG/compile.log"; summary "- FAIL the scripts do not compile (logs/compile.log)"; exit 1
fi

# The packages' own test assemblies (an asmdef under a shipped package that needs the test framework): the demo folders'
# tests, which never ship, are not what a release is judged on.
TEST_ASSEMBLIES="$(python3 - "${PACKAGE_DIRS[@]}" <<'PY'
import json, os, sys
names = []
for root in sys.argv[1:]:
    for d, sub, files in os.walk(root):
        sub[:] = [x for x in sub if not x.endswith("~") and not x.startswith(".")]   # what Unity never compiles
        for f in files:
            if f.endswith(".asmdef"):
                a = json.load(open(os.path.join(d, f), encoding="utf-8-sig"))
                if "UNITY_INCLUDE_TESTS" in a.get("defineConstraints", []) or "nunit.framework.dll" in a.get("precompiledReferences", []):
                    names.append(a["name"])
print(";".join(sorted(set(names))))
PY
)"
if [ "$RUN_TESTS" = 1 ] && [ -z "$TEST_ASSEMBLIES" ]; then
  echo "== no test assembly in the packages"; summary "- tests: none in the packages"
elif [ "$RUN_TESTS" = 1 ]; then
  echo "== EditMode tests: $TEST_ASSEMBLIES"
  set +e
  # With the graphics device: tests that draw (materials, cameras, render textures) crash Unity under -nographics
  "$UNITY_EDITOR" -batchmode -projectPath "$PROJECT" -runTests -testPlatform EditMode -assemblyNames "$TEST_ASSEMBLIES" \
    -testResults "$OUT/tests.xml" -logFile "$LOG/tests.log"
  rc=$?
  set -e
  read -r total passed failed skipped < <(python3 - "$OUT/tests.xml" <<'PY'
import sys, xml.etree.ElementTree as ET
try: r = ET.parse(sys.argv[1]).getroot(); print(r.get("total", 0), r.get("passed", 0), r.get("failed", 0), r.get("skipped", 0))
except Exception: print(0, 0, 0, 0)
PY
)
  echo "tests: $total, passed $passed, failed $failed, skipped $skipped (Unity exited $rc)"
  summary "- tests: $total, passed $passed, failed $failed, skipped $skipped"
  if [ "$rc" != 0 ] || [ "$failed" != 0 ] || [ ! -f "$OUT/tests.xml" ]; then
    python3 - "$OUT/tests.xml" <<'PY' || true
import sys, xml.etree.ElementTree as ET
for t in ET.parse(sys.argv[1]).getroot().iter("test-case"):
    if t.get("result") == "Failed": print("FAILED", t.get("fullname"))
PY
    summary "- FAIL tests (tests.xml)"; exit 1
  fi
fi

echo "== the release"
unity -quit -executeMethod PackagePublisher.BuildReleaseFromCommandLine -release "$PROFILE_PATH" -out "$OUT" \
  -logFile "$LOG/release.log" || { grep -E '^\[(Release|Publish)\]|^  ' "$LOG/release.log" | head -40; summary "- FAIL the release (logs/release.log)"; exit 1; }
grep -E '^\[Release\]' "$LOG/release.log" || true
FILE="$(ls "$OUT"/*.unitypackage 2>/dev/null | head -1)"
[ -n "$FILE" ] || { echo "No .unitypackage in $OUT"; exit 1; }
rm -rf "$OUT/staged"
summary "- built $(basename "$FILE") ($(( $(stat -f%z "$FILE" 2>/dev/null || stat -c%s "$FILE") / 1024 )) KB)"

[ "$STORE_MODE" = none ] && exit 0
if [ -z "${ASSET_STORE_USER:-}" ] && command -v security > /dev/null; then
  ASSET_STORE_USER="$(security find-generic-password -s "Forge Asset Store" 2>"$LOG/keychain.txt" | sed -n 's/.*"acct"<blob>="\(.*\)"/\1/p')" || true
  [ -n "$ASSET_STORE_USER" ] && ASSET_STORE_PASSWORD="$(security find-generic-password -s "Forge Asset Store" -w 2>>"$LOG/keychain.txt")" || true
  # why the Keychain gave nothing (its own message, never a value): a locked keychain, a refused access
  [ -z "$ASSET_STORE_PASSWORD" ] && echo "Keychain: $(head -c 300 "$LOG/keychain.txt") (search list: $(security list-keychains 2>&1 | tr -d '\n '))"
fi
export ASSET_STORE_USER="${ASSET_STORE_USER:-}" ASSET_STORE_PASSWORD="${ASSET_STORE_PASSWORD:-}"
echo "== Asset Store: $STORE_MODE, package ${ASSET_STORE_PACKAGE_ID:-?}, version $VERSION"
set +e
unity -executeMethod AssetStorePublisher.UploadFromCommandLine -unitypackage "$FILE" -packageId "${ASSET_STORE_PACKAGE_ID:-}" \
  -packageVersion "$VERSION" -mode "$STORE_MODE" -logFile "$LOG/store.log"
rc=$?
set -e
grep -E '^STORE\|' "$LOG/store.log" | grep -v -E 'metadata entry|management entry' | tee "$OUT/store.txt" \
  || { echo "STORE| FAIL nothing printed (Unity exited $rc)"; rc=1; }
[ -f "$OUT/store.txt" ] && sed -n 's/^STORE| /- /p' "$OUT/store.txt" >> "${GITHUB_STEP_SUMMARY:-/dev/null}"
exit $rc
